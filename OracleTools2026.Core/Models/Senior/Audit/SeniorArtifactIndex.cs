namespace OracleTools2026.Models.Senior.Audit;

// Artefatos encontrados na pasta do repositório, com busca pelo Id e pelo caminho de um arquivo.
public sealed class SeniorArtifactIndex
{
    private readonly Dictionary<string, SeniorArtifact> _byId;

    public SeniorArtifactIndex(string folder, IReadOnlyList<SeniorArtifact> artifacts)
    {
        Folder = folder;
        Artifacts = artifacts;
        _byId = artifacts.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        Schemas = artifacts.Select(a => a.Schema)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string Folder { get; }

    public IReadOnlyList<SeniorArtifact> Artifacts { get; }

    public IReadOnlyList<string> Schemas { get; }

    public SeniorArtifact? Find(string id) => _byId.GetValueOrDefault(id);

    // Artefato de um arquivo (relativo à pasta), inclusive de arquivos que não existem mais.
    public SeniorArtifact? FindByFile(string relativeFile) =>
        SeniorArtifactPaths.FromFile(relativeFile) is { } artifact ? Find(artifact.Id) ?? artifact : null;
}
