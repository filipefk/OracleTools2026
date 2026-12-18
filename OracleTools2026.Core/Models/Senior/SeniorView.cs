namespace OracleTools2026.Models.Senior;

public sealed record SeniorView(
    string Name, IReadOnlyList<SeniorAttribute> Attributes, string Sql, IReadOnlyList<SeniorLink> Links, DateTime? LastChange);
