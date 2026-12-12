using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// Faixa horizontal das sub-abas (pills). Os pills ficam dentro de um
/// viewport clipado pelas margens de 26px — ao rolar, eles NUNCA invadem
/// a régua das box de texto. Rolagem própria no tema, sem barra do Windows:
/// roda do mouse (vertical ou horizontal) rola na horizontal.
/// </summary>
internal sealed class PillStrip : Panel
{
    readonly Panel viewport;
    int scrollX, contentRight;

    public PillStrip()
    {
        DoubleBuffered = true;
        BackColor = Theme.Canvas;
        Padding = new Padding(26, 0, 26, 6); // régua: mesma borda das box de texto
        // viewport = área útil dentro das margens (Dock=Fill respeita o Padding)
        viewport = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas, Margin = Padding.Empty };
        Controls.Add(viewport);
        viewport.ControlAdded += (_, _) => Arrange();
        viewport.ControlRemoved += (_, _) => Arrange();
        viewport.Resize += (_, _) => Arrange();
        Resize += (_, _) => Arrange();
    }

    /// <summary>Controles das pills — filhos do viewport clipado.</summary>
    public Control.ControlCollection Items => viewport.Controls;

    /// <summary>Posição atual do scroll — preservada entre rebuilds de pills.</summary>
    public int GetScroll() => scrollX;

    public void SetScroll(int value)
    {
        scrollX = Math.Clamp(value, 0, MaxScroll);
        Arrange();
    }

    int MaxScroll => Math.Max(0, contentRight - viewport.Width);

    void Arrange()
    {
        int contentWidth = 0;
        foreach (Control c in viewport.Controls)
            if (c.Visible) contentWidth += c.Width + 4;
        contentRight = Math.Max(0, contentWidth - (contentWidth > 0 ? 4 : 0));
        scrollX = Math.Clamp(scrollX, 0, MaxScroll);
        int x = -scrollX;
        int y = Math.Max(0, (viewport.Height - 30) / 2);
        foreach (Control c in viewport.Controls)
        {
            if (!c.Visible) continue;
            c.SetBounds(x, y, c.Width, 30);
            x += c.Width + 4;
        }
        Invalidate();
    }

    void ScrollBy(int delta)
    {
        scrollX = Math.Clamp(scrollX + delta, 0, MaxScroll);
        Arrange();
    }

    /// <summary>Rola até a pill de índice ficar visível (com folga de 4px).</summary>
    public void ScrollToIndex(int index)
    {
        if (index < 0) return;
        int cum = 0, i = 0;
        foreach (Control c in viewport.Controls)
        {
            if (i == index)
            {
                if (cum - scrollX < 4) scrollX = Math.Max(0, cum - 4);
                else if (cum + c.Width - scrollX > viewport.Width - 4)
                    scrollX = Math.Min(MaxScroll, cum + c.Width - viewport.Width + 4);
                Arrange();
                return;
            }
            cum += c.Width + 4;
            i++;
        }
    }

    /// <summary>Rola até o fim — usado quando um caso novo entra no fim da fila.</summary>
    public void MostrarFinal()
    {
        scrollX = MaxScroll;
        Arrange();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        // roda normal rola na horizontal; trackpad horizontal usa DeltaX via WndProc abaixo
        ScrollBy(e.Delta > 0 ? -48 : 48);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // WM_MOUSEHWHEEL (0x020E): rolagem horizontal de trackpad/mouse
        if (m.Msg == 0x020E)
        {
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            ScrollBy(-Math.Sign(delta) * 48);
        }
    }

    // sem barra de rolagem visível: rolagem só pela roda do mouse / trackpad
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
    }
}
