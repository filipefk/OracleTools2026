namespace OracleTools2026.Models.Senior;

// Agendamento (E000AGE, sem a senha) com a periodicidade (R999AGE). Code é o CODPRA, nome do arquivo.
public sealed record SeniorSchedule(
    string Code,
    string Description,
    IReadOnlyList<SeniorAttribute> Attributes,
    IReadOnlyList<SeniorAttribute> Periodicity,
    string Sql,
    string MessageText,
    DateTime? LastChange)
{
    public SeniorItemKey Key => new(SeniorItemKind.Schedule, Code);
}
