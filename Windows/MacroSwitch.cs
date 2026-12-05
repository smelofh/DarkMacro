using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal sealed class MacroSwitch : Button
    {
        bool active;

        public MacroSwitch()
        {
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void SetActive(bool value)
        {
            active = value;
            AccessibleName = active ? "Desativar macros" : "Ativar macros";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            var track = new Rectangle(1, 1, Width - 2, Height - 2);
            var color = active ? Color.FromArgb(37, 155, 107) : Color.FromArgb(186, 51, 70);
            Theme.Rounded(e.Graphics, track, track.Height / 2, color, Focused ? Theme.Text : color);
            int inset = Math.Max(4, Height / 6);
            int diameter = Height - inset * 2;
            using (var brush = new SolidBrush(Theme.Text))
                e.Graphics.FillEllipse(brush, active ? Width - diameter - inset : inset, inset, diameter, diameter);
        }
    }
}
