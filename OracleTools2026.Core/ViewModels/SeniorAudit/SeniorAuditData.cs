using OracleTools2026.Models.Git;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Tudo o que a auditoria lê da pasta do repositório numa atualização.
// CommitsByArtifact: pelo Id do artefato (ou pelo caminho, para arquivos que não são artefatos), as
// pendências primeiro e depois os commits do mais novo para o mais antigo.
internal sealed record SeniorAuditData(
    string Folder,
    SeniorArtifactIndex Index,
    IReadOnlyDictionary<string, SeniorHistory> Histories,
    IReadOnlyList<string> HistoryErrors,
    IReadOnlyList<SeniorExtractionSummary> Summaries,
    IReadOnlyList<SeniorExtractionDetails> Details,
    GitRepositoryInfo? Repository,
    string? GitError,
    IReadOnlyList<GitCommit> Commits,
    IReadOnlyList<GitFileChange> Pending,
    IReadOnlyDictionary<string, IReadOnlyList<CommitItem>> CommitsByArtifact,
    IReadOnlyList<ChangeItem> Changes);
