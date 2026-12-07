using OracleTools2026.Models.Senior;

namespace OracleTools2026.Data.Senior;

// Um registro da R960SRV (PRVID + SRVID) antes de juntar os que têm o mesmo nome (SeniorServiceGrouper).
// PublishedPorts: portas com TIPSER preenchido. Sem elas e sem regra, o serviço é consumido (definição de
// um WSDL que o sistema chama); um serviço sem portas continua contando como publicado.
internal sealed record SeniorServiceRecord(
    int ProviderId,
    int ServiceId,
    string ServiceName,
    bool HasRules,
    int PublishedPorts,
    IReadOnlyList<SeniorAttribute> Attributes,
    IReadOnlyList<SeniorPort> Ports,
    DateTime? LastChange)
{
    public bool IsConsumed => Ports.Count > 0 && !HasRules && PublishedPorts == 0;
}
