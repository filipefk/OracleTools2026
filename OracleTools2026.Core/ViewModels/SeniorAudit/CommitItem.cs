using OracleTools2026.Formatting;
using OracleTools2026.Models.Git;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Commit (ou as pendências, com Commit nulo) que alterou um artefato ou o relatório de extração.
// Files: só os arquivos do artefato.
public sealed class CommitItem(GitCommit? commit, IReadOnlyList<GitFileChange> files)
{
    public GitCommit? Commit { get; } = commit;

    public IReadOnlyList<GitFileChange> Files { get; } = files;

    public bool IsPending => Commit is null;

    public DateTime? Date => Commit?.Date;

    public string DateText => IsPending ? "Pendente" : DisplayFormat.Date(Date);

    public string Author => Commit?.Author ?? "";

    public string Action => SeniorAuditTexts.ActionText(Files);

    public string FilesText => SeniorAuditTexts.FilesText(Files);

    public string Subject => Commit?.Subject ?? "Alterações ainda não commitadas";

    public string ShortSha => Commit?.ShortSha ?? "";
}
