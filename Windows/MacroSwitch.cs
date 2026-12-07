using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class MacroSwitch : Button
    {
        bool active;
        readonly string label;

        public MacroSwitch(string label = "Macros")
        {
            this.label = label;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void SetActive(bool value)
        {
            active = value;
            AccessibleName = label;
            AccessibleDescription = active ? "Ativado" : "Desativado";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor ?? Theme.Canvas);
            var track = new Rectangle(1, 1, Width - 2, Height - 2);
            var color = active ? Theme.Accent : Theme.Badge;
            Theme.Rounded(e.Graphics, track, track.Height / 2, color, Focused ? Theme.Text : color);
            int inset = Math.Max(4, Height / 6);
            int diameter = Height - inset * 2;
            using (var brush = new SolidBrush(Theme.Text))
                e.Graphics.FillEllipse(brush, active ? Width - diameter - inset : inset, inset, diameter, diameter);
        }
    }
}
