using OracleTools2026.Formatting;
using OracleTools2026.Models.Senior;
using System.Globalization;
using System.Text;

namespace OracleTools2026.Services;

// Grava o relatório da exportação na pasta escolhida (fora da subpasta do schema, para não virar órfão nem
// artefato), com a data, a hora e o schema no nome.
public sealed class SeniorExportReportWriter
{
    private const string FileNameSuffix = " Relatório de extração.txt";

    public string Write(SeniorExportReport report)
    {
        var name = report.Started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + " " +
                   FileNames.ToSafeFileName(report.Options.Owner) + FileNameSuffix;
        var path = Path.Combine(report.Options.Folder, name);
        File.WriteAllText(path, Build(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    public static string Build(SeniorExportReport report)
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

        void Line(string label, object value) => text.AppendLine($"{label,-32}{value}");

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
        Line("Duração:", DisplayFormat.Duration(report.Finished - report.Started));
        Line("Conexão:", report.Connection);
        if (report.Server.Length > 0 && report.Server != report.Connection)
        {
            Line("Servidor:", report.Server);
        }

        Line("Schema do Senior:", options.Owner);
        Line("Pasta dos artefatos:", options.RootFolder);
        Line("Tipos exportados:", string.Join(", ", Types(options)));
        Line("Exportação:", options.IsPartial
            ? $"parcial ({options.Selection!.Count} de {report.ListedItems} item(ns) da lista marcados)"
            : report.ListedItems > 0 ? $"completa ({report.ListedItems} item(ns) na lista)" : "completa (sem listar antes)");

        Title("Quantidades extraídas");
        var items = data.Items(options);
        Line("Itens exportados:", items.Count);
        if (options.IncludeWebServices)
        {
            var ports = data.Services.SelectMany(s => s.Ports).ToList();
            Line("Webservices:", data.Services.Count);
            Line("Portas:", ports.Count);
            Line("Portas com parâmetros:", ports.Count(p => p.ParametersXml is not null));
            Line("Regras decodificadas:", ports.Count(p => p.RuleSource is not null));
            Line("Regras com erro na decodificação:", ports.Count(p => p.RuleError is not null));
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
            Line("Tabelas padrão com campos USU_*:", $"{data.StandardTableFields.Select(f => f.TableName).Distinct(StringComparer.OrdinalIgnoreCase).Count()} " +
                                                     $"({data.StandardTableFields.Count} campo(s))");
            Line("Listas:", $"{data.Lists.Count} ({data.Lists.Sum(l => l.Items.Count)} item(ns))");
            Line("Visões:", data.Views.Count);
        }

        if (options.IncludeRuleLinks)
        {
            Line("Regras com vínculos (E098REG):", $"{data.RuleLinks.Count} ({data.RuleLinks.Sum(r => r.Links.Count)} vínculo(s))");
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

        var duplicates = items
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

        if (options.IncludeHistory && (options.IncludeWebServices || options.IncludeRuleLinks))
        {
            yield return "Histórico (quem alterou)";
        }
    }

    private static string KindText(SeniorItemKind kind) => kind switch
    {
        SeniorItemKind.WebService => "Webservice",
        SeniorItemKind.Table => "Tabela",
        SeniorItemKind.StandardTableFields => "Campos em tabela padrão",
        SeniorItemKind.List => "Lista",
        SeniorItemKind.View => "Visão",
        SeniorItemKind.RuleLink => "Regra",
        _ => kind.ToString()
    };
}
