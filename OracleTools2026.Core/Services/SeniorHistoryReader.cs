using OracleTools2026.Models.Senior.Audit;
using System.Globalization;
using System.Text;

namespace OracleTools2026.Services;

// Lê os historico.yaml gravados pela exportação (SeniorExportWriter + YamlText), sem pacote YAML: chaves de
// topo "chave: valor" e a lista "alteracoes" com um item inline por linha ("  - {data: "...", usuario: ...}").
public sealed class SeniorHistoryReader
{
    private static readonly string[] DateFormats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd"];

    // Históricos de todos os artefatos, pelo Id do artefato; arquivos que não puderam ser lidos vão para Errors.
    public (IReadOnlyDictionary<string, SeniorHistory> Histories, IReadOnlyList<string> Errors) ReadAll(
        SeniorArtifactIndex index, CancellationToken cancellationToken)
    {
        var histories = new Dictionary<string, SeniorHistory>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var artifact in index.Artifacts)
        {
            var file = artifact.Files.FirstOrDefault(f =>
                Path.GetFileName(f).Equals(SeniorArtifactPaths.HistoryFileName, StringComparison.OrdinalIgnoreCase));
            if (file is null)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                histories[artifact.Id] = Parse(file, File.ReadAllText(Path.Combine(index.Folder, file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
            {
                errors.Add($"{file}: {ex.Message}");
            }
        }

        return (histories, errors);
    }

    public static SeniorHistory Parse(string relativeFile, string text)
    {
        var header = new List<KeyValuePair<string, string>>();
        var entries = new List<SeniorHistoryEntry>();
        foreach (var rawLine in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (trimmed.StartsWith("- {", StringComparison.Ordinal) && trimmed.EndsWith('}'))
            {
                entries.Add(CreateEntry(ParseInlineMap(trimmed[3..^1])));
                continue;
            }

            var colon = line.IndexOf(':');
            if (line.Length == trimmed.Length && colon > 0)
            {
                var value = line[(colon + 1)..].Trim();
                if (value.Length > 0)
                {
                    header.Add(new(line[..colon].Trim(), Scalar(value)));
                }
            }
        }

        return new SeniorHistory(relativeFile, header, entries);
    }

    private static SeniorHistoryEntry CreateEntry(List<KeyValuePair<string, string>> fields)
    {
        string? Get(string key) => fields.FirstOrDefault(f => f.Key == key).Value;

        DateTime? date = DateTime.TryParseExact(Get("data"), DateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) ? parsed : null;
        return new SeniorHistoryEntry(date, Get("usuario") ?? "", fields);
    }

    private static List<KeyValuePair<string, string>> ParseInlineMap(string body)
    {
        var fields = new List<KeyValuePair<string, string>>();
        var i = 0;
        while (i < body.Length)
        {
            while (i < body.Length && body[i] is ' ' or ',')
            {
                i++;
            }

            if (i >= body.Length)
            {
                break;
            }

            var key = ReadToken(body, ref i, ':');
            if (i < body.Length && body[i] == ':')
            {
                i++;
            }

            while (i < body.Length && body[i] == ' ')
            {
                i++;
            }

            fields.Add(new(key, ReadToken(body, ref i, ',')));
        }

        return fields;
    }

    // Texto entre aspas (com os escapes de YamlText.Quote) ou valor simples até o separador.
    private static string ReadToken(string body, ref int i, char stop)
    {
        if (i < body.Length && body[i] == '"')
        {
            var text = new StringBuilder();
            i++;
            while (i < body.Length && body[i] != '"')
            {
                if (body[i] == '\\' && i + 1 < body.Length)
                {
                    i++;
                    switch (body[i])
                    {
                        case 'n':
                            text.Append('\n');
                            break;
                        case 'r':
                            text.Append('\r');
                            break;
                        case 't':
                            text.Append('\t');
                            break;
                        case 'x' when i + 2 < body.Length &&
                                      int.TryParse(body.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code):
                            text.Append((char)code);
                            i += 2;
                            break;
                        default:
                            text.Append(body[i]);
                            break;
                    }
                }
                else
                {
                    text.Append(body[i]);
                }

                i++;
            }

            i++;
            return text.ToString();
        }

        var start = i;
        var depth = 0;
        while (i < body.Length && (depth > 0 || body[i] != stop))
        {
            depth += body[i] switch
            {
                '[' or '{' => 1,
                ']' or '}' => -1,
                _ => 0
            };
            i++;
        }

        var value = body[start..i].Trim();
        return value == "null" ? "" : value;
    }

    // Valor de uma chave de topo: entre aspas ou simples (sem o comentário "   # coluna").
    private static string Scalar(string value)
    {
        if (value.StartsWith('"'))
        {
            var i = 0;
            return ReadToken(value, ref i, '\0');
        }

        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        var text = (comment >= 0 ? value[..comment] : value).Trim();
        return text == "null" ? "" : text;
    }
}
