namespace OracleTools2026.Models.Senior;

// Um webservice da exportação. ServiceName é o SRVNAM; Name é o nome da pasta, igual ao SRVNAM ou, quando
// o mesmo nome tem conteúdo diferente em outro provedor, "SRVNAM (provedor N)". Providers traz os PRVIDs
// dos registros idênticos que viraram este item. Consumidos são os serviços que o sistema chama (WSDL
// importado, sem TIPSER nem regra) e vão para outra pasta.
public sealed record SeniorService(
    string Name,
    string ServiceName,
    bool IsConsumed,
    IReadOnlyList<int> Providers,
    IReadOnlyList<SeniorAttribute> Attributes,
    IReadOnlyList<SeniorPort> Ports,
    DateTime? LastChange)
{
    public SeniorItemKey Key => new(IsConsumed ? SeniorItemKind.ConsumedWebService : SeniorItemKind.WebService, Name);
}
