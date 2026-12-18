using OracleTools2026.Models.Git;
using OracleTools2026.Models.Senior.Audit;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Textos comuns às listas da auditoria.
public static class SeniorAuditTexts
{
    public static string KindText(SeniorArtifactKind kind) => kind switch
    {
        SeniorArtifactKind.WebService => "Webservice",
        SeniorArtifactKind.Port => "Porta",
        SeniorArtifactKind.ConsumedWebService => "Webservice consumido",
        SeniorArtifactKind.ConsumedPort => "Porta consumida",
        SeniorArtifactKind.Table => "Tabela",
        SeniorArtifactKind.StandardTableFields => "Campos em tabela padrão",
        SeniorArtifactKind.List => "Lista",
        SeniorArtifactKind.View => "Visão",
        SeniorArtifactKind.Script => "Script",
        SeniorArtifactKind.RuleLink => "Regra",
        SeniorArtifactKind.Schedule => "Agendamento",
        SeniorArtifactKind.Menu => "Menu",
        SeniorArtifactKind.Dependencies => "Dependências",
        SeniorArtifactKind.ExtractionReport => "Relatório de extração",
        _ => kind.ToString()
    };

    public static string StatusText(string status) => status switch
    {
        "A" => "incluído",
        "D" => "removido",
        "M" => "alterado",
        "?" => "novo",
        _ => status
    };

    public const string SavedWithoutChangeText = "Gravado sem alteração";

    // Ação de um conjunto de arquivos do mesmo artefato.
    public static string ActionText(IReadOnlyCollection<GitFileChange> files) =>
        IsSavedWithoutChange(files) ? SavedWithoutChangeText
        : files.All(f => f.IsAdded) ? "Incluído"
        : files.All(f => f.IsDeleted) ? "Removido"
        : "Alterado";

    // Só o historico.yaml mudou (ou foi incluído): a porta foi salva no Senior sem alteração no conteúdo exportado.
    public static bool IsSavedWithoutChange(IReadOnlyCollection<GitFileChange> files) =>
        files.Count > 0 &&
        files.All(f => !f.IsDeleted &&
                       Path.GetFileName(f.Path).Equals(SeniorArtifactPaths.HistoryFileName, StringComparison.OrdinalIgnoreCase));

    // O historico.yaml vai por último: os outros arquivos mostram o que mudou de fato.
    public static IEnumerable<GitFileChange> HistoryLast(IEnumerable<GitFileChange> files) =>
        files.OrderBy(f => Path.GetFileName(f.Path).Equals(SeniorArtifactPaths.HistoryFileName, StringComparison.OrdinalIgnoreCase));

    public static string FilesText(IEnumerable<GitFileChange> files) =>
        string.Join(", ", HistoryLast(files).Select(f => $"{Path.GetFileName(f.Path)} ({StatusText(f.Status)})"));
}
