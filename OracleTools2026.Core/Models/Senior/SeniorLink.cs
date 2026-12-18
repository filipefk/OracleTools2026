namespace OracleTools2026.Models.Senior;

// Ligação de um campo com outra tabela (R998LNK), com os pares de campos origem → destino (R998LNF).
public sealed record SeniorLink(
    string TableName, string FieldName, IReadOnlyList<SeniorAttribute> Attributes, IReadOnlyList<SeniorRecord> Fields);
