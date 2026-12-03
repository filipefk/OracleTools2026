namespace OracleTools2026.Models.Senior.Audit;

// Relatório detalhado de uma extração ("AAAAMMDD-HHMMSS <SCHEMA> Relatório de extração.txt", não versionado).
public sealed record SeniorExtractionDetails(
    string FileName,
    DateTime Started,
    string Schema,
    IReadOnlyList<SeniorReportField> Header,
    IReadOnlyList<SeniorReportSection> Sections);
