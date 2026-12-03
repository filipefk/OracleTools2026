using OracleTools2026.Models;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.Services;

// Procura um texto (sem diferenciar maiúsculas) nos arquivos dos artefatos, linha a linha.
public sealed class SeniorContentSearch
{
    private const int ProgressInterval = 50;
    private const int MaxLineLength = 300;

    public (IReadOnlyList<ContentMatch> Matches, bool Truncated) Search(SeniorArtifactIndex index, string text,
        int maxResults, IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        var matches = new List<ContentMatch>();
        var artifacts = index.Artifacts;
        for (var a = 0; a < artifacts.Count; a++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var artifact = artifacts[a];
            if (a % ProgressInterval == 0)
            {
                progress?.Report(new ProgressInfo(a, artifacts.Count, artifact.FullName));
            }

            foreach (var file in artifact.Files)
            {
                var lineNumber = 0;
                foreach (var line in File.ReadLines(Path.Combine(index.Folder, file)))
                {
                    lineNumber++;
                    if (!line.Contains(text, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (matches.Count >= maxResults)
                    {
                        return (matches, true);
                    }

                    var trimmed = line.Trim();
                    matches.Add(new ContentMatch(artifact, file, lineNumber,
                        trimmed.Length > MaxLineLength ? trimmed[..MaxLineLength] + "..." : trimmed));
                }
            }
        }

        return (matches, false);
    }
}
