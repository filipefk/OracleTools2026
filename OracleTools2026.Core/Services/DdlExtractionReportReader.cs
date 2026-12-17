using System.Globalization;

namespace OracleTools2026.Services;

// Leitura do relatorio-extracao-ddl.txt gravado pelo DdlExtractionReportWriter na pasta versionada.
public sealed class DdlExtractionReportReader
{
    // Início da última extração do owner; null quando o relatório, a seção do owner ou a data não existem.
    public DateTime? GetLastExtractionStart(string folder, string owner)
    {
        var path = Path.Combine(folder, DdlExtractionReportWriter.SummaryFileName);
        var section = SectionedReportFile.ReadSection(path, DdlExtractionReportWriter.SectionPrefix, owner.Trim());
        if (section is null)
        {
            return null;
        }

        var line = section.Split('\n').FirstOrDefault(l => l.StartsWith(DdlExtractionReportWriter.StartedLabel, StringComparison.Ordinal));
        return line is not null &&
               DateTime.TryParseExact(line[DdlExtractionReportWriter.StartedLabel.Length..].Trim(), DdlExtractionReportWriter.DateTimeFormat,
                   CultureInfo.InvariantCulture, DateTimeStyles.None, out var started)
            ? started
            : null;
    }
}
