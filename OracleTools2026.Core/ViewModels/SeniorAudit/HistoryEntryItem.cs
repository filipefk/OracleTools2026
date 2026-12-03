using OracleTools2026.Formatting;
using OracleTools2026.Models.Senior.Audit;
using System.Globalization;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha do historico.yaml de um artefato.
public sealed class HistoryEntryItem(SeniorHistoryEntry entry)
{
    private static readonly HashSet<string> SummaryKeys = new(StringComparer.OrdinalIgnoreCase) { "data", "usuario", "codigo_usuario" };

    public SeniorHistoryEntry Entry { get; } = entry;

    public DateTime? Date => Entry.Date;

    public string DateText => Entry.Date is { } date && date.TimeOfDay == TimeSpan.Zero
        ? date.ToString("dd/MM/yy", CultureInfo.InvariantCulture)
        : DisplayFormat.Date(Entry.Date);

    public string User => Entry.User;

    public string UserCode => Entry.Get("codigo_usuario") ?? "";

    public string Detail => FieldsText(Entry, SummaryKeys);

    public static string FieldsText(SeniorHistoryEntry entry, IReadOnlySet<string> skip) =>
        string.Join(", ", entry.Fields
            .Where(f => !skip.Contains(f.Key) && f.Value.Length > 0)
            .Select(f => $"{f.Key}: {DisplayFormat.SingleLine(f.Value)}"));
}
