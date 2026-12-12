using System.Drawing.Drawing2D;

namespace PainelAtalhos;

internal class PopupWindow : Form
{
    internal PopupWindow(string caption, Size size)
    {
        Text = caption;
        Font = Theme.Font(9);
        BackColor = Theme.Canvas;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = size;
        DoubleBuffered = true;
        Opacity = 0;
        Native.StyleTitleBar(this);
    }

    internal void Header(string glyph, string title, int fontSize = 15)
    {
        var icon = Theme.Label(this, glyph, 22, 19, 40, 40, Theme.Accent);
        icon.Font = new Font("Segoe MDL2 Assets", 15);
        icon.Disposed += (_, _) => icon.Font.Dispose();
        icon.TextAlign = ContentAlignment.MiddleCenter;
        icon.BackColor = Theme.Selected;
        icon.AccessibleRole = AccessibleRole.Graphic;
        var heading = Theme.Label(this, title, 74, 13, ClientSize.Width - 96, 52, size: fontSize, bold: true);
        heading.AutoEllipsis = true;
    }

    internal Panel Footer(int y)
    {
        var footer = Theme.Add(this, new Panel { BackColor = Theme.Card }, 0, y, ClientSize.Width, ClientSize.Height - y);
        Theme.Add(footer, new Panel { BackColor = Theme.Border }, 0, 0, footer.Width, 1);
        return footer;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Native.PaintWindowTree(Handle);
        Opacity = 1;
    }
}

internal sealed class NoticeToast : Form
{
    public NoticeToast(string message)
    {
        Text = "DarkMacro";
        Font = Theme.Font(9);
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(370, 58);
        Opacity = 0;
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        var stripe = new Panel { BackColor = Theme.Accent, Width = 4, Dock = DockStyle.Left };
        Controls.Add(stripe);
        var label = Theme.Label(this, message, 20, 0, Width - 36, Height, Theme.Text);
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.Dock = DockStyle.Fill;
        Controls.SetChildIndex(label, 0);
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        int elapsed = 0;
        Disposed += (_, _) => timer.Dispose();
        timer.Tick += (_, _) => {
            elapsed += timer.Interval;
            if (elapsed > 3400)
            {
                Opacity = Math.Max(0, 1 - (elapsed - 3400) / 400.0);
                if (Opacity <= 0) { timer.Stop(); Close(); }
            }
            else Opacity = 1;
        };
        timer.Start();
        Shown += (_, _) => Native.PaintWindowTree(Handle);
    }

    protected override bool ShowWithoutActivation => true;
}
