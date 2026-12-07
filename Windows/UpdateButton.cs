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
        public bool IsDownloading => percent >= 0;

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
            AccessibleDescription = value < 0 ? "" : "Atualização " + value + "%. Clique para cancelar.";
            tip.SetToolTip(this, value < 0 ? AccessibleName : "Clique para cancelar a atualização");
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (percent >= 0)
            {
                var bar = new Rectangle(1, Height / 6, Width - 2, Height * 2 / 3);
                Theme.Rounded(g, bar, 7, Theme.Badge, Theme.Border);
                var fill = Rectangle.Inflate(bar, -2, -2);
                fill.Width = fill.Width * percent / 100;
                Theme.Rounded(g, fill, 6, Theme.Selected, Theme.Selected);
                TextRenderer.DrawText(g, "Baixando  " + percent + "%", Font, bar, Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            float unit = Height / 44f;
            g.ScaleTransform(unit, unit);
            Theme.Rounded(g, new Rectangle(3, 3, 38, 38), 10, hovered ? Theme.Selected : Theme.Card,
                Focused || hovered ? Theme.Accent : Theme.Border);
            using (var arrow = new Pen(Theme.Accent, 2.2f))
            {
                arrow.StartCap = arrow.EndCap = LineCap.Round;
                arrow.LineJoin = LineJoin.Round;
                g.DrawLine(arrow, 22, 27, 22, 12);
                g.DrawLines(arrow, new[] { new PointF(16, 18), new PointF(22, 12), new PointF(28, 18) });
                g.DrawLines(arrow, new[] { new PointF(13, 26), new PointF(13, 31),
                    new PointF(31, 31), new PointF(31, 26) });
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
