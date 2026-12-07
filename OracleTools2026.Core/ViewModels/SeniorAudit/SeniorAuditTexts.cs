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
        SeniorArtifactKind.RuleLink => "Regra",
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

    // Ação de um conjunto de arquivos do mesmo artefato.
    public static string ActionText(IReadOnlyCollection<GitFileChange> files) =>
        files.All(f => f.IsAdded) ? "Incluído"
        : files.All(f => f.IsDeleted) ? "Removido"
        : "Alterado";

    public static string FilesText(IEnumerable<GitFileChange> files) =>
        string.Join(", ", files.Select(f => $"{Path.GetFileName(f.Path)} ({StatusText(f.Status)})"));
}
