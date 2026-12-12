using System.Runtime.InteropServices;
using System.Windows.Forms;
using PainelAtalhos;

namespace RegistroSales;

/// <summary>
/// ListBox sem a barra de rolagem nativa e com seleção desenhada no tema
/// (roxo Selected, não o azul do Windows). Dispara Scrolled nas mensagens
/// que podem mover o TopIndex.
/// </summary>
internal sealed class FlatListBox : ListBox
{
    [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);
    const int SB_VERT = 1;

    public event Action? Scrolled;

    public void HideNativeScrollBar()
    {
        if (IsHandleCreated) ShowScrollBar(Handle, SB_VERT, false);
    }

    public FlatListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 30;
        BorderStyle = BorderStyle.None;
        // sem UserPaint/DoubleBuffer: o ListBox é controle nativo e essas
        // flags quebram a pintura dos itens (ficavam invisíveis até clicar)
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        bool selecionado = (e.State & DrawItemState.Selected) != 0;
        var bounds = e.Bounds;
        // cartão arredondado: Selected roxo no selecionado, Field nos demais;
        // texto sempre claro — Muted ficava "apagado" até clicar
        Theme.Rounded(e.Graphics, bounds, 6,
            selecionado ? Theme.Selected : Theme.Field,
            selecionado ? Theme.Accent : Theme.Border);
        var textBounds = Rectangle.Inflate(bounds, -12, 0);
        TextRenderer.DrawText(e.Graphics, Items[e.Index]?.ToString() ?? "", Font, textBounds,
            Theme.Text,
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        base.OnDrawItem(e);
    }

    protected override void WndProc(ref Message m)
    {
        // a barra de rolagem nativa é o ÚNICO elemento não-cliente do
        // ListBox (BorderStyle.None): suprimir o WM_NCPAINT impede que ela
        // "pisque" branca a cada rolagem/redesenho — ela nunca é pintada
        if (m.Msg == 0x0085) { m.Result = IntPtr.Zero; return; } // WM_NCPAINT
        base.WndProc(ref m);
        switch (m.Msg)
        {
            case 0x020A: // WM_MOUSEWHEEL
            case 0x0115: // WM_VSCROLL
            case 0x0100: // WM_KEYDOWN
            case 0x0204:
            case 0x0205:
                Scrolled?.Invoke();
                break;
        }
        if (m.Msg == 0x020A || m.Msg == 0x0100 || m.Msg == 0x0201 || m.Msg == 0x0200 ||
            m.Msg == 0x000F || m.Msg == 0x0014 || m.Msg == 0x0084)
        {
            try { ShowScrollBar(Handle, SB_VERT, false); } catch { }
        }
    }
}

/// <summary>
/// Roda do mouse sobre a FlatListBox rola a lista MESMO sem foco —
/// a mensagem WM_MOUSEWHEEL só chega ao controle focado, então este
/// filtro global desvia a roda para a lista quando o cursor está sobre ela.
/// </summary>
internal sealed class FiltroRodaLista : IMessageFilter
{
    readonly ListBox lista;

    public FiltroRodaLista(ListBox lista) => this.lista = lista;

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg != 0x020A || lista.IsDisposed || !lista.Visible || !lista.Enabled) return false;
        var rect = lista.RectangleToScreen(lista.ClientRectangle);
        if (!rect.Contains(Control.MousePosition)) return false;
        short delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
        if (delta == 0) return false;
        int visiveis = Math.Max(1, lista.ClientSize.Height / Math.Max(1, lista.ItemHeight));
        int maxTop = Math.Max(0, lista.Items.Count - visiveis);
        int passo = Math.Max(2, visiveis / 3); // ~3 itens por clique de roda
        lista.TopIndex = Math.Clamp(lista.TopIndex + (delta > 0 ? -passo : passo), 0, maxTop);
        if (lista is FlatListBox themedList) themedList.HideNativeScrollBar();
        return true; // consome: nenhum outro controle rola por acidente
    }
}
