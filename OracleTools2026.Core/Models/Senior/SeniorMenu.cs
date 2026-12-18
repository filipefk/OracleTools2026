namespace OracleTools2026.Models.Senior;

// Menu geral (R999MEN com CODUSU = 0) de um módulo. Name é o nome do arquivo: "modulo-<MODID>".
public sealed record SeniorMenu(string Name, IReadOnlyList<SeniorAttribute> Attributes, IReadOnlyList<SeniorRecord> Items)
{
    public SeniorItemKey Key => new(SeniorItemKind.Menu, Name);
}
