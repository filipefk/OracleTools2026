namespace OracleTools2026.Models.Senior;

// Details: relatório da extração com data e hora no nome (não versionado); Summary: relatorio-extracao.txt,
// com o resumo da última extração de cada schema (versionado).
public sealed record SeniorExportReportPaths(string Details, string Summary);
