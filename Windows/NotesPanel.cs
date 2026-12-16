using System.Globalization;
using System.IO;


namespace PainelAtalhos;

internal sealed class NotesPanel : Panel
{
    // WS_EX_COMPOSITED no contêiner: os filhos (lista, scrollbar) são
    // pintados fora da tela e compostos de uma vez — sem flicker visível
    // durante o arrasto
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
            return cp;
        }
    }

    static bool ScrollDebug = false;
    int drawCount;
    static void SLog(string msg)
    {
        if (!ScrollDebug) return;
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "darkmacro-scroll.log"), $"{Environment.TickCount64} {msg}\n"); } catch { }
    }
    sealed class Note(SavedNote data)
    {
        public SavedNote Data = data;
        public float Hover;
        public string Text => Data.Text;
        public DateTime Updated => Data.Updated;
        internal static string DerivedTitle(string text) =>
            text.Split('\n', 2)[0].Trim() is { Length: > 0 } line ? line : "Nova nota";
        public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title.Trim() : DerivedTitle(Text);
        public override string ToString() => Title;
    }

    readonly SettingsStore store;
    readonly NoteList list;
    readonly NoteScrollBar listScroll;
    readonly Label empty;
    readonly Dictionary<Note, Form> windows = new();
    Panel? titleEditFrame;
    ColorMessageEditor? titleEditBox;
    Note? titleEditNote;
    readonly System.Windows.Forms.Timer hoverTimer = new() { Interval = 16 };
    readonly HashSet<Note> animating = new();
    Note? hovered;
    bool overTrash;
    bool loaded;
    int wheelRemainder;
    readonly System.Windows.Forms.Timer scrollSettle = new() { Interval = 140 };
    // arrastar para reordenar: a alça aparece no hover, o cartão flutua
    // num ghost (Form transparente) seguindo o cursor e o slot de destino
    // mostra um contorno roxo discreto
    Note? dragNote;
    Point dragOrigin;
    int dragGrabOffset, dragOriginalIndex;
    bool dragging, suppressClick, orderDirty;
    int dragDestChanges, dragPaints;
    readonly DragGhostForm dragGhost = new();
    readonly System.Windows.Forms.Timer dragScroll = new() { Interval = 50 };

    internal NotesPanel(SettingsStore store)
    {
        this.store = store;
        BackColor = Theme.Canvas;
        Theme.Button(this, "+ Adicionar nota", 0, 0, 154, 40, () => {
            if (!LoadNotes()) return;
            var note = new Note(new SavedNote(Guid.NewGuid().ToString("N"), "", DateTime.Now));
            if (Write(note, "", null, this)) Open(note);
        }, true);
        list = Theme.Add(this, new NoteList {
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 80, IntegralHeight = false,
            BorderStyle = BorderStyle.None, BackColor = Theme.Canvas, ForeColor = Theme.Text,
            AccessibleName = "Notas recentes"
        }, 0, 52, 736, 460);
        listScroll = Theme.Add(this, new NoteScrollBar(
            () => (list.TopIndex, Math.Max(1, list.ClientSize.Height / list.ItemHeight), list.Items.Count),
            offset => { CommitTitleEdit(); SLog($"barscroll p={GetHashCode() & 0xffff:x4} -> {offset} (top={list.TopIndex})"); list.TopIndex = offset; list.HideScrollBar(); }) { BackColor = Theme.Canvas }, 738, 52, 14, 460);
        list.Paint += (_, _) => listScroll.Invalidate();
        list.MouseWheel += (_, e) => {
            CommitTitleEdit();
            scrollSettle.Stop();
            scrollSettle.Start();
            wheelRemainder += e.Delta;
            int notches = wheelRemainder / 120;
            wheelRemainder -= notches * 120;
            if (notches != 0)
            {
                int page = Math.Max(1, list.ClientSize.Height / list.ItemHeight);
                int maxTop = Math.Max(0, list.Items.Count - page);
                int oldTop = list.TopIndex;
                list.TopIndex = Math.Clamp(list.TopIndex - notches * 2, 0, maxTop);
                list.HideScrollBar();
                SLog($"wheel p={GetHashCode() & 0xffff:x4} d={e.Delta} n={notches} top {oldTop}->{list.TopIndex} draws={drawCount}");
            }
            listScroll.Invalidate();
            UpdateHover(list.PointToClient(MousePosition));
        };
        scrollSettle.Tick += (_, _) => {
            scrollSettle.Stop();
            SLog("settle");
            UpdateHover(list.PointToClient(MousePosition));
        };
        list.SelectedIndexChanged += (_, _) => listScroll.Invalidate();
        list.DrawItem += DrawCard;
        list.MouseMove += (_, e) => UpdateHover(e.Location);
        list.MouseLeave += (_, _) => UpdateHover(new Point(-1, -1));
        hoverTimer.Tick += (_, _) => {
            foreach (var note in animating.ToArray())
            {
                float target = note == hovered ? 1 : 0;
                note.Hover += (target - note.Hover) * 0.32f;
                if (Math.Abs(note.Hover - target) < 0.03f)
                {
                    note.Hover = target;
                    animating.Remove(note);
                }
                InvalidateNote(note);
            }
            if (animating.Count == 0) hoverTimer.Stop();
        };
        Disposed += (_, _) => { hoverTimer.Dispose(); scrollSettle.Dispose(); dragScroll.Dispose(); dragGhost.Dispose(); };
        list.MouseClick += (_, e) => {
            if (suppressClick) { suppressClick = false; return; }
            int index = list.IndexFromPoint(e.Location);
            if (e.Button != MouseButtons.Left || index < 0) return;
            var note = (Note)list.Items[index];
            var row = list.GetItemRectangle(index);
            Action act = Rectangle.Inflate(PencilBounds(note, row),
                list.LogicalToDeviceUnits(4), list.LogicalToDeviceUnits(4)).Contains(e.Location)
                ? () => BeginTitleEdit(note) :
                TrashBounds(row).Contains(e.Location) ? () => Delete(note) : () => Open(note);
            CommitTitleEdit();
            act();
        };
        list.KeyDown += (_, e) => {
            if (e.KeyCode is not (Keys.Enter or Keys.Delete) || list.SelectedItem is not Note note) return;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Delete) Delete(note);
            else Open(note);
        };
        // arrastar para reordenar — só começa pela alça (6 pontos), com
        // 2+ notas; o gesto só vira arrasto após o DragSize do Windows
        list.MouseDown += (_, e) => {
            if (e.Button == MouseButtons.Left) CommitTitleEdit();
            dragNote = null; dragging = false; suppressClick = false; orderDirty = false;
            if (e.Button != MouseButtons.Left || list.Items.Count < 2) return;
            int index = list.IndexFromPoint(e.Location);
            if (index < 0) return;
            var note = (Note)list.Items[index];
            var row = list.GetItemRectangle(index);
            var grip = Rectangle.Inflate(GripBounds(row),
                list.LogicalToDeviceUnits(2), list.LogicalToDeviceUnits(2));
            if (!grip.Contains(e.Location)) return;
            dragNote = note;
            dragOrigin = e.Location;
            dragGrabOffset = e.Y - row.Top;
            dragOriginalIndex = index;
        };
        list.MouseMove += (_, e) => {
            if (dragNote == null) return; // UpdateHover já roda no handler acima
            // se o botão já foi solto e o MouseUp se perdeu (ghost é outra
            // janela), o próximo movimento encerra o arrasto na hora
            if ((Control.MouseButtons & MouseButtons.Left) == 0) { EndDrag(true); return; }
            if (!dragging)
            {
                var dragSize = SystemInformation.DragSize;
                if (Math.Abs(e.X - dragOrigin.X) < dragSize.Width &&
                    Math.Abs(e.Y - dragOrigin.Y) < dragSize.Height) return;
                dragging = true;
                suppressClick = true; // arrasto nunca abre/edita a nota
                dragDestChanges = 0; dragPaints = 0;
                animating.Clear();
                hoverTimer.Stop();
                SLog("DRAGSTART");
                list.Capture = true;
                dragScroll.Start();
                list.Cursor = Cursors.Hand;
            }
            UpdateGhost();
        };
        list.MouseUp += (_, e) => {
            if (dragNote == null) return;
            if (!dragging) { dragNote = null; return; } // foi clique, não arrasto
            EndDrag(true);
        };
        // se a captura se perde sem MouseUp (outra janela, Alt+Tab), o
        // MouseCaptureChanged encerra o arrasto em vez de ficar preso
        list.MouseCaptureChanged += (_, _) => {
            if (dragging && !list.Capture) EndDrag(true);
        };
        // troca de tela com o arrasto ativo cancela sem gravar
        VisibleChanged += (_, _) => { if (!Visible && dragging) EndDrag(false); };
        dragScroll.Tick += (_, _) => {
            if (!dragging || dragNote == null) { dragScroll.Stop(); return; }
            if ((Control.MouseButtons & MouseButtons.Left) == 0) { EndDrag(true); return; }
            // perda de foco da janela no meio do arrasto cancela
            if (FindForm() is { } host && Form.ActiveForm != host) { EndDrag(false); return; }
            UpdateGhost();
        };
        empty = Theme.Label(this, "Nenhuma nota ainda.", 0, 62, 752, 32, Theme.Muted);
        // cartão flutuante do arrasto — Form sem borda com TransparencyKey
        // na cor do tema: tudo que não é o cartão some por pixel (cantos
        // inclusos, sem halo rosado), não rouba foco nem vai p/ taskbar
        dragGhost.PaintOverlay = e => {
            if (dragNote != null)
            {
                var card = new Rectangle(0, 0, dragGhost.Width, dragGhost.Height);
                // itemBounds "virtual": Inflate(+2,+4) faz GripBounds cair na
                // mesma posição relativa do cartão real na lista
                var itemBounds = Rectangle.Inflate(card,
                    list.LogicalToDeviceUnits(2), list.LogicalToDeviceUnits(4));
                PaintNoteCard(e.Graphics, dragNote, card, itemBounds, ghost: true);
            }
        };
        // Esc ou perda de foco no meio do arrasto cancela e restaura a ordem
        list.Leave += (_, _) => { if (dragging) EndDrag(false); };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && dragging && dragNote != null)
        {
            EndDrag(false);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Único ponto de saída do arrasto: remove o ghost, solta a
    /// captura, refaz o layout e — se <paramref name="commit"/> for falso
    /// (Esc, perda de foco, troca de tela) — devolve a nota ao índice
    /// original sem gravar. Se verdadeiro (MouseUp/botão solto), grava a
    /// ordem quando ela mudou.</summary>
    void EndDrag(bool commit)
    {
        var note = dragNote;
        if (note == null) return;
        SLog($"DRAGEND changes={dragDestChanges} paints={dragPaints}");
        bool dirty = orderDirty;
        orderDirty = false;
        dragNote = null;
        dragging = false;
        suppressClick = true; // terminar um arrasto nunca vira clique
        list.Capture = false;
        dragScroll.Stop();
        dragGhost.Hide();
        if (!commit)
        {
            int original = dragOriginalIndex;
            int current = list.Items.IndexOf(note);
            if (current >= 0 && original >= 0 && current != original)
            {
                list.BeginUpdate();
                try
                {
                    list.Items.RemoveAt(current);
                    list.Items.Insert(Math.Min(original, list.Items.Count), note);
                }
                finally { list.EndUpdate(); }
            }
        }
        list.Invalidate();
        listScroll.Invalidate();
        UpdateHover(list.PointToClient(Cursor.Position));
        if (commit && dirty) PersistOrder();
    }

    internal bool LoadNotes()
    {
        if (loaded) return true;
        try
        {
            // notas com Order manual ficam na posição gravada; as demais
            // (novas, nunca arrastadas) vêm primeiro por data, como antes
            var notes = store.LoadNotes()
                .OrderBy(note => note.Order < 0 ? 0 : 1)
                .ThenBy(note => note.Order < 0 ? -note.Updated.Ticks : (long)note.Order)
                .Select(note => new Note(note)).ToArray();
            list.Items.AddRange(notes);
            listScroll.Invalidate();
            empty.Visible = notes.Length == 0;
            loaded = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(FindForm(), "Não foi possível abrir as notas", ex.Message);
            return false;
        }
    }

    Rectangle TrashBounds(Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        // 30 px de altura centralizados no centro do cartão (row.Top+40)
        return new Rectangle(row.Right - D(44), row.Top + D(25), D(30), D(30));
    }

    Rectangle TitleBounds(Note note, Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(row, -D(2), -D(4));
        return TitleRect(card, D);
    }

    /// <summary>Retângulo do título: 10 px depois do último ponto da alça,
    /// centralizado na vertical do cartão. A margem direita é fixa para a
    /// data e a lixeira — o espaço da lixeira fica sempre reservado.</summary>
    static Rectangle TitleRect(Rectangle card, Func<int, int> D) =>
        new(card.Left + D(40), card.Top + (card.Height - D(30)) / 2,
            card.Width - D(200), D(30));

    Rectangle PencilBounds(Note note, Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var title = TitleBounds(note, row);
        var size = TextRenderer.MeasureText(note.Title, Theme.Font(11, true), title.Size,
            TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        int x = Math.Min(title.Left + size.Width + D(6), title.Right - D(34));
        return new Rectangle(x, title.Top + D(2), D(26), D(26));
    }

    /// <summary>Área clicável da alça de arrasto: cobre os seis pontos
    /// (card.Left+21 a +30) com folga, sem encostar na barra nem no título.</summary>
    Rectangle GripBounds(Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(row, -D(2), -D(4));
        return new Rectangle(card.Left + D(17), card.Top, D(22), card.Height);
    }

    /// <summary>Move o ghost do cartão arrastado junto ao cursor (limitado à
    /// área visível da lista) e reordena ao vivo só quando o cursor passa da
    /// metade de um vizinho — uma troca por cruzamento, sem repintar o resto.</summary>
    void UpdateGhost()
    {
        if (dragNote == null) return;
        var point = list.PointToClient(Cursor.Position);
        point.Y = Math.Clamp(point.Y, 0, Math.Max(0, list.ClientSize.Height - 1));
        AutoScrollDrag(point);
        int D(int value) => list.LogicalToDeviceUnits(value);
        int cardHeight = list.ItemHeight - D(8);
        int cardTop = Math.Clamp(point.Y - dragGrabOffset + D(4), 0,
            Math.Max(0, list.ClientSize.Height - cardHeight));
        var size = new Size(list.ClientSize.Width - D(4), cardHeight);
        if (dragGhost.Size != size) dragGhost.Size = size;
        if (dragGhost.Owner == null) dragGhost.Owner = FindForm();
        if (!dragGhost.Visible) dragGhost.Show();
        // o conteúdo do ghost é estático — só a posição muda, sem repaint
        dragGhost.Location = list.PointToScreen(new Point(D(2), cardTop));
        UpdateDragTarget(point);
    }

    /// <summary>Move o item arrastado ao vivo quando o cursor cruza a metade
    /// de um vizinho — os outros cartões abrem espaço. A posição final já
    /// fica na lista; o drop só persiste a ordem.</summary>
    void UpdateDragTarget(Point point)
    {
        if (dragNote == null) return;
        int count = list.Items.Count;
        int current = list.Items.IndexOf(dragNote);
        int target = 0;
        for (int i = 0; i < count; i++)
        {
            var row = list.GetItemRectangle(i);
            if (point.Y > row.Top + row.Height / 2) target = i + 1;
            else break;
        }
        int drop = target > current ? target - 1 : target;
        if (drop == current) return;
        dragDestChanges++;
        SLog($"DEST {current}->{drop} y={point.Y}");
        list.BeginUpdate();
        try
        {
            list.Items.RemoveAt(current);
            list.Items.Insert(drop, dragNote);
        }
        finally { list.EndUpdate(); }
        orderDirty = true;
        // invalida só as fileiras que mudaram de lugar — o resto dos
        // cartões não é apagado nem redesenhado
        int lo = Math.Min(current, drop), hi = Math.Max(current, drop);
        var first = list.GetItemRectangle(lo);
        var last = list.GetItemRectangle(Math.Min(hi, list.Items.Count - 1));
        list.Invalidate(new Rectangle(0, first.Top, list.ClientSize.Width,
            Math.Max(1, last.Bottom - first.Top)));
        listScroll.Invalidate();
    }

    void AutoScrollDrag(Point point)
    {
        int edge = list.LogicalToDeviceUnits(28);
        if (point.Y < edge && list.TopIndex > 0) list.TopIndex--;
        else
        {
            int page = Math.Max(1, list.ClientSize.Height / list.ItemHeight);
            int maxTop = Math.Max(0, list.Items.Count - page);
            if (point.Y > list.ClientSize.Height - edge && list.TopIndex < maxTop) list.TopIndex++;
        }
        listScroll.Invalidate();
    }

    void PersistOrder()
    {
        try
        {
            var ids = list.Items.Cast<Note>().Select(note => note.Data.Id).ToArray();
            store.ReorderNotes(ids);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(FindForm(), "Não foi possível salvar a ordem das notas", error.Message);
        }
    }

    void InvalidateNote(Note note)
    {
        int index = list.Items.IndexOf(note);
        if (index >= 0) list.RedrawItem(list.GetItemRectangle(index));
    }

    void UpdateHover(Point point)
    {
        // durante o arrasto não há hover: o cursor está no ghost, e a
        // animação de hover repintaria os cartões a cada 16 ms (o "piscar")
        if (dragging || scrollSettle.Enabled) return;
        int index = list.ClientRectangle.Contains(point) ? list.IndexFromPoint(point) : -1;
        var next = index < 0 ? null : (Note)list.Items[index];
        bool trash = next != null && TrashBounds(list.GetItemRectangle(index)).Contains(point);
        if (hovered == next && overTrash == trash) return;
        if (hovered != null) { animating.Add(hovered); InvalidateNote(hovered); }
        hovered = next;
        overTrash = trash;
        list.Cursor = hovered != null ? Cursors.Hand : Cursors.Default;
        if (hovered != null) { animating.Add(hovered); InvalidateNote(hovered); }
        hoverTimer.Start();
    }

    void Delete(Note note)
    {
        if (titleEditNote == note) CancelTitleEdit();
        if (!Dialogs.Notice(FindForm(), "Apagar nota?", "A nota será removida do arquivo de dados.", "Apagar")) return;
        if (windows.TryGetValue(note, out var window))
        {
            window.Close();
            if (!window.IsDisposed) return;
        }
        try
        {
            store.DeleteNote(note.Data.Id);
            list.Items.Remove(note);
            animating.Remove(note);
            UpdateHover(list.PointToClient(MousePosition));
            listScroll.Invalidate();
            empty.Visible = list.Items.Count == 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(FindForm(), "Não foi possível apagar a nota", error.Message);
        }
    }

    Panel TitleEditor()
    {
        if (titleEditFrame != null) return titleEditFrame;
        var frame = new TitleEditFrame { Visible = false, BackColor = Theme.Field };
        var box = ColorMessageEditor.Create("Título da nota", singleLine: true, maxLength: 120);
        box.Dock = DockStyle.None;
        box.KeyDown += (_, e) => {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitTitleEdit(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelTitleEdit(); }
        };
        box.LostFocus += (_, _) => CommitTitleEdit();
        frame.Controls.Add(box);
        Controls.Add(frame);
        titleEditFrame = frame;
        titleEditBox = box;
        return frame;
    }

    void BeginTitleEdit(Note note)
    {
        int index = list.Items.IndexOf(note);
        if (index < 0) return;
        if (titleEditNote == note)
        {
            titleEditFrame?.BringToFront();
            titleEditBox?.Focus();
            titleEditBox?.SelectAll();
            return;
        }
        CommitTitleEdit();
        var frame = TitleEditor();
        titleEditNote = note;
        var bounds = TitleBounds(note, list.GetItemRectangle(index));
        int D(int value) => list.LogicalToDeviceUnits(value);
        frame.Bounds = new Rectangle(list.Left + bounds.X - D(3), list.Top + bounds.Y - D(3),
            bounds.Width + D(6), bounds.Height + D(6));
        titleEditBox!.Text = note.Title;
        int lineHeight = titleEditBox.Lines.Count > 0 ? titleEditBox.Lines[0].Height : bounds.Height;
        int boxHeight = Math.Min(bounds.Height, Math.Max(1, lineHeight));
        titleEditBox.Bounds = new Rectangle(D(3), (frame.Height - boxHeight) / 2,
            bounds.Width, boxHeight);
        frame.Visible = true;
        frame.BringToFront();
        titleEditBox.Focus();
        titleEditBox.SelectAll();
    }

    void CommitTitleEdit()
    {
        var note = titleEditNote;
        var box = titleEditBox;
        titleEditNote = null;
        if (titleEditFrame != null) titleEditFrame.Visible = false;
        if (note == null || box == null) return;
        string? title = box.Text.Trim() is { Length: > 0 } text ? text : null;
        if ((title ?? Note.DerivedTitle(note.Text)) == note.Title) { list.Invalidate(); return; }
        if (Write(note, note.Text, title, list) && windows.TryGetValue(note, out var window))
            window.Text = note.Title + " · DarkMacro";
    }

    void CancelTitleEdit()
    {
        titleEditNote = null;
        if (titleEditFrame != null) titleEditFrame.Visible = false;
    }

    void DrawCard(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        drawCount++;
        if (dragging) dragPaints++;
        SLog($"draw p={GetHashCode() & 0xffff:x4} idx={e.Index} top={list.TopIndex}");
        using var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds);
        var graphics = buffer.Graphics;
        var note = (Note)list.Items[e.Index];
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(e.Bounds, -D(2), -D(4));
        using (var background = new SolidBrush(Theme.Canvas))
            graphics.FillRectangle(background, e.Bounds);
        // durante o arrasto o slot vira um contorno roxo discreto — os
        // outros cartões abrem espaço ao redor e o cartão real flutua no ghost
        if (dragging && note == dragNote)
            DrawDropSlot(graphics, card);
        else
            PaintNoteCard(graphics, note, card, e.Bounds, ghost: false);
        buffer.Render(e.Graphics);
    }

    /// <summary>Desenha o cartão da nota. <paramref name="card"/> é o retângulo
    /// arredondado; <paramref name="itemBounds"/> é a fileira inteira (usado
    /// pelas áreas de lápis/lixeira/alça). No ghost, lápis e lixeira somem.</summary>
    void PaintNoteCard(Graphics graphics, Note note, Rectangle card, Rectangle itemBounds, bool ghost)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        Color Blend(Color from, Color to) => Color.FromArgb(
            (int)(from.R + (to.R - from.R) * note.Hover),
            (int)(from.G + (to.G - from.G) * note.Hover),
            (int)(from.B + (to.B - from.B) * note.Hover));
        Theme.Rounded(graphics, card, D(10), Blend(Theme.Card, Theme.Selected),
            Blend(Theme.Border, Theme.Accent));
        // barra roxa: 3 px a 8 px da borda, 12 px de folga em cima/embaixo —
        // 10 px depois começam os seis pontos, sempre visíveis
        using var stripe = new SolidBrush(Theme.Accent);
        graphics.FillRectangle(stripe, card.Left + D(8), card.Top + D(12), D(3), card.Height - D(24));
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
        var title = TitleRect(card, D);
        TextRenderer.DrawText(graphics, note.Title, Theme.Font(11, true), title, Theme.Text, flags);
        if (!ghost && note == hovered)
        {
            var pencil = PencilBounds(note, itemBounds);
            Theme.Rounded(graphics, pencil, D(7), Theme.Selected, Theme.Selected);
            TextRenderer.DrawText(graphics, "✎", Theme.Font(11), pencil, Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform);
        }
        // alça de arrasto: 6 pontos (2×3) sempre visíveis — cinza discreto,
        // claros no hover, roxos enquanto a nota está sendo movida
        {
            int dot = D(3), pitchX = D(6), pitchY = D(7);
            int blockW = pitchX + dot, blockH = pitchY * 2 + dot;
            int ox = card.Left + D(21);
            int oy = card.Top + (card.Height - blockH) / 2;
            using var dots = new SolidBrush(note == dragNote ? Theme.Accent :
                note == hovered ? Theme.Text : Theme.Muted);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 2; col++)
                    graphics.FillEllipse(dots, ox + col * pitchX, oy + row * pitchY, dot, dot);
        }
        var date = new Rectangle(card.Right - D(150), title.Top, D(102), title.Height);
        TextRenderer.DrawText(graphics, note.Updated.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            Theme.Font(9), date, Theme.Muted, flags | TextFormatFlags.Right);
        if (!ghost && note == hovered)
        {
            var trash = TrashBounds(itemBounds);
            var fill = overTrash ? Theme.Badge : Theme.Selected;
            Theme.Rounded(graphics, trash, D(7), fill, fill);
            using var pen = new Pen(overTrash ? Theme.Error : Theme.Muted, Math.Max(1, D(1)))
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            int x = trash.Left + trash.Width / 2, y = trash.Top + trash.Height / 2;
            graphics.DrawLine(pen, x - D(7), y - D(4), x + D(7), y - D(4));
            graphics.DrawRectangle(pen, x - D(5), y - D(4), D(10), D(11));
            graphics.DrawLine(pen, x - D(2), y - D(7), x + D(2), y - D(7));
            graphics.DrawLine(pen, x, y - D(1), x, y + D(4));
        }
        int split = note.Text.IndexOf('\n');
        string preview = split < 0 ? "" : note.Text[(split + 1)..].Trim().ReplaceLineEndings(" ");
        TextRenderer.DrawText(graphics, preview, Theme.Font(9),
            new Rectangle(title.X, card.Top + D(52), card.Width - D(52), D(18)), Theme.Muted, flags);
    }

    /// <summary>Contorno roxo discreto que marca o slot de destino durante
    /// o arrasto — só o traço, sem preenchimento.</summary>
    void DrawDropSlot(Graphics graphics, Rectangle card)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        int d = Math.Min(D(10) * 2, Math.Min(card.Width - 1, card.Height - 1));
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(card.X, card.Y, d, d, 180, 90);
        path.AddArc(card.Right - d - 1, card.Y, d, d, 270, 90);
        path.AddArc(card.Right - d - 1, card.Bottom - d - 1, d, d, 0, 90);
        path.AddArc(card.X, card.Bottom - d - 1, d, d, 90, 90);
        path.CloseFigure();
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(150, Theme.Accent), Math.Max(1, D(1)));
        graphics.DrawPath(pen, path);
    }

    bool Write(Note note, string text, string? title, Control owner)
    {
        try
        {
            var updated = note.Data with { Text = text, Title = title, Updated = DateTime.Now };
            store.SaveNote(updated);
            note.Data = updated;
            list.BeginUpdate();
            try
            {
                var selected = list.SelectedItem;
                var first = list.TopIndex > 0 ? list.Items[list.TopIndex] : null;
                // só a nota sem ordem manual vai para o topo ao editar —
                // notas posicionadas pelo usuário ficam onde ele colocou
                if (note.Data.Order < 0 && list.Items.IndexOf(note) != 0)
                {
                    list.Items.Remove(note);
                    list.Items.Insert(0, note);
                }
                if (selected != null) list.SelectedItem = selected;
                if (first != null) { SLog($"writerestore -> {list.Items.IndexOf(first)}"); list.TopIndex = list.Items.IndexOf(first); list.HideScrollBar(); }
                list.Invalidate();
                listScroll.Invalidate();
            }
            finally { list.EndUpdate(); }
            empty.Visible = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Notice(owner.FindForm(), "Não foi possível salvar a nota", ex.Message);
            return false;
        }
    }

    void Open(Note note)
    {
        list.ClearSelected();
        UpdateHover(new Point(-1, -1));

        if (windows.TryGetValue(note, out var existing))
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Activate();
            return;
        }
        Icon noteIcon;
        using (var iconStream = typeof(NotesPanel).Assembly.GetManifestResourceStream("DarkSave.ico"))
            noteIcon = iconStream != null ? new Icon(iconStream) : (Icon)SystemIcons.Information.Clone();
        var window = new PopupWindow(note.Title + " · DarkMacro", new Size(450, 300)) {
            FormBorderStyle = FormBorderStyle.Sizable, ShowInTaskbar = true, MaximizeBox = true, MinimizeBox = true,
            MinimumSize = new Size(260, 160), StartPosition = FormStartPosition.WindowsDefaultLocation,
            BackColor = Theme.Card, Padding = new Padding(14), Icon = noteIcon
        };
        window.FormClosed += (_, _) => noteIcon.Dispose();
        SeparateTaskbar.ParaNota(window); // botão próprio na barra de tarefas
        window.Load += (_, _) => {
            if (note.Data.Width is <= 0 or > 32767 || note.Data.Height is <= 0 or > 32767) return;
            var area = Screen.FromControl(window).WorkingArea;
            window.Size = new Size(Math.Min(area.Width, window.LogicalToDeviceUnits(note.Data.Width)),
                Math.Min(area.Height, window.LogicalToDeviceUnits(note.Data.Height)));
        };
        void SaveSize()
        {
            var bounds = window.WindowState == FormWindowState.Normal ? window.Bounds : window.RestoreBounds;
            if (bounds.IsEmpty) return;
            int width = (int)Math.Round(bounds.Width * 96d / window.DeviceDpi);
            int height = (int)Math.Round(bounds.Height * 96d / window.DeviceDpi);
            if (width == note.Data.Width && height == note.Data.Height) return;
            try
            {
                var updated = note.Data with { Width = width, Height = height };
                store.SaveNote(updated);
                note.Data = updated;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Dialogs.Notice(window, "Não foi possível salvar o tamanho", error.Message);
            }
        }
        window.ResizeEnd += (_, _) => SaveSize();
        var editor = ColorMessageEditor.Create("Texto da nota");
        editor.Text = note.Text;
        editor.EmptyUndoBuffer();
        var scrollBar = new NoteScrollBar(() => {
            var last = editor.Lines[editor.Lines.Count - 1];
            return (editor.FirstVisibleLine, editor.LinesOnScreen, last.DisplayIndex + last.WrapCount);
        }, offset => editor.FirstVisibleLine = offset) {
            Dock = DockStyle.Right, Width = 14, BackColor = Theme.Card
        };
        window.Controls.Add(editor);
        window.Controls.Add(scrollBar);
        editor.UpdateUI += (_, _) => scrollBar.Invalidate();
        editor.SizeChanged += (_, _) => scrollBar.Invalidate();
        bool Save()
        {
            if (note.Text == editor.Text) return true;
            if (!Write(note, editor.Text, note.Data.Title, window)) return false;
            window.Text = note.Title + " · DarkMacro";
            return true;
        }
        // debounce: sem isso cada tecla regravava o darksave.dmacro inteiro
        // (serialização + File.Move) na thread de UI — lag ao digitar
        var saveTimer = new System.Windows.Forms.Timer { Interval = 500 };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        editor.TextChanged += (_, _) => { saveTimer.Stop(); saveTimer.Start(); };
        window.FormClosing += (_, e) => { if (!Save()) e.Cancel = true; else SaveSize(); };
        window.FormClosed += (_, _) => { windows.Remove(note); saveTimer.Dispose(); };
        windows.Add(note, window);
        window.Show();
        editor.Focus();
    }

    /// <summary>Cartão flutuante do arrasto: Form sem borda com
    /// TransparencyKey na cor do tema — só o cartão é visível, cantos e
    /// bordas anti-aliasing fundem com o fundo (sem halo colorido), não
    /// rouba foco e não aparece na barra de tarefas.</summary>
    sealed class DragGhostForm : Form
    {
        public Action<PaintEventArgs>? PaintOverlay;
        public DragGhostForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Canvas;
            TransparencyKey = Theme.Canvas;
            DoubleBuffered = true;
        }
        protected override bool ShowWithoutActivation => true;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Canvas);
            PaintOverlay?.Invoke(e);
        }
    }

    sealed class TitleEditFrame : Panel
    {
        public TitleEditFrame() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.Rounded(e.Graphics, ClientRectangle, LogicalToDeviceUnits(7), Theme.Field, Theme.Accent);
        }
    }

    sealed class NoteList : ListBox
    {
        public NoteList() { DoubleBuffered = true; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowScrollBar(IntPtr window, int bar, bool show);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool InvalidateRect(IntPtr window, ref Native.Rect bounds, bool erase);

        internal void RedrawItem(Rectangle bounds)
        {
            if (!IsHandleCreated) return;
            var area = new Native.Rect { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
            InvalidateRect(Handle, ref area, false);
        }

        internal void HideScrollBar()
        {
            if (IsHandleCreated) ShowScrollBar(Handle, 1, false);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x020A) // WM_MOUSEWHEEL: rolagem manual via TopIndex, sem o scroll nativo em pixels
            {
                int delta = (short)((long)message.WParam >> 16);
                var pos = PointToClient(Cursor.Position);
                OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, pos.X, pos.Y, delta));
                ShowScrollBar(message.HWnd, 1, false);
                return;
            }
            base.WndProc(ref message);
            ShowScrollBar(message.HWnd, 1, false);
        }
    }

    internal bool CloseNotes()
    {
        foreach (var window in windows.Values.ToArray())
        {
            window.Close();
            if (!window.IsDisposed) return false;
        }
        return true;
    }
}
