using System.Text;

namespace RegistroSales;

/// <summary>
/// Gera o texto copiado para a área de transferência, no formato exato do modelo.
/// Função pura: não depende de UI nem de estado global.
/// </summary>
internal static class RegistroFormatter
{
    /// <summary>Nomes dos campos que estão vazios, na ordem do modelo.</summary>
    public static string[] CamposVazios(Atendimento a) =>
        new[]
        {
            ("N° do pedido", string.IsNullOrWhiteSpace(a.Caso)),
            ("Nome do entregador", string.IsNullOrWhiteSpace(a.Entregador)),
            ("Motivo do contato", string.IsNullOrWhiteSpace(a.Motivo)),
            ("Ação tomada", string.IsNullOrWhiteSpace(a.Acao)),
        }
        .Where(c => c.Item2).Select(c => c.Item1).ToArray();

    /// <summary>
    /// Monta o texto no formato:
    /// N° do pedido: valor
    /// Nome do entregador: valor
    /// Motivo do contato: valor
    /// Ação tomada: valor
    /// </summary>
    public static string Format(Atendimento a)
    {
        var sb = new StringBuilder(512);
        Linha(sb, "N° do pedido", a.Caso);
        Linha(sb, "Nome do entregador", a.Entregador);
        Linha(sb, "Motivo do contato", a.Motivo);
        Linha(sb, "Ação tomada", a.Acao);
        // remove a quebra final: sem linha em branco extra no fim do texto
        if (sb.Length > 0 && sb[^1] == '\n') sb.Length--;
        return sb.ToString();
    }

    /// <summary>Mesma saída para um registro do histórico.</summary>
    public static string Format(AtendimentoHistorico h) => Format(new Atendimento
    {
        Id = h.Id, Caso = h.Caso, Entregador = h.Entregador, Motivo = h.Motivo, Acao = h.Acao
    });

    /// <summary>
    /// Normaliza um campo multilinha: troca \r\n por \n, remove espaços
    /// sobrando no fim de cada linha e nos cantos do campo.
    /// Não adiciona indentação — as quebras digitadas são preservadas.
    /// </summary>
    static string Limpar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return "";
        var linhas = texto.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < linhas.Length; i++) linhas[i] = linhas[i].TrimEnd();
        return string.Join('\n', linhas).Trim();
    }

    static void Linha(StringBuilder sb, string rotulo, string? valor)
    {
        string limpo = Limpar(valor);
        // Campo vazio: mantém o rótulo, sem valor (e sem espaço sobrando).
        sb.Append(rotulo).Append(':');
        if (limpo.Length > 0) sb.Append(' ').Append(limpo);
        sb.Append('\n');
    }
}
