using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Theme
    {
        public static readonly Color Canvas = Color.FromArgb(15, 17, 23), Sidebar = Color.FromArgb(10, 12, 17),
            Card = Color.FromArgb(23, 26, 35), Field = Color.FromArgb(16, 19, 26),
            Border = Color.FromArgb(39, 44, 57), Text = Color.FromArgb(237, 239, 245),
            Muted = Color.FromArgb(169, 181, 199), Ink = Color.FromArgb(16, 38, 30),
            Selected = Color.FromArgb(39, 34, 70), Badge = Color.FromArgb(34, 39, 54),
            Accent = Color.FromArgb(145, 132, 255), Error = Color.FromArgb(255, 173, 181);

        static readonly Dictionary<(string Family, float Size, bool Bold), Font> Fonts = new();
        static Font CachedFont(string family, float size, bool bold)
        {
            var key = (family, size, bold);
            if (!Fonts.TryGetValue(key, out var font))
                Fonts[key] = font = new Font(family, size, bold ? FontStyle.Bold : FontStyle.Regular);
            return font;
        }
        public static Font Font(float size, bool bold = false) => CachedFont("Segoe UI", size, bold);
        public static Font EmojiFont(float size, bool bold = false) => CachedFont("Segoe UI Emoji", size, bold);
        public static TextBox MessageEditor(bool readOnly) => new() {
            Multiline = true, ReadOnly = readOnly, AcceptsReturn = !readOnly, WordWrap = true,
            Font = EmojiFont(9.75f), BackColor = Field, ForeColor = Text,
            BorderStyle = BorderStyle.None, AccessibleName = "Mensagem"
        };
        public static bool ContainsEmoji(string text)
        {
            if (text == null) return false;
            foreach (char c in text) if (c >= 0xD800 && c <= 0xDBFF) return true;
            return false;
        }
        public static T Add<T>(Control parent, T control, int x, int y, int w, int h) where T : Control
        {
            control.Bounds = new Rectangle(x, y, w, h);
            parent.Controls.Add(control);
            return control;
        }
        public static Label Label(Control parent, string text, int x, int y, int w, int h, Color? color = null, float size = 9, bool bold = false)
        {
            return Add(parent, new Label { Text = text, ForeColor = color ?? Text, BackColor = Color.Transparent,
                Font = Font(size, bold), TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false }, x, y, w, h);
        }
        public static Button Button(Control parent, string text, int x, int y, int w, int h, Action action, bool primary = false)
        {
            var button = Add(parent, new ThemeButton(primary) { Text = text }, x, y, w, h);
            button.Click += delegate { action(); };
            return button;
        }
        public static TextBox Edit(Control parent, string label, int x, int y, int w, int h, bool multiline = false, bool flattenPaste = false)
        {
            var frame = Add(parent, new EditFrame(), x, y, w, h);
            TextBox text = flattenPaste ? new FlattenPasteTextBox() : new TextBox();
            text.BackColor = Field; text.ForeColor = Text; text.AccessibleName = label; text.BorderStyle = BorderStyle.None;
            text.Multiline = multiline; text.AutoSize = false; text.AcceptsReturn = multiline;
            text.ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None;
            if (multiline) text.HandleCreated += delegate { Native.SetWindowTheme(text.Handle, "DarkMode_Explorer", null); };
            text.Enter += delegate { frame.Invalidate(); };
            text.Leave += delegate { frame.Invalidate(); };
            frame.Controls.Add(text);
            text.Dock = DockStyle.Fill;
            frame.Padding = multiline ? new Padding(11, 9, 6, 8) : new Padding(11, Math.Max(4, (h - text.Font.Height) / 2), 8, 3);
            return text;
        }
        public static void Rounded(Graphics g, Rectangle r, int radius, Color fill, Color border)
        {
            if (r.Width < 2 || r.Height < 2) return;
            int d = Math.Min(radius * 2, Math.Min(r.Width - 1, r.Height - 1));
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right-d-1, r.Y, d, d, 270, 90);
                path.AddArc(r.Right-d-1, r.Bottom-d-1, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom-d-1, d, d, 90, 90);
                path.CloseFigure();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (fill != border) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class EditFrame : Panel
    {
        readonly bool highlightFocus;
        public EditFrame(bool highlightFocus = true)
        {
            this.highlightFocus = highlightFocus;
            BackColor = Theme.Field;
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Theme.Rounded(e.Graphics, ClientRectangle, 8, Theme.Field,
                highlightFocus && ContainsFocus ? Theme.Accent : Theme.Border);
            base.OnPaint(e);
        }
    }

    internal sealed class ThemeButton : Button
    {
        readonly bool primary;
        bool hovered, selected;
        public void MarkSelected(bool value)
        {
            selected = value;
            AccessibleDescription = value ? "Seção atual" : "";
            Invalidate();
        }
        public ThemeButton(bool primary)
        {
            this.primary = primary;
            ForeColor = Theme.Text;
            FlatStyle = FlatStyle.Flat;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var back = Parent.BackColor;
            var fill = !Enabled ? back : primary && hovered ? Color.FromArgb(180, 168, 255) :
                primary || selected && Parent.BackColor != Theme.Sidebar ? Theme.Accent :
                hovered || selected ? Theme.Selected : Parent.BackColor == Theme.Sidebar ? Theme.Card : back;
            e.Graphics.Clear(back);
            Theme.Rounded(e.Graphics, ClientRectangle, 8, fill, Focused ? Theme.Accent : primary ? fill : Theme.Border);
            if (selected && Parent.BackColor == Theme.Sidebar)
                Theme.Rounded(e.Graphics, new Rectangle(3, Height / 4, 3, Height / 2), 1, Theme.Accent, Theme.Accent);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(2, 0, Width - 4, Height),
                Enabled ? primary || selected && Parent.BackColor != Theme.Sidebar ? Theme.Ink : ForeColor == Color.Empty ? Theme.Text : ForeColor : Theme.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class BufferedPanel : Panel
    {
        public BufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    internal class Card : Panel
    {
        public Card() { BackColor = Theme.Card; DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Theme.Rounded(e.Graphics, ClientRectangle, 12, Theme.Card, Theme.Border);
            base.OnPaint(e);
        }
    }

    internal sealed class ShortcutList : ListBox
    {
        public ShortcutList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 52; BackColor = Theme.Card;
            BorderStyle = BorderStyle.None; IntegralHeight = false; AccessibleName = "Minhas macros";
            FormattingEnabled = true;
            Format += (sender, args) => { var item = (Shortcut)args.ListItem; args.Value = item.Name + " — " + item.Caption; };
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var brush = new SolidBrush(Theme.Card)) e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var item = (Shortcut)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var row = Rectangle.Inflate(e.Bounds, -2, -3);
            if (selected) Theme.Rounded(e.Graphics, row, 8, Theme.Selected, Theme.Accent);
            var badge = item.Caption.Replace(" + ", "+");
            int width = Math.Max(35, TextRenderer.MeasureText(badge, Font).Width + 9);
            var key = new Rectangle(row.X + 10, row.Y + (row.Height - 24) / 2, width, 24);
            Theme.Rounded(e.Graphics, key, 6, selected ? Theme.Accent : Theme.Field, Theme.Border);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, badge, Font, key, selected ? Theme.Ink : Theme.Muted, flags | TextFormatFlags.HorizontalCenter);
            int textLeft = key.Right + 9;
            int textWidth = Math.Max(1, row.Right - textLeft - 7);
            int half = row.Height / 2;
            flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, item.Name, Theme.Font(9, true),
                new Rectangle(textLeft, row.Y + 2, textWidth, half), Theme.Text, flags);
            string summary = item.IsDestination ? "Seleção → " + item.Title :
                (item.Body ?? "").Replace("\r", "").Replace('\n', ' ');
            var summaryFont = Theme.ContainsEmoji(summary) ? Theme.EmojiFont(8) : Theme.Font(8);
            TextRenderer.DrawText(e.Graphics, summary, summaryFont,
                new Rectangle(textLeft, row.Y + half, textWidth, half - 2), Theme.Muted, flags);
        }
    }
}
