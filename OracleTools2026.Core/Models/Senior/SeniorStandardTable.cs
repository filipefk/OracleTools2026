namespace OracleTools2026.Models.Senior;

// Personalizações de uma tabela que não é USU_T*: campos e índices USU_*, ligações e relacionamentos. Existe
// quando a tabela tem pelo menos um deles.
public sealed record SeniorStandardTable(
    string Name,
    IReadOnlyList<SeniorField> Fields,
    IReadOnlyList<SeniorIndex> Indexes,
    IReadOnlyList<SeniorLink> Links,
    IReadOnlyList<SeniorRelationship> Relationships,
    DateTime? LastChange)
{
    public SeniorItemKey Key => new(SeniorItemKind.StandardTableFields, Name);
}
