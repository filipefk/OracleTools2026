using OracleTools2026.Formatting;
using OracleTools2026.Models;
using System.Globalization;
using System.Text;

namespace OracleTools2026.Services;

// Relatórios da extração de DDL numa pasta versionada, gravados na pasta escolhida:
// - relatorio-extracao-ddl.txt: resumo da última extração de cada owner, uma seção por owner, feito para ser
//   versionado junto com os arquivos (nome diferente do relatorio-extracao.txt do Senior, para os dois poderem
//   ficar na mesma pasta);
// - "<data-hora> Relatório de extração DDL.txt": o detalhe da extração (erros, gravados, removidos), que não é
//   versionado.
public sealed class DdlExtractionReportWriter
{
    public const string SummaryFileName = "relatorio-extracao-ddl.txt";
    public const string DetailsFileNameSuffix = " Relatório de extração DDL.txt";
    public const string SectionPrefix = "Owner ";
    public const string StartedLabel = "Início:";
    public const string DateTimeFormat = "dd/MM/yyyy HH:mm:ss";

    private const string SummaryHeader = "Relatório das extrações de DDL";
    private const string SummaryDescription = "Resumo da última extração de cada owner. Atualizado a cada extração.";
    private const int LabelWidth = 34;

    public DdlExtractionReportPaths Write(DdlExtractionReport report)
    {
        var name = report.Started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + DetailsFileNameSuffix;
        var details = Path.Combine(report.Folder, name);
        File.WriteAllText(details, BuildDetails(report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var summary = Path.Combine(report.Folder, SummaryFileName);
        SectionedReportFile.Update(summary, SummaryHeader, SummaryDescription, SectionPrefix,
            report.Owners.ToDictionary(o => o.Owner, o => BuildSummary(report, o), StringComparer.OrdinalIgnoreCase));
        return new DdlExtractionReportPaths(details, summary);
    }

    // Seção do owner no relatorio-extracao-ddl.txt.
    public static string BuildSummary(DdlExtractionReport report, DdlOwnerReport owner)
    {
        var text = new StringBuilder();

        void Title(string title)
        {
            text.AppendLine();
            text.AppendLine(title);
            text.AppendLine(new string('-', title.Length));
        }

        void Line(string label, object value) => text.AppendLine(Labeled(label, value));

        var section = SectionPrefix + owner.Owner;
        text.AppendLine(section);
        text.AppendLine(new string('=', section.Length));
        Line(StartedLabel, report.Started.ToString(DateTimeFormat, CultureInfo.InvariantCulture));
        Line("Fim:", report.Finished.ToString(DateTimeFormat, CultureInfo.InvariantCulture));
        Line("Duração:", DisplayFormat.Duration(report.Finished - report.Started));
        Line("Conexão:", report.Connection);
        if (report.Server.Length > 0 && report.Server != report.Connection)
        {
            Line("Servidor:", report.Server);
        }

        Line("Owner:", owner.Owner);
        Line("Cabeçalho nos arquivos:", report.Options.IncludeHeader ? "sim" : "não");
        Line("Erros de compilação nas linhas:", report.Options.InlineCompileErrors ? "sim" : "não");

        var extracted = owner.Written.Concat(owner.Unchanged).ToList();
        Title("Quantidades extraídas");
        Line("Objetos extraídos:", extracted.Count);
        foreach (var group in extracted.GroupBy(i => i.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            Line($"  {group.Key}:", group.Count());
        }

        Title("Arquivos");
        Line("Gravados (novos ou alterados):", owner.Written.Count);
        Line("Sem alteração:", owner.Unchanged.Count);
        Line("Objetos com erro:", owner.Errors.Count);
        if (owner.Removed is null)
        {
            Line("Removidos do banco:", "não verificados");
        }
        else
        {
            Line("Removidos do banco encontrados:", owner.Removed.Count);
            Line("Removidos do banco apagados:", owner.RemovedDeleted);
        }

        return text.ToString().ReplaceLineEndings("\n");
    }

    // Relatório com data e hora no nome: identificação da extração e as listas que não vão para o resumo.
    public static string BuildDetails(DdlExtractionReport report)
    {
        var text = new StringBuilder();

        void Title(string title)
        {
            text.AppendLine();
            text.AppendLine(title);
            text.AppendLine(new string('-', title.Length));
        }

        void Line(string label, object value) => text.AppendLine(Labeled(label, value));

        void List(IReadOnlyCollection<string> items, string empty)
        {
            if (items.Count == 0)
            {
                text.AppendLine(empty);
            }

            foreach (var item in items)
            {
                text.AppendLine("  - " + item);
            }
        }

        const string header = "Relatório de extração de DDL";
        text.AppendLine(header);
        text.AppendLine(new string('=', header.Length));
        text.AppendLine();
        Line("Início:", report.Started.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Fim:", report.Finished.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));
        Line("Conexão:", report.Connection);
        Line("Pasta:", report.Folder);
        Line("Resumo:", Path.Combine(report.Folder, SummaryFileName));
        Line("Owners:", string.Join(", ", report.Owners.Select(o => o.Owner)));

        if (report.Errors.Count > 0)
        {
            Title($"Erros fora dos owners ({report.Errors.Count})");
            List(report.Errors, "Nenhum.");
        }

        foreach (var owner in report.Owners)
        {
            var section = SectionPrefix + owner.Owner;
            text.AppendLine();
            text.AppendLine(section);
            text.AppendLine(new string('=', section.Length));

            Title($"Erros ({owner.Errors.Count})");
            List(owner.Errors, "Nenhum.");

            if (owner.Removed is null)
            {
                Title("Removidos do banco");
                text.AppendLine("Não verificados.");
            }
            else
            {
                Title($"Removidos do banco ({owner.Removed.Count})" +
                      (owner.Removed.Count == 0 ? "" : owner.RemovedDeleted > 0 ? " - apagados" : " - mantidos"));
                List([.. owner.Removed.Select(r => $"{r.DisplayText} - {r.RelativePath}")], "Nenhum.");
            }

            Title($"Gravados ({owner.Written.Count})");
            List([.. owner.Written.Select(i => i.DisplayText)], "Nenhum objeto mudou desde a última extração.");
        }

        return text.ToString();
    }

    private static string Labeled(string label, object value) => label.PadRight(LabelWidth) + value;
}
