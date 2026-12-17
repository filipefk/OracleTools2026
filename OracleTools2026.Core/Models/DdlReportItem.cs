namespace OracleTools2026.Models;

public sealed record DdlReportItem(string QualifiedName, string Type)
{
    public string DisplayText => $"{QualifiedName} ({Type})";
}
