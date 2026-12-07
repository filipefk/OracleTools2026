using OracleTools2026.Formatting;
using OracleTools2026.Models.Senior;
using System.Text;

namespace OracleTools2026.Data.Senior;

// O mesmo SRVNAM pode existir em vários provedores (PRVID), e a pasta da exportação é pelo nome. Aqui os
// registros de mesmo nome (e mesma categoria, publicado ou consumido) viram itens com pastas únicas:
// - registros com conteúdo idêntico (atributos, portas e parâmetros) viram um item só, com os PRVIDs juntos;
// - o principal fica com o nome puro: o que tem regra, depois a versão repetida em mais provedores, depois
//   a com mais portas publicadas, depois a de menor PRVID; os demais ganham o sufixo "(provedor N)".
// Registros com regra nunca são unidos: o fonte só é lido na exportação, e a lista da tela precisa gerar os
// mesmos nomes. A ordem não depende da ordem das linhas do banco.
internal static class SeniorServiceGrouper
{
    private const char Separator = '\u0001';

    public static IReadOnlyList<SeniorService> Group(IEnumerable<SeniorServiceRecord> records)
    {
        var services = new List<SeniorService>();
        foreach (var sameName in records
                     .OrderBy(r => r.ServiceName, StringComparer.Ordinal)
                     .ThenBy(r => r.ProviderId)
                     .ThenBy(r => r.ServiceId)
                     .GroupBy(r => (r.IsConsumed, Name: r.ServiceName.ToUpperInvariant())))
        {
            // Dentro de cada grupo os registros seguem a ordem de PRVID; o primeiro representa o grupo.
            var groups = sameName
                .GroupBy(ContentKey, StringComparer.Ordinal)
                .Select(g => g.ToList())
                .OrderByDescending(g => g[0].HasRules)
                .ThenByDescending(g => g.Count)
                .ThenByDescending(g => g[0].PublishedPorts)
                .ThenBy(g => g[0].ProviderId)
                .ThenBy(g => g[0].ServiceId)
                .ToList();

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in groups)
            {
                var first = group[0];
                var name = first.ServiceName;
                if (!used.Add(name))
                {
                    name = $"{first.ServiceName} (provedor {first.ProviderId})";
                    if (!used.Add(name))
                    {
                        name = $"{first.ServiceName} (provedor {first.ProviderId}, serviço {first.ServiceId})";
                        used.Add(name);
                    }
                }

                services.Add(new SeniorService(
                    name,
                    first.ServiceName,
                    first.IsConsumed,
                    group.Select(r => r.ProviderId).ToList(),
                    first.Attributes,
                    first.Ports.Select(p => p with { ServiceFolder = name }).ToList(),
                    group.Max(r => r.LastChange)));
            }
        }

        return services
            .OrderBy(s => s.IsConsumed)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .ToList();
    }

    // O histórico das portas não entra: muda a cada gravação e não diferencia o conteúdo.
    private static string ContentKey(SeniorServiceRecord service)
    {
        if (service.HasRules)
        {
            return $"#{service.ProviderId}|{service.ServiceId}";
        }

        var key = new StringBuilder(service.ServiceName).Append(Separator);
        AppendAttributes(key, service.Attributes);
        foreach (var port in service.Ports)
        {
            key.Append(port.Name).Append(Separator);
            AppendAttributes(key, port.Attributes);
            key.Append(port.ParametersXml ?? "\u0002").Append(Separator);
        }

        return key.ToString();
    }

    private static void AppendAttributes(StringBuilder key, IReadOnlyList<SeniorAttribute> attributes)
    {
        foreach (var attribute in attributes)
        {
            key.Append(attribute.Column).Append('=').Append(YamlText.Format(attribute.Value)).Append(Separator);
        }
    }
}
