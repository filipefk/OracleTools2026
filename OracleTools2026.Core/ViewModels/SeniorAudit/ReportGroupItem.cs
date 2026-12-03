namespace OracleTools2026.ViewModels.SeniorAudit;

public sealed class ReportGroupItem(string title, IReadOnlyList<ReportFieldItem> fields)
{
    public string Title { get; } = title;

    public IReadOnlyList<ReportFieldItem> Fields { get; } = fields;
}
