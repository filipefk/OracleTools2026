using OracleTools2026.Models.Senior.Audit;
using System.Globalization;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Rótulo e valor do resumo da extração, com destaque para o que merece atenção (erros, órfãos, gravados).
public sealed class ReportFieldItem(SeniorReportField field)
{
    public string Label { get; } = field.Label.TrimEnd(':');

    public string Value { get; } = field.Value;

    public bool IsCritical => Number > 0 && Label.Contains("erro", StringComparison.OrdinalIgnoreCase);

    public bool IsCaution => Number > 0 && Label.StartsWith("Órfãos", StringComparison.OrdinalIgnoreCase);

    public bool IsSuccess => Number > 0 && Label.StartsWith("Gravados", StringComparison.OrdinalIgnoreCase);

    // Primeiro número do valor (ex.: "802 (11232 campo(s), 41 índice(s))" -> 802).
    private int? Number
    {
        get
        {
            var digits = new string(Value.TakeWhile(char.IsDigit).ToArray());
            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
        }
    }
}
