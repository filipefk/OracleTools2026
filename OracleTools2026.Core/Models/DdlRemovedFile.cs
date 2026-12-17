namespace OracleTools2026.Models;

// Arquivo da pasta de DDL cujo objeto não existe mais no banco (ou não é visível para o usuário conectado).
public sealed record DdlRemovedFile(string Path, string RelativePath, string Owner, string Name, string Type)
{
    public string QualifiedName => $"{Owner}.{Name}";

    public string DisplayText => $"{QualifiedName} ({Type})";
}
