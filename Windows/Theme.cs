using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class Theme
    {
        public static readonly Color Canvas = Color.FromArgb(16, 19, 25), Card = Color.FromArgb(25, 30, 40),
            Field = Color.FromArgb(17, 22, 32), Border = Color.FromArgb(48, 57, 73), Text = Color.FromArgb(243, 246, 250),
            Muted = Color.FromArgb(169, 181, 199), Mint = Color.FromArgb(114, 234, 193), Ink = Color.FromArgb(16, 38, 30),
            Selected = Color.FromArgb(35, 58, 57), Badge = Color.FromArgb(37, 45, 58), Error = Color.FromArgb(255, 173, 181);

        public static Font Font(float size, bool bold = false) { return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular); }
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
        public static TextBox Edit(Control parent, string label, int x, int y, int w, int h, bool multiline = false)
        {
            var frame = Add(parent, new EditFrame(), x, y, w, h);
            var text = new TextBox { BackColor = Field, ForeColor = Text, AccessibleName = label, BorderStyle = BorderStyle.None,
                Multiline = multiline, AutoSize = false, AcceptsReturn = multiline, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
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
        public EditFrame() { BackColor = Theme.Field; DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Theme.Rounded(e.Graphics, ClientRectangle, 6, Theme.Field, ContainsFocus ? Theme.Mint : Theme.Border);
            base.OnPaint(e);
        }
    }

    internal sealed class ThemeButton : Button
    {
        readonly bool primary;
        bool hovered;
        public ThemeButton(bool primary)
        {
            this.primary = primary;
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
            var fill = !Enabled ? back : primary ? Theme.Mint : hovered ? Theme.Selected : Theme.Badge;
            e.Graphics.Clear(back);
            Theme.Rounded(e.Graphics, ClientRectangle, 7, fill, Focused ? Theme.Mint : primary ? fill : Theme.Border);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(5, 0, Width - 10, Height),
                Enabled ? primary ? Theme.Ink : Theme.Text : Theme.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    internal sealed class Card : Panel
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
        public string DestinationName { get; set; }

        public ShortcutList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 44; BackColor = Theme.Card;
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
            if (selected) Theme.Rounded(e.Graphics, row, 7, Theme.Selected, Theme.Selected);
            var badge = item.Caption.Replace(" + ", "+");
            int width = Math.Max(35, TextRenderer.MeasureText(badge, Font).Width + 9);
            var key = new Rectangle(row.Right - width - 10, row.Y + (row.Height - 24) / 2, width, 24);
            Theme.Rounded(e.Graphics, key, 5, Theme.Badge, Theme.Badge);
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, badge, Font, key, selected ? Theme.Mint : Theme.Muted, flags | TextFormatFlags.HorizontalCenter);
            string displayName = item.IsDestination && selected ? DestinationName ?? item.Name : item.Name;
            TextRenderer.DrawText(e.Graphics, displayName, Font, new Rectangle(row.X + 10, row.Y,
                Math.Max(1, key.X - row.X - 19), row.Height), Theme.Text, flags | TextFormatFlags.EndEllipsis);
        }
    }
}
