using System.Text;

namespace OracleTools2026.Services;

// Relatório de resumo versionado junto com os arquivos extraídos (UTF-8 sem BOM e LF): um cabeçalho e uma seção
// por nome ("<prefixo><NOME>" sublinhado com "="). Cada extração troca (ou inclui) só as suas seções e mantém as
// outras como estão, em ordem alfabética, para que o diff mostre só o que a extração atual mudou.
public static class SectionedReportFile
{
    private static readonly Encoding FileEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static void Update(string path, string header, string description, string sectionPrefix,
        IReadOnlyDictionary<string, string> sections)
    {
        var existing = File.Exists(path) ? File.ReadAllText(path) : "";
        var merged = ReadSections(existing, sectionPrefix);
        foreach (var (name, body) in sections)
        {
            merged[name] = body.ReplaceLineEndings("\n").TrimEnd('\n');
        }

        var text = new StringBuilder();
        text.Append(header).Append('\n');
        text.Append(new string('=', header.Length)).Append('\n');
        text.Append(description).Append('\n');
        foreach (var (_, body) in merged.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            text.Append('\n').Append(body).Append('\n');
        }

        var content = text.ToString();
        if (content != existing)
        {
            File.WriteAllText(path, content, FileEncoding);
        }
    }

    // Texto da seção "<prefixo><nome>" do arquivo; null quando o arquivo ou a seção não existem.
    public static string? ReadSection(string path, string sectionPrefix, string name) =>
        File.Exists(path) && ReadSections(File.ReadAllText(path), sectionPrefix).TryGetValue(name, out var body) ? body : null;

    // Seções do arquivo existente, pelo nome: cada uma começa numa linha "<prefixo><NOME>" seguida de uma linha
    // de "=" e vai até a próxima.
    private static Dictionary<string, string> ReadSections(string text, string sectionPrefix)
    {
        var sections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        string? name = null;
        var current = new List<string>();

        void Flush()
        {
            if (name is not null)
            {
                sections[name] = string.Join('\n', current).TrimEnd('\n', ' ');
            }
        }

        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith(sectionPrefix, StringComparison.Ordinal) &&
                i + 1 < lines.Length && lines[i + 1].Length > 0 && lines[i + 1].All(c => c == '='))
            {
                Flush();
                name = lines[i][sectionPrefix.Length..].Trim();
                current = [];
            }

            if (name is not null)
            {
                current.Add(lines[i]);
            }
        }

        Flush();
        return sections;
    }
}
