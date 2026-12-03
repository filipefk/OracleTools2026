using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha de uma seção do relatório detalhado; Artifact quando a linha cita um artefato que existe.
public sealed class ReportLineItem(string text, SeniorArtifact? artifact)
{
    public string Text { get; } = text;

    public SeniorArtifact? Artifact { get; } = artifact;

    public bool HasArtifact => Artifact is not null;
}
