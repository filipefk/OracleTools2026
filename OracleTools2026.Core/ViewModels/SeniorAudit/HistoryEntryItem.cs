using OracleTools2026.Formatting;
using OracleTools2026.Models.Senior.Audit;
using System.Globalization;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha do historico.yaml de um artefato.
// isEarlier: no painel de uma alteração, gravação anterior ao commit anterior do artefato (já registrada antes).
public sealed class HistoryEntryItem(SeniorHistoryEntry entry, bool isEarlier = false)
{
    private static readonly HashSet<string> SummaryKeys = new(StringComparer.OrdinalIgnoreCase) { "data", "usuario", "codigo_usuario" };

    private static readonly HashSet<string> CompactSkippedKeys =
        new(StringComparer.OrdinalIgnoreCase) { "data", "usuario", "codigo_usuario", "observacao" };

    public SeniorHistoryEntry Entry { get; } = entry;

    public bool IsEarlier { get; } = isEarlier;

    public DateTime? Date => Entry.Date;

    public string DateText => Entry.Date is { } date && date.TimeOfDay == TimeSpan.Zero
        ? date.ToString("dd/MM/yy", CultureInfo.InvariantCulture)
        : DisplayFormat.Date(Entry.Date);

    public string User => Entry.User;

    public string UserCode => Entry.Get("codigo_usuario") ?? "";

    public string Detail => FieldsText(Entry, SummaryKeys);

    // Sem a observação: nas regras ela repete a descrição em todas as gravações.
    public string CompactDetail => FieldsText(Entry, CompactSkippedKeys);

    public static string FieldsText(SeniorHistoryEntry entry, IReadOnlySet<string> skip) =>
        string.Join(", ", entry.Fields
            .Where(f => !skip.Contains(f.Key) && f.Value.Length > 0)
            .Select(f => $"{f.Key}: {DisplayFormat.SingleLine(f.Value)}"));
}
