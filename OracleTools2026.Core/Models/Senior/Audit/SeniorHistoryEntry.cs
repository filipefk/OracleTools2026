namespace OracleTools2026.Models.Senior.Audit;

// Uma linha de "alteracoes" de um historico.yaml, com os campos na ordem do arquivo.
public sealed record SeniorHistoryEntry(DateTime? Date, string User, IReadOnlyList<KeyValuePair<string, string>> Fields)
{
    public string? Get(string key) =>
        Fields.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { Key: not null } field
            ? field.Value
            : null;
}
