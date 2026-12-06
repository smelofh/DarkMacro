using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PainelAtalhos
{
    internal static class DarkChrome
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        public static void Attach(Form window, bool minimize = false, bool close = true)
        {
            const int height = 32;
            var originalSize = window.ClientSize;
            window.SuspendLayout();
            window.FormBorderStyle = FormBorderStyle.None;
            foreach (Control content in window.Controls) content.Top += height;
            window.ClientSize = new Size(originalSize.Width, originalSize.Height + height);
            var bar = Theme.Add(window, new BufferedPanel { BackColor = Theme.Sidebar }, 0, 0, originalSize.Width, height);
            bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            int textLeft = window.Icon == null ? 12 : 34;
            int controlsWidth = (minimize ? 44 : 0) + (close ? 44 : 0);
            var title = Theme.Label(bar, window.Text, textLeft, 0, bar.Width - textLeft - controlsWidth - 4, height);
            title.BackColor = Theme.Sidebar;
            title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            window.TextChanged += delegate { title.Text = window.Text; };
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(window.Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            };
            title.MouseDown += drag;
            bar.MouseDown += drag;
            bar.Paint += delegate(object sender, PaintEventArgs e) {
                if (window.Icon != null) e.Graphics.DrawIcon(window.Icon, new Rectangle(10, 8, 16, 16));
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            if (minimize)
                AddButton(bar, "−", "Minimizar", bar.Width - controlsWidth, () => window.WindowState = FormWindowState.Minimized);
            if (close)
                AddButton(bar, "×", "Fechar janela", bar.Width - 44, window.Close);
            bar.BringToFront();
            window.ResumeLayout(false);
        }

        static void AddButton(Control bar, string symbol, string name, int left, Action action)
        {
            var button = Theme.Add(bar, new CaptionButton { Text = symbol, AccessibleName = name }, left, 0, 44, 31);
            button.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            button.Click += delegate { action(); };
        }

        sealed class CaptionButton : Button
        {
            public CaptionButton()
            {
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                FlatAppearance.MouseOverBackColor = Theme.Selected;
                FlatAppearance.MouseDownBackColor = Theme.Badge;
                BackColor = Theme.Sidebar;
                ForeColor = Theme.Text;
                Font = Theme.Font(12);
                UseVisualStyleBackColor = false;
                TabStop = false;
            }
        }
    }
}
