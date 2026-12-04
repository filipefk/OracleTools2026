using OracleTools2026.Models.Senior;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OracleTools2026.Data.Senior;

// O <changeHistory> do PRMDEF (R960PRT) é um JSON em Base64 com uma entrada por gravação da porta:
// {"log_version":3,"logInfo_list":[{"version":1,"date":46339.61,"userId":2089,"userName":"...",...}]}.
// A data é a do Delphi (dias desde 30/12/1899, igual à data OLE). O nome do computador e o usuário do
// sistema operacional ficam de fora. Lança FormatException ou JsonException se o conteúdo não for válido.
internal static partial class SeniorChangeHistory
{
    public static IReadOnlyList<SeniorChange> Parse(string parameters)
    {
        var match = ContentRegex().Match(parameters);
        if (!match.Success)
        {
            return [];
        }

        var content = match.Groups["content"].Value.Trim();
        if (content.Length == 0)
        {
            return [];
        }

        return match.Groups["closed"].Success ? ParseComplete(content) : ParseTruncated(content);
    }

    private static IReadOnlyList<SeniorChange> ParseComplete(string content)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(content));
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("logInfo_list", out var entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return entries.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(ToChange).ToList();
    }

    // O Senior corta o PRMDEF em 8000 caracteres e o corte pode cair no meio do Base64: decodifica o trecho
    // inteiro e aproveita as entradas completas (objetos sem aninhamento); as mais recentes ficam de fora.
    private static IReadOnlyList<SeniorChange> ParseTruncated(string content)
    {
        var base64 = WhitespaceRegex().Replace(content, "");
        base64 = base64[..(base64.Length - base64.Length % 4)];
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64));

        var start = json.IndexOf("\"logInfo_list\"", StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        var changes = new List<SeniorChange>();
        foreach (Match entry in FlatObjectRegex().Matches(json, start))
        {
            using var document = JsonDocument.Parse(entry.Value);
            changes.Add(ToChange(document.RootElement));
        }

        return changes;
    }

    private static SeniorChange ToChange(JsonElement entry)
    {
        var attributes = new List<SeniorAttribute>();
        AddNumber(attributes, entry, "version", "versao");
        AddNumber(attributes, entry, "userId", "codigo_usuario");
        AddNumber(attributes, entry, "reason", "motivo");
        return new SeniorChange(Date(entry), Text(entry, "userName"), attributes);
    }

    private static void AddNumber(List<SeniorAttribute> attributes, JsonElement entry, string property, string key)
    {
        if (entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
        {
            attributes.Add(new SeniorAttribute(key, property, number));
        }
    }

    private static string Text(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

    // Arredonda para o segundo: a fração do Delphi não é exata.
    private static DateTime? Date(JsonElement entry)
    {
        if (!entry.TryGetProperty("date", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDouble(out var oaDate) || oaDate <= 0)
        {
            return null;
        }

        var date = DateTime.FromOADate(oaDate).AddTicks(TimeSpan.TicksPerSecond / 2);
        return new DateTime(date.Ticks - date.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
    }

    // Sem o </changeHistory> (PRMDEF cortado), o conteúdo vai até o fim do texto.
    [GeneratedRegex(@"<changeHistory\b[^>/]*>(?:(?<content>[^<]*?)(?<closed></changeHistory>)|(?<content>[^<]*)\z)", RegexOptions.IgnoreCase)]
    private static partial Regex ContentRegex();

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex FlatObjectRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
