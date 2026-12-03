using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.Services;

// Monta a lista de artefatos a partir dos arquivos gravados pela exportação Senior (só leitura).
// A pasta .git e as demais pastas ocultas da raiz são ignoradas.
public sealed class SeniorArtifactCatalog
{
    private static readonly EnumerationOptions RecursiveOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true
    };

    public SeniorArtifactIndex Load(string folder, CancellationToken cancellationToken)
    {
        var files = new List<string>();
        files.AddRange(Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>());
        foreach (var directory in Directory.EnumerateDirectories(folder))
        {
            if (Path.GetFileName(directory).StartsWith('.'))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*", RecursiveOptions))
            {
                cancellationToken.ThrowIfCancellationRequested();
                files.Add(Path.GetRelativePath(folder, file).Replace('\\', '/'));
            }
        }

        var artifacts = files
            .Select(file => (File: file, Artifact: SeniorArtifactPaths.FromFile(file)))
            .Where(f => f.Artifact is not null)
            .GroupBy(f => f.Artifact!.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First().Artifact! with
            {
                Files = g.Select(f => f.File)
                    .OrderBy(FileOrder)
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            })
            .OrderBy(a => a.Schema, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Kind)
            .ThenBy(a => a.Container, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new SeniorArtifactIndex(folder, artifacts);
    }

    // Arquivo principal primeiro e o histórico por último.
    private static int FileOrder(string file) => Path.GetFileName(file).ToLowerInvariant() switch
    {
        "servico.yaml" or "porta.yaml" or "vinculos.yaml" => 0,
        "regra.lsp" => 1,
        "parametros.xml" => 2,
        SeniorArtifactPaths.HistoryFileName => 9,
        var name when name.EndsWith(".yaml", StringComparison.Ordinal) => 3,
        _ => 5
    };
}
