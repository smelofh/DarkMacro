using System.Drawing.Drawing2D;

namespace PainelAtalhos;

internal sealed class DirectionPad : Panel
{
    public DirectionPad(Action<int, int> move)
    {
        DoubleBuffered = true;
        BackColor = Theme.Card;
        AccessibleName = "Posição do clique";
        AddDirection("Mover para cima", 36, 4, 0, -1, move);
        AddDirection("Mover para a esquerda", 5, 33, -1, 0, move);
        AddDirection("Mover para a direita", 67, 33, 1, 0, move);
        AddDirection("Mover para baixo", 36, 62, 0, 1, move);
    }

    void AddDirection(string label, int x, int y, int dx, int dy, Action<int, int> move)
    {
        var button = Theme.Add(this, new ArrowButton(dx, dy), x, y, 32, 28);
        button.AccessibleName = label;
        button.Click += (_, _) => move(dx * 5, dy * 5);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.Rounded(g, ClientRectangle, LogicalToDeviceUnits(18), Theme.Field, Theme.Border);
        g.TranslateTransform(ClientSize.Width / 2f, ClientSize.Height / 2f);
        g.ScaleTransform(DeviceDpi / 96f, DeviceDpi / 96f);
        using var ring = new Pen(Theme.Accent, 1.5f);
        g.DrawEllipse(ring, -4, -4, 8, 8);
        using var dot = new SolidBrush(Theme.Accent);
        g.FillEllipse(dot, -1, -1, 2, 2);
    }

    sealed class ArrowButton : Button
    {
        readonly float angle;
        readonly System.Windows.Forms.Timer transition = new() { Interval = 16 };
        float highlight;
        bool hovered;

        public ArrowButton(int dx, int dy)
        {
            angle = (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Field;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            MouseEnter += (_, _) => { hovered = true; transition.Start(); };
            MouseLeave += (_, _) => { hovered = false; transition.Start(); };
            GotFocus += (_, _) => transition.Start();
            LostFocus += (_, _) => transition.Start();
            transition.Tick += (_, _) => {
                float target = hovered || (Focused && ShowFocusCues) ? 1 : 0;
                highlight += (target - highlight) * 0.4f;
                if (Math.Abs(target - highlight) < 0.025f)
                {
                    highlight = target;
                    transition.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Field);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(DeviceDpi / 96f, DeviceDpi / 96f);
            bool pressed = hovered && Capture && MouseButtons.HasFlag(MouseButtons.Left);
            if (highlight > 0 || pressed)
            {
                using var glow = new SolidBrush(Color.FromArgb(pressed ? 95 : (int)(50 * highlight), Theme.Accent));
                g.FillEllipse(glow, -12, -12, 24, 24);
            }
            if (Focused && ShowFocusCues)
            {
                using var focus = new Pen(Theme.Accent);
                g.DrawEllipse(focus, -12, -12, 24, 24);
            }
            g.RotateTransform(angle);
            using var stroke = new Pen(Theme.Text, 1.6f)
            {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
            };
            g.DrawLine(stroke, -5, 0, 5, 0);
            g.DrawLines(stroke, new PointF[] { new(1, -4), new(5, 0), new(1, 4) });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) transition.Dispose();
            base.Dispose(disposing);
        }
    }
}