namespace RegistroSales;

/// <summary>
/// Um atendimento em andamento (aberto em uma sub-aba).
/// </summary>
internal sealed class Atendimento
{
    public string Id { get; set; } = "";
    public string Caso { get; set; } = "";
    public string Entregador { get; set; } = "";
    public string Motivo { get; set; } = "";
    public string Acao { get; set; } = "";
    public bool Copied { get; set; }
    public DateTime Updated { get; set; } = DateTime.Now;

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Caso) && string.IsNullOrWhiteSpace(Entregador) &&
        string.IsNullOrWhiteSpace(Motivo) && string.IsNullOrWhiteSpace(Acao);

    /// <summary>Título exibido na sub-aba: o N° do pedido ou vazio.</summary>
    public string Title => Caso.Trim();
}

/// <summary>
/// Registro finalizado, guardado no histórico.
/// </summary>
internal sealed class AtendimentoHistorico
{
    public string Id { get; set; } = "";
    public DateTime FinishedAt { get; set; } = DateTime.Now;
    public string Caso { get; set; } = "";
    public string Entregador { get; set; } = "";
    public string Motivo { get; set; } = "";
    public string Acao { get; set; } = "";

    // sem horário gravado (registros antigos) mostra só a data — nunca "00:00"
    public string Resumo => $"{(FinishedAt.TimeOfDay == TimeSpan.Zero ? FinishedAt.ToString("dd/MM") : FinishedAt.ToString("dd/MM HH:mm"))} — {(string.IsNullOrWhiteSpace(Caso) ? "(sem pedido)" : Caso.Trim())} — {(string.IsNullOrWhiteSpace(Entregador) ? "(sem nome)" : Entregador.Trim())}";
}
