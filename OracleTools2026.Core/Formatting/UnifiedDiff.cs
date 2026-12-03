using OracleTools2026.Models.Git;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OracleTools2026.Formatting;

// Converte a saída de "git show" / "git diff" (formato unificado) em linhas para exibir com cores.
public static partial class UnifiedDiff
{
    public const int DefaultMaxLines = 20000;

    public static IReadOnlyList<DiffLine> Parse(string text, int maxLines = DefaultMaxLines)
    {
        var lines = new List<DiffLine>();
        var oldNumber = 0;
        var newNumber = 0;
        var inHunk = false;
        if (text.Length == 0)
        {
            return lines;
        }

        foreach (var line in text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'))
        {
            if (lines.Count >= maxLines)
            {
                lines.Add(new DiffLine(DiffLineKind.Info, $"... diferença cortada em {maxLines} linhas."));
                break;
            }

            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                inHunk = false;
                lines.Add(new DiffLine(DiffLineKind.File, FileTitle(line)));
                continue;
            }

            if (line.StartsWith("@@", StringComparison.Ordinal) && HunkRegex().Match(line) is { Success: true } hunk)
            {
                oldNumber = int.Parse(hunk.Groups[1].Value, CultureInfo.InvariantCulture);
                newNumber = int.Parse(hunk.Groups[2].Value, CultureInfo.InvariantCulture);
                inHunk = true;
                lines.Add(new DiffLine(DiffLineKind.Hunk, line));
                continue;
            }

            if (!inHunk)
            {
                // Cabeçalho do arquivo: "index", "---" e "+++" não acrescentam nada ao título.
                if (line.Length > 0 && !line.StartsWith("index ", StringComparison.Ordinal) &&
                    !line.StartsWith("--- ", StringComparison.Ordinal) && !line.StartsWith("+++ ", StringComparison.Ordinal))
                {
                    lines.Add(new DiffLine(DiffLineKind.Info, InfoText(line)));
                }

                continue;
            }

            switch (line.Length > 0 ? line[0] : ' ')
            {
                case '+':
                    lines.Add(new DiffLine(DiffLineKind.Added, line[1..], null, newNumber++));
                    break;
                case '-':
                    lines.Add(new DiffLine(DiffLineKind.Removed, line[1..], oldNumber++));
                    break;
                case '\\':
                    lines.Add(new DiffLine(DiffLineKind.Info, line));
                    break;
                default:
                    lines.Add(new DiffLine(DiffLineKind.Context, line.Length > 0 ? line[1..] : "", oldNumber++, newNumber++));
                    break;
            }
        }

        return lines;
    }

    // Arquivo novo ainda não rastreado pelo git: todo o conteúdo como incluído.
    public static IReadOnlyList<DiffLine> FromNewFile(string path, string content, int maxLines = DefaultMaxLines)
    {
        string[] fileLines = content.Length == 0 ? [] : content.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        var lines = new List<DiffLine>
        {
            new(DiffLineKind.File, path),
            new(DiffLineKind.Info, "Arquivo novo, ainda não rastreado pelo Git"),
            new(DiffLineKind.Hunk, $"@@ -0,0 +1,{fileLines.Length} @@")
        };

        for (var i = 0; i < fileLines.Length; i++)
        {
            if (i >= maxLines)
            {
                lines.Add(new DiffLine(DiffLineKind.Info, $"... diferença cortada em {maxLines} linhas."));
                break;
            }

            lines.Add(new DiffLine(DiffLineKind.Added, fileLines[i], null, i + 1));
        }

        return lines;
    }

    // "diff --git a/x/y b/x/y" -> "x/y".
    private static string FileTitle(string line)
    {
        var index = line.LastIndexOf(" b/", StringComparison.Ordinal);
        return index >= 0 ? line[(index + 3)..] : line["diff --git ".Length..];
    }

    private static string InfoText(string line) => line switch
    {
        _ when line.StartsWith("new file mode", StringComparison.Ordinal) => "Arquivo incluído",
        _ when line.StartsWith("deleted file mode", StringComparison.Ordinal) => "Arquivo removido",
        _ when line.StartsWith("Binary files", StringComparison.Ordinal) => "Arquivo binário",
        _ => line
    };

    [GeneratedRegex(@"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkRegex();
}
