using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class UpdateButton : Button
    {
        readonly ToolTip tip = new ToolTip();
        bool available, hovered;
        int percent = -1;

        public UpdateButton()
        {
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetAvailable(false);
        }

        public void SetAvailable(bool value)
        {
            available = value;
            AccessibleName = value ? "Uma atualização disponível" : "Verificar atualizações";
            tip.SetToolTip(this, AccessibleName);
            Invalidate();
        }

        public void SetProgress(int value)
        {
            int right = Right;
            percent = value;
            Width = value < 0 ? Height : Height * 4;
            Left = right - Width;
            AccessibleDescription = value < 0 ? "" : "Baixando " + value + "%";
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (percent >= 0)
            {
                var bar = new Rectangle(1, Height / 6, Width - 2, Height * 2 / 3);
                Theme.Rounded(g, bar, bar.Height / 2, Theme.Badge, Theme.Border);
                var fill = Rectangle.Inflate(bar, -2, -2);
                fill.Width = fill.Width * percent / 100;
                Theme.Rounded(g, fill, bar.Height / 2, Theme.Selected, Theme.Selected);
                TextRenderer.DrawText(g, "Baixando  " + percent + "%", Font, bar, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            float unit = Height / 44f;
            g.ScaleTransform(unit, unit);
            using (var bg = new SolidBrush(hovered ? Theme.Selected : Theme.Card))
            using (var edge = new Pen(Focused || hovered ? Theme.Mint : Theme.Border, 1.5f))
            using (var arrow = new Pen(Theme.Mint, 2.2f))
            {
                g.FillEllipse(bg, 2, 6, 35, 35);
                g.DrawEllipse(edge, 2, 6, 35, 35);
                arrow.StartCap = arrow.EndCap = LineCap.Round;
                arrow.LineJoin = LineJoin.Round;
                g.DrawLine(arrow, 19.5f, 30, 19.5f, 17);
                g.DrawLines(arrow, new PointF[] { new PointF(13, 23), new PointF(19.5f, 16.5f), new PointF(26, 23) });
            }
            if (available)
            {
                using (var red = new SolidBrush(Color.FromArgb(191, 43, 63)))
                    g.FillEllipse(red, 25, 1, 18, 18);
                g.ResetTransform();
                TextRenderer.DrawText(g, "1", Font, Rectangle.Round(new RectangleF(25*unit, unit, 18*unit, 18*unit)),
                    Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
