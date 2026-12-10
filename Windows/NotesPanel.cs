using System.Globalization;


namespace PainelAtalhos;

internal sealed class NotesPanel : Panel
{
    sealed class Note(SavedNote data)
    {
        public SavedNote Data = data;
        public float Hover;
        public string Text => Data.Text;
        public DateTime Updated => Data.Updated;
        public string Title => Text.Split('\n', 2)[0].Trim() is { Length: > 0 } line ? line : "Nova nota";
        public override string ToString() => Title;
    }

    readonly SettingsStore store;
    readonly NoteList list;
    readonly NoteScrollBar listScroll;
    readonly Label empty;
    readonly Dictionary<Note, Form> windows = new();
    readonly System.Windows.Forms.Timer hoverTimer = new() { Interval = 16 };
    readonly HashSet<Note> animating = new();
    Note? hovered;
    bool overTrash;
    bool loaded;

    internal NotesPanel(SettingsStore store)
    {
        this.store = store;
        BackColor = Theme.Canvas;
        Theme.Button(this, "+ Adicionar nota", 0, 0, 154, 40, () => {
            if (!LoadNotes()) return;
            var note = new Note(new SavedNote(Guid.NewGuid().ToString("N"), "", DateTime.Now));
            if (Write(note, "", this)) Open(note);
        }, true);
        list = Theme.Add(this, new NoteList {
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 92, IntegralHeight = false,
            BorderStyle = BorderStyle.None, BackColor = Theme.Canvas, ForeColor = Theme.Text,
            AccessibleName = "Notas recentes"
        }, 0, 56, 736, 458);
        listScroll = Theme.Add(this, new NoteScrollBar(
            () => (list.TopIndex, Math.Max(1, list.ClientSize.Height / list.ItemHeight), list.Items.Count),
            offset => list.TopIndex = offset) { BackColor = Theme.Canvas }, 738, 56, 14, 458);
        list.Paint += (_, _) => listScroll.Invalidate();
        list.MouseWheel += (_, _) => {
            listScroll.Invalidate();
            BeginInvoke(() => UpdateHover(list.PointToClient(MousePosition)));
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
        Disposed += (_, _) => hoverTimer.Dispose();
        list.MouseClick += (_, e) => {
            int index = list.IndexFromPoint(e.Location);
            if (e.Button != MouseButtons.Left || index < 0) return;
            var note = (Note)list.Items[index];
            if (TrashBounds(list.GetItemRectangle(index)).Contains(e.Location)) Delete(note);
            else Open(note);
        };
        list.KeyDown += (_, e) => {
            if (e.KeyCode is not (Keys.Enter or Keys.Delete) || list.SelectedItem is not Note note) return;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Delete) Delete(note);
            else Open(note);
        };
        empty = Theme.Label(this, "Nenhuma nota ainda.", 0, 62, 752, 32, Theme.Muted);
    }

    internal bool LoadNotes()
    {
        if (loaded) return true;
        try
        {
            var notes = store.LoadNotes().OrderByDescending(note => note.Updated).Select(note => new Note(note)).ToArray();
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

    void InvalidateNote(Note note)
    {
        int index = list.Items.IndexOf(note);
        if (index >= 0) list.RedrawItem(list.GetItemRectangle(index));
    }

    void UpdateHover(Point point)
    {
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

    void DrawCard(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        using var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds);
        var graphics = buffer.Graphics;
        var note = (Note)list.Items[e.Index];
        int D(int value) => list.LogicalToDeviceUnits(value);
        var card = Rectangle.Inflate(e.Bounds, -D(2), -D(4));
        bool selected = list.Focused && (e.State & DrawItemState.Focus) != 0;
        using var background = new SolidBrush(Theme.Canvas);
        graphics.FillRectangle(background, e.Bounds);
        Color Blend(Color from, Color to) => Color.FromArgb(
            (int)(from.R + (to.R - from.R) * note.Hover),
            (int)(from.G + (to.G - from.G) * note.Hover),
            (int)(from.B + (to.B - from.B) * note.Hover));
        Theme.Rounded(graphics, card, D(10), Blend(selected ? Theme.Selected : Theme.Card,
            selected ? Color.FromArgb(51, 44, 87) : Theme.Selected),
            selected ? Theme.Accent : Blend(Theme.Border, Theme.Accent));
        using var stripe = new SolidBrush(Theme.Accent);
        graphics.FillRectangle(stripe, card.Left + D(14), card.Top + D(15), D(3), card.Height - D(30));
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
        var title = new Rectangle(card.Left + D(28), card.Top + D(8), card.Width - D(188), D(30));
        TextRenderer.DrawText(graphics, note.Title, Theme.Font(11, true), title, Theme.Text, flags);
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

    bool Write(Note note, string text, Control owner)
    {
        try
        {
            var updated = note.Data with { Text = text, Updated = DateTime.Now };
            store.SaveNote(updated);
            note.Data = updated;
            list.BeginUpdate();
            try
            {
                var selected = list.SelectedItem;
                var first = list.TopIndex > 0 ? list.Items[list.TopIndex] : null;
                if (list.Items.IndexOf(note) != 0)
                {
                    list.Items.Remove(note);
                    list.Items.Insert(0, note);
                }
                if (selected != null) list.SelectedItem = selected;
                if (first != null) list.TopIndex = list.Items.IndexOf(first);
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
        var window = new PopupWindow(note.Title + " · DarkMacro", new Size(450, 300)) {
            FormBorderStyle = FormBorderStyle.Sizable, ShowInTaskbar = true, MaximizeBox = true, MinimizeBox = true,
            MinimumSize = new Size(260, 160), StartPosition = FormStartPosition.WindowsDefaultLocation,
            BackColor = Theme.Card, Padding = new Padding(14), Icon = FindForm()?.Icon
        };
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
        var timer = new System.Windows.Forms.Timer { Interval = 500 };
        bool Save()
        {
            timer.Stop();
            if (note.Text == editor.Text) return true;
            if (!Write(note, editor.Text, window)) return false;
            window.Text = note.Title + " · DarkMacro";
            return true;
        }
        editor.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
        timer.Tick += (_, _) => Save();
        window.FormClosing += (_, e) => { if (!Save()) e.Cancel = true; else SaveSize(); };
        window.FormClosed += (_, _) => { windows.Remove(note); timer.Dispose(); };
        windows.Add(note, window);
        window.Show();
        editor.Focus();
    }

    sealed class NoteList : ListBox
    {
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

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg is 0x0005 or 0x0180 or 0x0181 or 0x0182 or 0x0184)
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
