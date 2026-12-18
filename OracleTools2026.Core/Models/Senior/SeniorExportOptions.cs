using OracleTools2026.Services;

namespace OracleTools2026.Models.Senior;

// Selection: itens marcados na lista; null exporta tudo o que for lido.
// IncludeHistory: grava os historico.yaml das portas e das regras; não é um tipo, só complementa os outros.
public sealed record SeniorExportOptions(
    string Owner,
    string Folder,
    bool IncludeWebServices,
    bool IncludeCbds,
    bool IncludeRuleLinks,
    bool IncludeTableDdl,
    bool IncludeSchedules,
    bool IncludeMenu,
    bool IncludeHistory,
    IReadOnlySet<SeniorItemKey>? Selection = null)
{
    public bool HasAnyType =>
        IncludeWebServices || IncludeCbds || IncludeRuleLinks || IncludeTableDdl || IncludeSchedules || IncludeMenu;

    public bool IsPartial => Selection is not null;

    // A exportação grava na subpasta com o nome do schema, que é a raiz dos artefatos dele.
    public string RootFolder => RootFolderFor(Folder, Owner);

    public static string RootFolderFor(string folder, string owner) => Path.Combine(folder, FileNames.ToSafeFileName(owner));

    public bool IsSelected(SeniorItemKey key) => Selection is null || Selection.Contains(key);
}
