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
            if (OpenTagRegex().IsMatch(parameters))
            {
                throw new FormatException("o <changeHistory> não tem a tag de fechamento (PRMDEF incompleto)");
            }

            return [];
        }

        var content = match.Groups["content"].Value.Trim();
        if (content.Length == 0)
        {
            return [];
        }

        var json = Encoding.UTF8.GetString(Convert.FromBase64String(content));
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("logInfo_list", out var entries)
            || entries.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var changes = new List<SeniorChange>();
        foreach (var entry in entries.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object))
        {
            var attributes = new List<SeniorAttribute>();
            AddNumber(attributes, entry, "version", "versao");
            AddNumber(attributes, entry, "userId", "codigo_usuario");
            AddNumber(attributes, entry, "reason", "motivo");
            changes.Add(new SeniorChange(Date(entry), Text(entry, "userName"), attributes));
        }

        return changes;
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

    [GeneratedRegex(@"<changeHistory\b[^>/]*>(?<content>.*?)</changeHistory>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ContentRegex();

    [GeneratedRegex(@"<changeHistory\b[^>/]*>", RegexOptions.IgnoreCase)]
    private static partial Regex OpenTagRegex();
}
