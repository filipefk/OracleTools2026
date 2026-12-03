namespace OracleTools2026.Models.Senior;

// Uma gravação registrada pelo próprio Senior (changeHistory do PRMDEF, E098LOG): quando e por quem.
// Attributes traz o resto da linha (versão, empresa, situação...).
public sealed record SeniorChange(DateTime? Date, string User, IReadOnlyList<SeniorAttribute> Attributes);
