namespace OracleTools2026.Models.Senior.Audit;

// Bloco de um relatório de extração (ex.: "Quantidades extraídas", "Arquivos").
public sealed record SeniorReportGroup(string Title, IReadOnlyList<SeniorReportField> Fields);
