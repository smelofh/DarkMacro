using System.Globalization;
using System.IO;


namespace PainelAtalhos;

internal sealed class NotesPanel : Panel
{
    static bool ScrollDebug = true;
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
    // arrastar para reordenar: a alça aparece no hover e o item anda ao vivo
    Note? dragNote;
    Point dragOrigin;
    bool dragging, suppressClick;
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
        }, 0, 56, 736, 458);
        listScroll = Theme.Add(this, new NoteScrollBar(
            () => (list.TopIndex, Math.Max(1, list.ClientSize.Height / list.ItemHeight), list.Items.Count),
            offset => { CommitTitleEdit(); SLog($"barscroll p={GetHashCode() & 0xffff:x4} -> {offset} (top={list.TopIndex})"); list.TopIndex = offset; list.HideScrollBar(); }) { BackColor = Theme.Canvas }, 738, 56, 14, 458);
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
        Disposed += (_, _) => { hoverTimer.Dispose(); scrollSettle.Dispose(); dragScroll.Dispose(); };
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
        // arrastar para reordenar — começa em qualquer ponto do cartão,
        // menos sobre o lápis (editar título) e a lixeira (apagar)
        list.MouseDown += (_, e) => {
            if (e.Button == MouseButtons.Left) CommitTitleEdit();
            dragNote = null; dragging = false; suppressClick = false;
            if (e.Button != MouseButtons.Left) return;
            int index = list.IndexFromPoint(e.Location);
            if (index < 0) return;
            var note = (Note)list.Items[index];
            var row = list.GetItemRectangle(index);
            var pencil = Rectangle.Inflate(PencilBounds(note, row),
                list.LogicalToDeviceUnits(4), list.LogicalToDeviceUnits(4));
            if (pencil.Contains(e.Location) || TrashBounds(row).Contains(e.Location)) return;
            dragNote = note;
            dragOrigin = e.Location;
        };
        list.MouseMove += (_, e) => {
            if (dragNote == null) return; // UpdateHover já roda no handler acima
            if (!dragging)
            {
                int threshold = list.LogicalToDeviceUnits(6);
                if (Math.Abs(e.X - dragOrigin.X) + Math.Abs(e.Y - dragOrigin.Y) < threshold) return;
                dragging = true;
                list.Capture = true;
                dragScroll.Start();
                list.Invalidate();
            }
            MoveDragged(e.Location);
        };
        list.MouseUp += (_, e) => {
            if (dragNote == null) return;
            bool moved = suppressClick;
            dragNote = null;
            dragging = false;
            list.Capture = false;
            dragScroll.Stop();
            list.Invalidate();
            listScroll.Invalidate();
            if (moved) PersistOrder();
            // suppressClick continua true para o MouseClick seguinte ignorar o clique
        };
        dragScroll.Tick += (_, _) => {
            if (!dragging || dragNote == null) { dragScroll.Stop(); return; }
            var point = list.PointToClient(Cursor.Position);
            point.Y = Math.Clamp(point.Y, 0, Math.Max(0, list.ClientSize.Height - 1));
            AutoScrollDrag(point);
            MoveDragged(point);
        };
        empty = Theme.Label(this, "Nenhuma nota ainda.", 0, 62, 752, 32, Theme.Muted);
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
        return new Rectangle(row.Right - D(44), row.Top + D(10), D(30), D(30));
    }

    Rectangle TitleBounds(Note note, Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(row, -D(2), -D(4));
        return new Rectangle(card.Left + D(28), card.Top + D(8), card.Width - D(188), D(30));
    }

    Rectangle PencilBounds(Note note, Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var title = TitleBounds(note, row);
        var size = TextRenderer.MeasureText(note.Title, Theme.Font(11, true), title.Size,
            TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        int x = Math.Min(title.Left + size.Width + D(6), title.Right - D(34));
        return new Rectangle(x, title.Top + D(2), D(26), D(26));
    }

    /// <summary>Alça de arrasto: 2 colunas × 3 linhas de pontos na borda
    /// esquerda do cartão, aparecendo no hover para indicar que a nota
    /// pode ser reordenada.</summary>
    Rectangle GripBounds(Rectangle row)
    {
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(row, -D(2), -D(4));
        return new Rectangle(card.Left + D(4), card.Top + (card.Height - D(20)) / 2, D(12), D(20));
    }

    /// <summary>Reordena o item arrastado em tempo real: o alvo é o número
    /// de fileiras cujo ponto médio está acima do cursor.</summary>
    void MoveDragged(Point point)
    {
        if (dragNote == null) return;
        int count = list.Items.Count;
        int target = 0;
        for (int i = 0; i < count; i++)
        {
            var row = list.GetItemRectangle(i);
            if (point.Y > row.Top + row.Height / 2) target = i + 1;
            else break;
        }
        int current = list.Items.IndexOf(dragNote);
        if (target > current) target--;
        if (target == current) return;
        list.BeginUpdate();
        try
        {
            list.Items.RemoveAt(current);
            list.Items.Insert(target, dragNote);
        }
        finally { list.EndUpdate(); }
        suppressClick = true;
        list.Invalidate();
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
        if (scrollSettle.Enabled) return;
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
        SLog($"draw p={GetHashCode() & 0xffff:x4} idx={e.Index} top={list.TopIndex}");
        using var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds);
        var graphics = buffer.Graphics;
        var note = (Note)list.Items[e.Index];
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(e.Bounds, -D(2), -D(4));
        using var background = new SolidBrush(Theme.Canvas);
        graphics.FillRectangle(background, e.Bounds);
        Color Blend(Color from, Color to) => Color.FromArgb(
            (int)(from.R + (to.R - from.R) * note.Hover),
            (int)(from.G + (to.G - from.G) * note.Hover),
            (int)(from.B + (to.B - from.B) * note.Hover));
        Theme.Rounded(graphics, card, D(10), Blend(Theme.Card, Theme.Selected),
            Blend(Theme.Border, Theme.Accent));
        using var stripe = new SolidBrush(Theme.Accent);
        graphics.FillRectangle(stripe, card.Left + D(14), card.Top + D(15), D(3), card.Height - D(30));
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
        var title = new Rectangle(card.Left + D(28), card.Top + D(8), card.Width - D(188), D(30));
        TextRenderer.DrawText(graphics, note.Title, Theme.Font(11, true), title, Theme.Text, flags);
        if (note == hovered)
        {
            var pencil = PencilBounds(note, e.Bounds);
            Theme.Rounded(graphics, pencil, D(7), Theme.Selected, Theme.Selected);
            TextRenderer.DrawText(graphics, "✎", Theme.Font(11), pencil, Theme.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform);
        }
        // alça de arrasto: 6 pontos na borda esquerda — cinza no hover,
        // roxa enquanto a nota está sendo movida
        if (note == hovered || note == dragNote)
        {
            var grip = GripBounds(e.Bounds);
            using var dots = new SolidBrush(note == dragNote ? Theme.Accent : Theme.Muted);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 2; col++)
                    graphics.FillEllipse(dots,
                        grip.Left + D(2) + col * D(6), grip.Top + D(2) + row * D(7), D(3), D(3));
        }
        var date = new Rectangle(card.Right - D(150), title.Top, D(102), title.Height);
        TextRenderer.DrawText(graphics, note.Updated.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            Theme.Font(9), date, Theme.Muted, flags | TextFormatFlags.Right);
        if (note == hovered)
        {
            var trash = TrashBounds(e.Bounds);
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
        TextRenderer.DrawText(graphics, preview, Theme.Font(9), new Rectangle(title.X, title.Bottom,
            card.Width - D(52), D(32)), Theme.Muted, flags);
        buffer.Render(e.Graphics);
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
        editor.TextChanged += (_, _) => Save();
        window.FormClosing += (_, e) => { if (!Save()) e.Cancel = true; else SaveSize(); };
        window.FormClosed += (_, _) => windows.Remove(note);
        windows.Add(note, window);
        window.Show();
        editor.Focus();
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
