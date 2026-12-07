namespace OracleTools2026.Models.Senior;

// ServiceName é o SRVNAM (vai para o porta.yaml); ServiceFolder é a pasta do serviço na exportação
// (SeniorService.Name), usada no QualifiedName das dependências, avisos e erros.
public sealed record SeniorPort(
    string ServiceName,
    string ServiceFolder,
    string Name,
    IReadOnlyList<SeniorAttribute> Attributes,
    string? ParametersXml,
    string? RuleSource,
    string? RuleError,
    IReadOnlyList<SeniorChange> History)
{
    public string QualifiedName => $"{ServiceFolder}/{Name}";
}
