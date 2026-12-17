namespace OracleTools2026.Models;

// Dados do relatório gravado no fim da extração de DDL numa pasta versionada. Errors: erros que não são de um
// owner (ex.: nome inválido na lista digitada).
public sealed record DdlExtractionReport(
    DateTime Started,
    DateTime Finished,
    string Connection,
    string Server,
    string Folder,
    DdlExtractionOptions Options,
    IReadOnlyList<DdlOwnerReport> Owners,
    IReadOnlyList<string> Errors);
