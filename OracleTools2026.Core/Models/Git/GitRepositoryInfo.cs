namespace OracleTools2026.Models.Git;

// Folder: pasta aberta na ferramenta (diretório de trabalho do git). Prefix: caminho dela dentro do
// repositório ("" na raiz, senão terminado em "/"). O git devolve os caminhos a partir da raiz do
// repositório; a ferramenta usa caminhos relativos à pasta.
public sealed record GitRepositoryInfo(string Folder, string TopLevel, string Prefix, string Branch, GitCommit? Head)
{
    public string? ToFolderPath(string repositoryPath) =>
        Prefix.Length == 0 ? repositoryPath
        : repositoryPath.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? repositoryPath[Prefix.Length..]
        : null;

    // Caminho relativo à pasta aberta -> caminho a partir da raiz do repositório (usado em "<rev>:<caminho>").
    public string ToRepositoryPath(string folderPath) => Prefix + folderPath.Replace('\\', '/');
}
