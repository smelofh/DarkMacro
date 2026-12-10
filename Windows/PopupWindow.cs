using System.Diagnostics;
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

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast) return;
        Opacity = 0.84;
        var elapsed = Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        Disposed += (_, _) => timer.Dispose();
        timer.Tick += (_, _) => {
            double progress = Math.Min(1, elapsed.Elapsed.TotalMilliseconds / 110);
            Opacity = 1 - 0.16 * (1 - progress) * (1 - progress);
            if (progress >= 1) timer.Stop();
        };
        timer.Start();
    }
}
