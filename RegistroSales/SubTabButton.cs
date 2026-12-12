using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// Botão de sub-aba em formato "pill" (bordas totalmente arredondadas),
/// no mesmo estilo visual do ThemeButton mas circular.
/// </summary>
internal sealed class SubTabButton : Button
{
    bool selected, hovered;

    public void MarkSelected(bool value)
    {
        selected = value;
        Invalidate();
    }

    public SubTabButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        Font = Theme.Font(9);
        ForeColor = Theme.Text;
        BackColor = Theme.Canvas;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var back = Parent?.BackColor ?? Theme.Canvas;
        e.Graphics.Clear(back);
        var fill = !Enabled ? back : selected ? Theme.Selected : hovered ? Theme.Badge : back;
        var border = !Enabled ? Theme.Border : selected || Focused ? Theme.Accent : Theme.Border;
        // pill: raio = metade da altura → pontas totalmente circulares
        Theme.Rounded(e.Graphics, ClientRectangle, Height / 2, fill, border);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle,
            Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
}
