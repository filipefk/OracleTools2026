namespace OracleTools2026.Models.Senior;

// Script do CBDS (R998SCP), executado na personalização da base. Name é o nome do arquivo: "inicio-<EXEORD>"
// ou "fim-<EXEORD>".
public sealed record SeniorScript(string Name, IReadOnlyList<SeniorAttribute> Attributes, string Sql)
{
    public SeniorItemKey Key => new(SeniorItemKind.Script, Name);

    public string FirstLine => Sql.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
}
