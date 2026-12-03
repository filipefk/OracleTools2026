namespace OracleTools2026.ViewModels.SeniorAudit;

// Cartão da última extração de um schema: resumo (relatorio-extracao.txt) e o relatório detalhado.
public sealed class ReportCardItem(string title, string subtitle, IReadOnlyList<ReportGroupItem> groups,
    string detailsText, IReadOnlyList<ReportSectionItem> sections)
{
    public string Title { get; } = title;

    public string Subtitle { get; } = subtitle;

    public IReadOnlyList<ReportGroupItem> Groups { get; } = groups;

    public string DetailsText { get; } = detailsText;

    public IReadOnlyList<ReportSectionItem> Sections { get; } = sections;
}
