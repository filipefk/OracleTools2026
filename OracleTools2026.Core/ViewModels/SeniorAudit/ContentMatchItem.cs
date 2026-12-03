using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

public sealed class ContentMatchItem(ContentMatch match)
{
    public ContentMatch Match { get; } = match;

    public string Schema => Match.Artifact.Schema;

    public string KindText => SeniorAuditTexts.KindText(Match.Artifact.Kind);

    public string ArtifactName => Match.Artifact.FullName;

    public string FileName => Path.GetFileName(Match.File);

    public int LineNumber => Match.LineNumber;

    public string Line => Match.Line;
}
