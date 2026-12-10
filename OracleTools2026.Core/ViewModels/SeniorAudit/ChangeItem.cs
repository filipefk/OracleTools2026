using OracleTools2026.Formatting;
using OracleTools2026.Models.Git;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha de "Alterações recentes": uma pendência (git status), um artefato alterado num commit ou uma
// gravação registrada pelo próprio Senior (historico.yaml).
public sealed class ChangeItem
{
    public required ChangeOrigin Origin { get; init; }

    public DateTime? Date { get; init; }

    public string Schema { get; init; } = "";

    public string KindText { get; init; } = "";

    public string ArtifactName { get; init; } = "";

    public string Action { get; init; } = "";

    public string User { get; init; } = "";

    public string Detail { get; init; } = "";

    public SeniorArtifact? Artifact { get; init; }

    public GitCommit? Commit { get; init; }

    public IReadOnlyList<GitFileChange> Files { get; init; } = [];

    public SeniorHistory? History { get; init; }

    public SeniorHistoryEntry? Entry { get; init; }

    // Commit com muitos artefatos (ex.: a carga inicial), mostrado numa linha só.
    public bool IsBulk { get; init; }

    public string DateText => DisplayFormat.Date(Date);

    public string OriginText => Origin switch
    {
        ChangeOrigin.Pending => "Pendente (sem commit)",
        ChangeOrigin.Commit => "Commit",
        _ => "Senior"
    };

    public string CommitText => Commit?.ShortSha ?? "";

    public bool IsRemoved => Action == "Removido";

    public bool IsAdded => Action == "Incluído";

    public bool IsSavedWithoutChange => Action == SeniorAuditTexts.SavedWithoutChangeText;

    public bool MatchesText(string text) =>
        ArtifactName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        User.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        Detail.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        KindText.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        CommitText.StartsWith(text, StringComparison.OrdinalIgnoreCase);
}
