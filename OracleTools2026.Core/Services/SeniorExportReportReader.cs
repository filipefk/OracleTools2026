using OracleTools2026.Models.Senior.Audit;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OracleTools2026.Services;

// Lê os relatórios gravados por SeniorExportReportWriter (mesmo formato e mesmas constantes):
// - relatorio-extracao.txt: uma seção "Schema X" (sublinhada com "=") por schema, blocos sublinhados com
//   "-" e linhas "rótulo:   valor";
// - "AAAAMMDD-HHMMSS [<SCHEMA> ]Relatório de extração.txt": cabeçalho "rótulo: valor" e seções
//   "Título (n)" com itens "  - ...". Só o mais recente de cada schema interessa.
public sealed partial class SeniorExportReportReader
{
    private const string StampFormat = "yyyyMMdd-HHmmss";
    private const string GeneralGroupTitle = "Extração";

    public IReadOnlyList<SeniorExtractionSummary> ReadSummary(string folder)
    {
        var path = Path.Combine(folder, SeniorExportReportWriter.SummaryFileName);
        return File.Exists(path) ? ParseSummary(File.ReadAllText(path)) : [];
    }

    public IReadOnlyList<SeniorExtractionDetails> ReadLatestDetails(string folder, CancellationToken cancellationToken)
    {
        var candidates = Directory.EnumerateFiles(folder, "*" + SeniorExportReportWriter.DetailsFileNameSuffix)
            .Select(path => (Path: path, Name: ParseDetailsName(Path.GetFileName(path))))
            .Where(c => c.Name is not null)
            .OrderByDescending(c => c.Name!.Value.Started)
            .ToList();

        var latest = new Dictionary<string, SeniorExtractionDetails>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, name) in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (started, schema) = name!.Value;
            if (schema.Length > 0 && latest.ContainsKey(schema))
            {
                continue;
            }

            var details = ParseDetails(Path.GetFileName(path), started, schema, File.ReadAllText(path));
            if (details.Schema.Length > 0)
            {
                latest.TryAdd(details.Schema, details);
            }
        }

        return latest.Values.OrderBy(d => d.Schema, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<SeniorExtractionSummary> ParseSummary(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var summaries = new List<SeniorExtractionSummary>();
        string? schema = null;
        var groups = new List<SeniorReportGroup>();
        var title = GeneralGroupTitle;
        var fields = new List<SeniorReportField>();

        void FlushGroup()
        {
            if (fields.Count > 0)
            {
                groups.Add(new SeniorReportGroup(title, fields));
            }

            fields = [];
        }

        void FlushSection()
        {
            FlushGroup();
            if (schema is not null)
            {
                summaries.Add(new SeniorExtractionSummary(schema, groups));
            }

            groups = [];
            title = GeneralGroupTitle;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var next = i + 1 < lines.Length ? lines[i + 1].TrimEnd() : "";
            if (IsUnderline(next, '=') && line.StartsWith(SeniorExportReportWriter.SectionPrefix, StringComparison.Ordinal))
            {
                FlushSection();
                schema = line[SeniorExportReportWriter.SectionPrefix.Length..].Trim();
                i++;
            }
            else if (schema is null)
            {
                continue;
            }
            else if (IsUnderline(next, '-') && line.Length > 0)
            {
                FlushGroup();
                title = line.Trim();
                i++;
            }
            else if (ParseField(line) is { } field)
            {
                fields.Add(field);
            }
        }

        FlushSection();
        return summaries;
    }

    public static SeniorExtractionDetails ParseDetails(string fileName, DateTime started, string schema, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var header = new List<SeniorReportField>();
        var sections = new List<SeniorReportSection>();
        string? title = null;
        int? count = null;
        var suffix = "";
        var notes = new List<string>();
        var items = new List<string>();

        void Flush()
        {
            if (title is not null)
            {
                sections.Add(new SeniorReportSection(title, count, suffix, notes, items));
            }

            notes = [];
            items = [];
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var next = i + 1 < lines.Length ? lines[i + 1].TrimEnd() : "";
            if (IsUnderline(next, '-') && line.Length > 0)
            {
                Flush();
                var match = SectionTitleRegex().Match(line);
                title = match.Success ? match.Groups["title"].Value : line.Trim();
                count = match.Success ? int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture) : null;
                suffix = match.Success ? match.Groups["suffix"].Value : "";
                i++;
            }
            else if (title is null)
            {
                if (ParseField(line) is { } field)
                {
                    header.Add(field);
                }
            }
            else if (line.StartsWith("  - ", StringComparison.Ordinal))
            {
                items.Add(line[4..]);
            }
            else if (line.Trim().Length > 0)
            {
                notes.Add(line.Trim());
            }
        }

        Flush();

        if (schema.Length == 0)
        {
            schema = header.FirstOrDefault(f => f.Label == "Schema do Senior:")?.Value ?? "";
        }

        return new SeniorExtractionDetails(fileName, started, schema, header, sections);
    }

    // "20261203-133408 VETORH Relatório de extração.txt" ou, no formato antigo, sem o schema.
    private static (DateTime Started, string Schema)? ParseDetailsName(string fileName)
    {
        var suffix = SeniorExportReportWriter.DetailsFileNameSuffix;
        if (!fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) || fileName.Length < StampFormat.Length + suffix.Length)
        {
            return null;
        }

        var head = fileName[..^suffix.Length];
        if (!DateTime.TryParseExact(head[..StampFormat.Length], StampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var started))
        {
            return null;
        }

        return (started, head.Length > StampFormat.Length ? head[StampFormat.Length..].Trim() : "");
    }

    private static bool IsUnderline(string line, char c) => line.Length > 0 && line.All(x => x == c);

    // "Rótulo:   valor" (o rótulo não tem ":" além do último caractere; o valor pode ter, ex.: horas).
    private static SeniorReportField? ParseField(string line)
    {
        var colon = line.IndexOf(':');
        return colon <= 0 || line.StartsWith(' ')
            ? null
            : new SeniorReportField(line[..(colon + 1)], line[(colon + 1)..].Trim());
    }

    [GeneratedRegex(@"^(?<title>.*?) \((?<count>\d+)\)(?<suffix>.*)$")]
    private static partial Regex SectionTitleRegex();
}
