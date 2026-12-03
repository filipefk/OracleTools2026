namespace OracleTools2026.Models.Senior.Audit;

// Artefato do repositório da exportação Senior. Caminhos relativos à pasta do repositório, com "/".
// Id: pasta do artefato (porta, regra, serviço) ou pasta + nome (itens do CBDS), único no repositório.
// Container: serviço da porta ou módulo da regra. PathSpec: pathspec do git que cobre só os arquivos do
// artefato. Folder: pasta onde ficam os arquivos. Files: arquivos que existem no disco (vazio para um
// artefato que só aparece no histórico do Git, já removido).
public sealed record SeniorArtifact(
    string Id,
    string Schema,
    SeniorArtifactKind Kind,
    string Container,
    string Name,
    string PathSpec,
    string Folder,
    IReadOnlyList<string> Files)
{
    public string FullName => Container.Length > 0 ? $"{Container}/{Name}" : Name;

    public bool Exists => Files.Count > 0;
}
