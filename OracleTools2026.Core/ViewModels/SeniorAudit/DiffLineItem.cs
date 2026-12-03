using OracleTools2026.Models.Git;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Linha de uma diferença (diff) para exibir com números e cores.
public sealed class DiffLineItem(DiffLine line)
{
    public DiffLineKind Kind { get; } = line.Kind;

    public string Text { get; } = line.Text;

    public string OldNumber { get; } = line.OldNumber?.ToString() ?? "";

    public string NewNumber { get; } = line.NewNumber?.ToString() ?? "";

    public string Marker => Kind switch
    {
        DiffLineKind.Added => "+",
        DiffLineKind.Removed => "-",
        _ => ""
    };

    public override string ToString() => Kind switch
    {
        DiffLineKind.Added => "+" + Text,
        DiffLineKind.Removed => "-" + Text,
        DiffLineKind.Context => " " + Text,
        _ => Text
    };
}
