namespace OracleTools2026.Models.Git;

// Status: A (incluído), M (alterado), D (removido), T (tipo), ? (novo, não rastreado - só nas pendências).
// Path: relativo à pasta aberta na ferramenta, com "/".
public sealed record GitFileChange(string Status, string Path)
{
    public bool IsUntracked => Status == "?";

    public bool IsAdded => Status is "A" or "?";

    public bool IsDeleted => Status == "D";
}
