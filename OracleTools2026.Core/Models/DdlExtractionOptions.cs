namespace OracleTools2026.Models;

// VersionControlled: pasta versionada pelo git; o texto gerado só muda quando o objeto muda (cabeçalho sem datas
// da extração e da compilação, sequence sem o último número).
public sealed record DdlExtractionOptions(bool IncludeHeader, bool InlineCompileErrors, bool VersionControlled = false);
