using OracleTools2026.Models.Git;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Arquivo de um commit (ou das pendências) na lista de escolha da diferença.
public sealed class FileDiffItem(GitFileChange change)
{
    public GitFileChange Change { get; } = change;

    public override string ToString() => $"{Change.Path} ({SeniorAuditTexts.StatusText(Change.Status)})";
}
