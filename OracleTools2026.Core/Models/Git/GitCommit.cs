namespace OracleTools2026.Models.Git;

public sealed record GitCommit(string Sha, DateTime Date, string Author, string Subject, IReadOnlyList<GitFileChange> Files)
{
    public string ShortSha => Sha.Length > 7 ? Sha[..7] : Sha;
}
