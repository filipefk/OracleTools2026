namespace OracleTools2026.Models.Senior.Audit;

// Seção do relatório detalhado: "Erros (243)", "Avisos (1)"... Count vem do título; Suffix é o texto
// depois da contagem (ex.: " - apagados"); Notes são as linhas de texto e Items os itens "  - ...".
public sealed record SeniorReportSection(
    string Title,
    int? Count,
    string Suffix,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Items);
