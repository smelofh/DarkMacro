using System.Drawing;

namespace RegistroSales;

/// <summary>
/// Estado compartilhado da aba e da janela destacada.
/// Ambos os painéis leem e escrevem neste mesmo objeto — nada se duplica.
/// </summary>
internal sealed class RegistroSalesState
{
    public readonly List<Atendimento> Open = new();
    public readonly List<AtendimentoHistorico> History = new();
    public int ActiveIndex;

    /// <summary>True enquanto o conteúdo está exibido na janela destacada.</summary>
    public bool Detached;

    /// <summary>Checkbox "Sempre visível" da janela destacada.</summary>
    public bool AlwaysOnTop;

    /// <summary>Última posição/tamanho da janela destacada (-1 = nunca aberta).</summary>
    public int WindowX = -1, WindowY = -1, WindowW, WindowH;

    /// <summary>Persistência compartilhada (criada pelo painel da aba).</summary>
    public RegistroStorage? Storage;

    /// <summary>Disparado sempre que algo muda — as duas UIs se atualizam.</summary>
    public event Action? Changed;

    public void Notify() => Changed?.Invoke();

    /// <summary>N° do caso já usado por OUTRO atendimento aberto (aviso não bloqueante).</summary>
    public bool TemCasoDuplicado(Atendimento item)
    {
        string caso = item.Caso.Trim();
        if (caso.Length == 0) return false;
        int iguais = Open.Count(o => !ReferenceEquals(o, item) && o.Caso.Trim() == caso);
        return iguais > 0;
    }

    /// <summary>Valida se os limites salvos da janela ainda cabem em algum monitor.</summary>
    public bool WindowBoundsValid() =>
        WindowW >= 500 && WindowH >= 400 &&
        Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(
            new Rectangle(WindowX, WindowY, WindowW, WindowH)));
}
