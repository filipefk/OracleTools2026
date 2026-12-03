namespace OracleTools2026.Models.Git;

public sealed record DiffLine(DiffLineKind Kind, string Text, int? OldNumber = null, int? NewNumber = null);
