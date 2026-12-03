namespace OracleTools2026.ViewModels.SeniorAudit;

// Seção do relatório detalhado (erros, avisos, possíveis credenciais, itens gravados...).
public sealed class ReportSectionItem(string header, IReadOnlyList<ReportLineItem> lines, bool isCritical, bool isCaution)
{
    public string Header { get; } = header;

    public IReadOnlyList<ReportLineItem> Lines { get; } = lines;

    public bool IsCritical { get; } = isCritical;

    public bool IsCaution { get; } = isCaution;

    public bool IsExpanded => IsCritical && Lines.Count > 0;
}
