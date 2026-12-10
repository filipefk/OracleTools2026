using OracleTools2026.Formatting;
using OracleTools2026.Models.Git;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha de "Alterações recentes": uma pendência (git status) ou um artefato alterado num commit, com as
// últimas gravações registradas pelo próprio Senior (historico.yaml) antes dela.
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

    // Gravações no Senior anteriores à alteração, da mais recente para a mais antiga.
    public IReadOnlyList<HistoryEntryItem> SeniorEntries { get; init; } = [];

    public bool HasSeniorEntries => SeniorEntries.Count > 0;

    // Commit com muitos artefatos (ex.: a carga inicial), mostrado numa linha só.
    public bool IsBulk { get; init; }

    public string DateText => DisplayFormat.Date(Date);

    // Sem a coluna Origem, a pendência se identifica aqui (além da cor).
    public string CommitText => Commit?.ShortSha ?? (Origin == ChangeOrigin.Pending ? "sem commit" : "");

    public bool IsRemoved => Action == "Removido";

    public bool IsAdded => Action == "Incluído";

    public bool IsSavedWithoutChange => Action == SeniorAuditTexts.SavedWithoutChangeText;

    public bool MatchesText(string text) =>
        ArtifactName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        User.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        Detail.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        KindText.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        CommitText.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
        SeniorEntries.Any(e => e.User.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                               e.Detail.Contains(text, StringComparison.OrdinalIgnoreCase));
}
