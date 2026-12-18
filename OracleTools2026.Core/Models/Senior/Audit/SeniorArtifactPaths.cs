using OracleTools2026.Services;
using System.Text;

namespace OracleTools2026.Models.Senior.Audit;

// Liga um arquivo do repositório ao artefato, pela estrutura de pastas gravada pela exportação:
//   <SCHEMA>/dependencias.yaml
//   <SCHEMA>/webservices/<serviço>/servico.yaml e <SCHEMA>/webservices/<serviço>/<porta>/*
//   <SCHEMA>/webservices-consumidos/<serviço>/... (mesma estrutura, serviços que o sistema chama)
//   <SCHEMA>/cbds/{tabelas,campos,listas,visoes,scripts}/<nome>.*
//   <SCHEMA>/regras/<módulo>/<identificador>/*
//   <SCHEMA>/agendamentos/<código>.yaml e <SCHEMA>/menu/modulo-<módulo>.yaml
//   relatorio-extracao.txt (raiz)
// Serve também para arquivos que não existem mais (removidos, vistos só no Git).
public static class SeniorArtifactPaths
{
    public const string HistoryFileName = "historico.yaml";
    public const string DependenciesFileName = "dependencias.yaml";

    public static SeniorArtifact? FromFile(string relativeFile)
    {
        var path = relativeFile.Replace('\\', '/').Trim('/');
        var parts = path.Split('/');
        if (parts.Any(p => p.Length == 0))
        {
            return null;
        }

        if (parts.Length == 1)
        {
            return parts[0].Equals(SeniorExportReportWriter.SummaryFileName, StringComparison.OrdinalIgnoreCase)
                ? Create(path, "", SeniorArtifactKind.ExtractionReport, "", parts[0], Literal(path), "")
                : null;
        }

        var schema = parts[0];
        if (schema.StartsWith('.'))
        {
            return null;
        }

        switch (parts[1].ToLowerInvariant())
        {
            case DependenciesFileName when parts.Length == 2:
                return Create(path, schema, SeniorArtifactKind.Dependencies, "", parts[1], Literal(path), schema);

            case SeniorExportWriter.WebServicesFolder or SeniorExportWriter.ConsumedWebServicesFolder when parts.Length == 4:
                {
                    var folder = Join(parts, 3);
                    var kind = IsConsumed(parts[1]) ? SeniorArtifactKind.ConsumedWebService : SeniorArtifactKind.WebService;
                    return Create(folder, schema, kind, "", parts[2], Glob(folder) + "/*", folder);
                }

            case SeniorExportWriter.WebServicesFolder or SeniorExportWriter.ConsumedWebServicesFolder when parts.Length == 5:
                {
                    var folder = Join(parts, 4);
                    var kind = IsConsumed(parts[1]) ? SeniorArtifactKind.ConsumedPort : SeniorArtifactKind.Port;
                    return Create(folder, schema, kind, parts[2], parts[3], Literal(folder), folder);
                }

            case "cbds" when parts.Length == 4 && CbdsKind(parts[2]) is { } kind:
                return CreateFlat(parts, schema, kind);

            case SeniorExportWriter.SchedulesFolder when parts.Length == 3:
                return CreateFlat(parts, schema, SeniorArtifactKind.Schedule);

            case SeniorExportWriter.MenuFolder when parts.Length == 3:
                return CreateFlat(parts, schema, SeniorArtifactKind.Menu);

            case "regras" when parts.Length == 5:
                {
                    var folder = Join(parts, 4);
                    return Create(folder, schema, SeniorArtifactKind.RuleLink, parts[2], parts[3], Literal(folder), folder);
                }

            default:
                return null;
        }
    }

    public static string WebServiceId(string schema, string service, bool consumed = false) =>
        $"{schema}/{(consumed ? SeniorExportWriter.ConsumedWebServicesFolder : SeniorExportWriter.WebServicesFolder)}/{service}";

    private static bool IsConsumed(string folder) =>
        folder.Equals(SeniorExportWriter.ConsumedWebServicesFolder, StringComparison.OrdinalIgnoreCase);

    // Arquivos da raiz do repositório que não são artefatos e ficam fora da auditoria.
    private static readonly HashSet<string> IgnoredRootFiles = new([".gitignore", "CLAUDE.md", "README.md"],
        StringComparer.OrdinalIgnoreCase);

    public static bool IsIgnored(string relativeFile) =>
        IgnoredRootFiles.Contains(relativeFile.Replace('\\', '/').Trim('/'));

    private static SeniorArtifactKind? CbdsKind(string folder) => folder.ToLowerInvariant() switch
    {
        "tabelas" => SeniorArtifactKind.Table,
        "campos" => SeniorArtifactKind.StandardTableFields,
        "listas" => SeniorArtifactKind.List,
        "visoes" => SeniorArtifactKind.View,
        "scripts" => SeniorArtifactKind.Script,
        _ => null
    };

    // Artefato sem pasta própria: os arquivos têm o nome dele (tabela: <nome>.yaml e <nome>.oracle.sql).
    private static SeniorArtifact CreateFlat(string[] parts, string schema, SeniorArtifactKind kind)
    {
        var name = parts[^1].Split('.')[0];
        var folder = Join(parts, parts.Length - 1);
        var id = folder + "/" + name;
        return Create(id, schema, kind, "", name, Glob(id) + ".*", folder);
    }

    private static SeniorArtifact Create(string id, string schema, SeniorArtifactKind kind, string container, string name,
        string pathSpec, string folder) =>
        new(id, schema, kind, container, name, pathSpec, folder, []);

    private static string Join(string[] parts, int count) => string.Join('/', parts.Take(count));

    private static string Literal(string path) => ":(literal)" + path;

    // Pathspec com curinga: os caracteres especiais do nome são escapados.
    private static string Glob(string path)
    {
        var text = new StringBuilder(":(glob)");
        foreach (var c in path)
        {
            if (c is '*' or '?' or '[' or ']' or '\\')
            {
                text.Append('\\');
            }

            text.Append(c);
        }

        return text.ToString();
    }
}
