namespace OracleTools2026.Models;

// Resultado da extração de um owner. Removed: arquivos de objetos que não existem mais no banco; null quando não
// foram verificados.
public sealed record DdlOwnerReport(
    string Owner,
    IReadOnlyList<DdlReportItem> Written,
    IReadOnlyList<DdlReportItem> Unchanged,
    IReadOnlyList<string> Errors,
    IReadOnlyList<DdlRemovedFile>? Removed,
    int RemovedDeleted);
