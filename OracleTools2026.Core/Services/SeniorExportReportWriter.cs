using OracleTools2026.Formatting;
using OracleTools2026.Models.Senior;
using System.Globalization;
using System.Text;

namespace OracleTools2026.Services;

// Grava os relatórios da exportação na pasta escolhida (fora da subpasta do schema, para não virarem órfãos
// nem artefatos):
// - relatorio-extracao.txt: resumo da última extração de cada schema, uma seção por schema, feito para ser
//   versionado junto com os artefatos (UTF-8 sem BOM e LF, como eles);
// - "<data-hora> <schema> Relatório de extração.txt": o detalhe da extração (listas de erros, avisos, itens
//   gravados...), que não é versionado.
public sealed class SeniorExportReportWriter
{
    // Formato dos nomes e das seções, usado também pela leitura (SeniorExportReportReader).
    public const string SummaryFileName = "relatorio-extracao.txt";
    public const string DetailsFileNameSuffix = " Relatório de extração.txt";
    public const string SectionPrefix = "Schema ";

    private const string SummaryHeader = "Relatório das extrações de artefatos Senior";
    private const string SummaryDescription = "Resumo da última extração de cada schema. Atualizado a cada extração.";
    private const int LabelWidth = 34;

    public SeniorExportReportPaths Write(SeniorExportReport report)
    {
        var name = report.Started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " +
                   FileNames.ToSafeFileName(report.Options.Owner) + DetailsFileNameSuffix;
        var details = Path.Combine(report.Options.Folder, name);
        File.WriteAllText(details, BuildDetails(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var summary = Path.Combine(report.Options.Folder, SummaryFileName);
        SectionedReportFile.Update(summary, SummaryHeader, SummaryDescription, SectionPrefix,
            new Dictionary<string, string> { [report.Options.Owner] = BuildSummary(report) });
        return new SeniorExportReportPaths(details, summary);
    }

    // Seção do schema no relatorio-extracao.txt.
    public static string BuildSummary(SeniorExportReport report)
    {
        var options = report.Options;
        var data = report.Data;
        var result = report.Result;
        var text = new StringBuilder();

        void Title(string title)
        {
            text.AppendLine();
            text.AppendLine(title);
            text.AppendLine(new string('-', title.Length));
        }

        void Line(string label, object value) => text.AppendLine(Labeled(label, value));

        var section = SectionPrefix + options.Owner;
        text.AppendLine(section);
        text.AppendLine(new string('=', section.Length));
        Line("Início:", report.Started.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Fim:", report.Finished.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Duração:", DisplayFormat.Duration(report.Finished - report.Started));
        Line("Conexão:", report.Connection);
        if (report.Server.Length > 0 && report.Server != report.Connection)
        {
            Line("Servidor:", report.Server);
        }

        Line("Schema do Senior:", options.Owner);
        Line("Tipos exportados:", string.Join(", ", Types(options)));
        Line("Exportação:", options.IsPartial
            ? $"parcial ({options.Selection!.Count} de {report.ListedItems} item(ns) da lista marcados)"
            : report.ListedItems > 0 ? $"completa ({report.ListedItems} item(ns) na lista)" : "completa (sem listar antes)");

        Title("Quantidades extraídas");
        Line("Itens exportados:", data.Items(options).Count);
        if (options.IncludeWebServices)
        {
            var consumed = data.Services.Where(s => s.IsConsumed).ToList();
            var ports = data.Services.Where(s => !s.IsConsumed).SelectMany(s => s.Ports).ToList();
            Line("Webservices:", data.Services.Count - consumed.Count);
            Line("Portas:", ports.Count);
            Line("Portas com parâmetros:", ports.Count(p => p.ParametersXml is not null));
            Line("Regras decodificadas:", ports.Count(p => p.RuleSource is not null));
            Line("Regras com erro na decodificação:", ports.Count(p => p.RuleError is not null));
            Line("Webservices consumidos:", $"{consumed.Count} ({consumed.Sum(s => s.Ports.Count)} porta(s))");
            if (report.Dependencies is { } dependencies)
            {
                Line("Regras com dependências:", dependencies.Dependencies.Count(d => d.Calls.Count > 0 || d.Tables.Count > 0));
                Line("Chamadas a serviços:", dependencies.Dependencies.Sum(d => d.Calls.Count) +
                                             $" ({dependencies.Dependencies.Sum(d => d.Calls.Count(c => c.IsStandard))} a serviços padrão Senior)");
                Line("Tabelas usadas nas regras:", dependencies.Dependencies
                    .SelectMany(d => d.Tables).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            }
        }

        if (options.IncludeCbds)
        {
            Line("Tabelas USU_T*:", $"{data.Tables.Count} ({data.Tables.Sum(t => t.Fields.Count)} campo(s), {data.Tables.Sum(t => t.Indexes.Count)} índice(s))");
            Line("Tabelas padrão com campos USU_*:", $"{data.StandardTables.Count(t => t.Fields.Count > 0)} " +
                                                     $"({data.StandardTables.Sum(t => t.Fields.Count)} campo(s))");
            Line("Índices USU_* em tabelas padrão:", data.StandardTables.Sum(t => t.Indexes.Count));
            Line("Ligações de campos:", data.LinkCount);
            Line("Relacionamentos:", data.RelationshipCount);
            Line("Listas:", $"{data.Lists.Count} ({data.Lists.Sum(l => l.Items.Count)} item(ns))");
            Line("Visões:", data.Views.Count);
            Line("Scripts do CBDS:", data.Scripts.Count);
        }

        if (options.IncludeRuleLinks)
        {
            Line("Regras com vínculos (E098REG):", $"{data.RuleLinks.Count} ({data.RuleLinks.Sum(r => r.Links.Count)} vínculo(s))");
        }

        if (options.IncludeSchedules)
        {
            Line("Agendamentos:", data.Schedules.Count);
        }

        if (options.IncludeMenu)
        {
            Line("Itens de menu:", $"{data.Menus.Sum(m => m.Items.Count)} ({data.Menus.Count} módulo(s))");
        }

        if (options.IncludeTableDdl)
        {
            Line("DDL de tabelas geradas:", data.TableDdls.Count(d => d.Ddl is not null));
            Line("DDL de tabelas com erro:", data.TableDdls.Count(d => d.Ddl is null));
        }

        Title("Arquivos");
        Line("Gravados (novos ou alterados):", result.Written);
        Line("Sem alteração:", result.Unchanged);
        Line("Itens com erro:", result.ItemOutcomes.Count(o => o.Outcome == SeniorItemOutcome.Error));
        if (report.Orphans is null)
        {
            Line("Órfãos:", "não verificados (exportação parcial)");
        }
        else
        {
            Line("Órfãos encontrados:", report.Orphans.Count);
            Line("Órfãos apagados:", report.OrphansDeleted);
        }

        return text.ToString().ReplaceLineEndings("\n");
    }

    // Relatório com data e hora no nome: identificação da extração e as listas que não vão para o resumo.
    public static string BuildDetails(SeniorExportReport report)
    {
        var options = report.Options;
        var data = report.Data;
        var result = report.Result;
        var text = new StringBuilder();

        void Title(string title)
        {
            text.AppendLine();
            text.AppendLine(title);
            text.AppendLine(new string('-', title.Length));
        }

        void Line(string label, object value) => text.AppendLine(Labeled(label, value));

        void List(IEnumerable<string> items)
        {
            foreach (var item in items)
            {
                text.AppendLine("  - " + item);
            }
        }

        const string header = "Relatório de extração de artefatos Senior";
        text.AppendLine(header);
        text.AppendLine(new string('=', header.Length));
        text.AppendLine();
        Line("Início:", report.Started.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Fim:", report.Finished.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Schema do Senior:", options.Owner);
        Line("Pasta dos artefatos:", options.RootFolder);
        Line("Resumo:", Path.Combine(options.Folder, SummaryFileName));

        var duplicates = data.Items(options)
            .GroupBy(i => i.Key)
            .Where(g => g.Count() > 1)
            .Select(g => $"{KindText(g.Key.Kind)} {g.Key.Name} ({g.Count()} vezes)")
            .ToList();
        Title($"Nomes repetidos no banco ({duplicates.Count})");
        if (duplicates.Count == 0)
        {
            text.AppendLine("Nenhum.");
        }
        else
        {
            text.AppendLine("Os registros com o mesmo nome geram os mesmos arquivos; só o primeiro foi gravado.");
            List(duplicates);
        }

        if (options.IncludeWebServices)
        {
            var secrets = report.Dependencies?.SecretWarnings ?? [];
            Title($"Possíveis credenciais expostas no fonte das regras ({secrets.Count})");
            if (secrets.Count == 0)
            {
                text.AppendLine("Nenhuma.");
            }
            else
            {
                text.AppendLine("Revise antes do commit.");
                List(secrets);
            }
        }

        if (data.Warnings.Count > 0)
        {
            Title($"Avisos ({data.Warnings.Count})");
            List(data.Warnings);
        }

        var errors = report.Errors.Concat(result.Errors).ToList();
        Title($"Erros ({errors.Count})");
        if (errors.Count == 0)
        {
            text.AppendLine("Nenhum.");
        }
        else
        {
            List(errors);
        }

        if (report.NotFound.Count > 0)
        {
            Title($"Itens da lista não encontrados nesta exportação ({report.NotFound.Count})");
            text.AppendLine("Não existem mais no banco ou não foram lidos.");
            List(report.NotFound.Select(k => $"{KindText(k.Kind)} {k.Name}"));
        }

        if (report.NotCheckedItems > 0)
        {
            Title("Itens não marcados");
            text.AppendLine($"{report.NotCheckedItems} item(ns) da lista não foram exportados por não estarem marcados.");
        }

        if (report.Orphans is { Count: > 0 } orphans)
        {
            Title($"Arquivos órfãos ({orphans.Count}) - {(report.OrphansDeleted > 0 ? "apagados" : "mantidos")}");
            List(orphans.Select(o => Path.GetRelativePath(options.RootFolder, o)));
        }

        var changed = result.ItemOutcomes.Where(o => o.Outcome == SeniorItemOutcome.Written).ToList();
        Title($"Itens gravados ({changed.Count})");
        if (changed.Count == 0)
        {
            text.AppendLine("Nenhum item mudou desde a última exportação.");
        }
        else
        {
            List(changed.Select(o => $"{KindText(o.Key.Kind)} {o.Key.Name}"));
        }

        return text.ToString();
    }

    private static string Labeled(string label, object value) => label.PadRight(LabelWidth) + value;

    private static IEnumerable<string> Types(SeniorExportOptions options)
    {
        if (options.IncludeWebServices)
        {
            yield return "Webservices";
        }

        if (options.IncludeCbds)
        {
            yield return "CBDS";
        }

        if (options.IncludeRuleLinks)
        {
            yield return "Vínculos de regras (E098REG)";
        }

        if (options.IncludeTableDdl)
        {
            yield return "DDL das tabelas USU_T*";
        }

        if (options.IncludeSchedules)
        {
            yield return "Agendamentos";
        }

        if (options.IncludeMenu)
        {
            yield return "Menu";
        }

        if (options.IncludeHistory && (options.IncludeWebServices || options.IncludeRuleLinks))
        {
            yield return "Histórico (quem alterou)";
        }
    }

    private static string KindText(SeniorItemKind kind) => kind switch
    {
        SeniorItemKind.WebService => "Webservice",
        SeniorItemKind.ConsumedWebService => "Webservice consumido",
        SeniorItemKind.Table => "Tabela",
        SeniorItemKind.StandardTableFields => "Campos em tabela padrão",
        SeniorItemKind.List => "Lista",
        SeniorItemKind.View => "Visão",
        SeniorItemKind.Script => "Script",
        SeniorItemKind.RuleLink => "Regra",
        SeniorItemKind.Schedule => "Agendamento",
        SeniorItemKind.Menu => "Menu",
        _ => kind.ToString()
    };
}
