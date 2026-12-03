namespace OracleTools2026.Models.Senior.Audit;

// Seção de um schema no relatorio-extracao.txt (resumo da última extração dele).
public sealed record SeniorExtractionSummary(string Schema, IReadOnlyList<SeniorReportGroup> Groups)
{
    public string? Get(string label) =>
        Groups.SelectMany(g => g.Fields).FirstOrDefault(f => f.Label.Equals(label, StringComparison.OrdinalIgnoreCase))?.Value;
}
