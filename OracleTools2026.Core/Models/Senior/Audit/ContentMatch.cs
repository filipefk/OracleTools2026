namespace OracleTools2026.Models.Senior.Audit;

// Linha de um arquivo de artefato que contém o texto procurado.
public sealed record ContentMatch(SeniorArtifact Artifact, string File, int LineNumber, string Line);
