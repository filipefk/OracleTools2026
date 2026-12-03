namespace OracleTools2026.Models.Senior.Audit;

// Conteúdo de um historico.yaml: chaves de identificação (serviço, porta, módulo...) e as alterações.
public sealed record SeniorHistory(
    string RelativeFile,
    IReadOnlyList<KeyValuePair<string, string>> Header,
    IReadOnlyList<SeniorHistoryEntry> Entries);
