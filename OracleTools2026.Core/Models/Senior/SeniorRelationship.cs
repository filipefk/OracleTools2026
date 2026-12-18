namespace OracleTools2026.Models.Senior;

// Relacionamento do CBDS (R998REL), com os pares de campos (R998RFL). TableName é a tabela de origem (FORTBL).
public sealed record SeniorRelationship(
    string TableName,
    string Name,
    IReadOnlyList<SeniorAttribute> Attributes,
    IReadOnlyList<SeniorRecord> Fields,
    DateTime? LastChange);
