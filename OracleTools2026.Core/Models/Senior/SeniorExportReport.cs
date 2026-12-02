namespace OracleTools2026.Models.Senior;

// Dados do relatório gravado no fim da exportação. Orphans: null quando não foram verificados (exportação
// parcial); NotFound: itens da lista que não vieram nesta exportação; Errors: erros fora da gravação dos itens.
public sealed record SeniorExportReport(
    DateTime Started,
    DateTime Finished,
    string Connection,
    string Server,
    SeniorExportOptions Options,
    SeniorExportData Data,
    SeniorDependencyScan? Dependencies,
    SeniorWriteResult Result,
    int ListedItems,
    int NotCheckedItems,
    IReadOnlyList<SeniorItemKey> NotFound,
    IReadOnlyList<string>? Orphans,
    int OrphansDeleted,
    IReadOnlyList<string> Errors);
