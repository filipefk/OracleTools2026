using Oracle.ManagedDataAccess.Client;
using OracleTools2026.Models;
using OracleTools2026.Models.Senior;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OracleTools2026.Data.Senior;

// Exceção documentada no CLAUDE.md: única classe que consulta tabelas de aplicação (as do Senior), só com
// SELECT e só em R960SRV, R960PRT, R960RUL, nas R998* de ReadCbdsTables, E098REG, E098LOG, R999USU (só o nome do
// usuário), E000AGE, R999AGE e R999MEN (só o menu geral). A R960PRV (credenciais) e a coluna E000AGE.SENUSU (senha)
// nunca são lidas. Das outras R998*, só se verifica se têm dados (FindUnreadCbdsTablesAsync).
// O schema não pode ser bind variable no FROM: só é aceito se estiver na lista de GetOwnersAsync e entra
// no SQL com OracleExtensions.Quote.
public sealed partial class SeniorRepository(IOracleSession session, SeniorRuleDecoder decoder)
{
    private const string StandardServicePrefix = "com.senior.";

    private static readonly string[] ViewTextColumns = ["VIWSQL", "VIWTXT", "VIWDEF", "SQLVIW", "TXTVIW", "SQLTXT", "SQLCMD"];

    // Toda tabela do CBDS precisa estar numa destas duas listas; as que não estão e têm dados viram aviso.
    private static readonly string[] ReadCbdsTables =
    [
        "R998TBL", "R998FLD", "R998IND", "R998FND", "R998LST", "R998LSF", "R998VIW",
        "R998LNK", "R998LNF", "R998REL", "R998RFL", "R998SCP"
    ];

    private static readonly string[] ExcludedCbdsTables =
    [
        "R998CTG", // campos por tela: quase tudo é preferência de usuário
        "R998UFM", // datas por tela: preferência de usuário
        "R998SPN", // procedures padrão do sistema: catálogo da Senior, o código cabe à extração de DDL
        "R998USP"  // parâmetros das procedures da R998SPN
    ];

    public async Task<IReadOnlyList<string>> GetOwnersAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await session.OpenConnectionAsync(cancellationToken);
        return await GetOwnersAsync(connection, cancellationToken);
    }

    public Task<SeniorExportData> ExportAsync(
        SeniorExportOptions options, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default) =>
        ReadAsync(options, listing: false, progress, cancellationToken);

    // Itens que a exportação geraria, para a lista da tela: não lê nem decodifica as regras (R960RUL) e não
    // extrai DDL. Sem o CBDS, as tabelas USU_T* são lidas mesmo assim para aparecerem na lista do DDL.
    public async Task<(IReadOnlyList<SeniorItemSummary> Items, IReadOnlyList<string> Warnings)> ListItemsAsync(
        SeniorExportOptions options, IProgress<ProgressInfo>? progress = null, CancellationToken cancellationToken = default)
    {
        var data = await ReadAsync(options, listing: true, progress, cancellationToken);
        return (data.Items(options), data.Warnings);
    }

    private async Task<SeniorExportData> ReadAsync(
        SeniorExportOptions options, bool listing, IProgress<ProgressInfo>? progress, CancellationToken cancellationToken)
    {
        await using var connection = await session.OpenConnectionAsync(cancellationToken);

        var owners = await GetOwnersAsync(connection, cancellationToken);
        var owner = owners.FirstOrDefault(o => o == options.Owner)
            ?? throw new InvalidOperationException($"O schema {options.Owner} não tem as tabelas do Senior (R960SRV) ou não está acessível.");
        var schema = OracleExtensions.Quote(owner);

        var readTables = options.IncludeCbds || (listing && options.IncludeTableDdl);
        var extractDdl = options.IncludeTableDdl && !listing;

        // O total cresce com o número de tabelas do DDL, conhecido só depois de ler as tabelas.
        var totalSteps = (options.IncludeWebServices ? 1 : 0) + (readTables ? 1 : 0) + (options.IncludeCbds ? 5 : 0)
            + (options.IncludeRuleLinks ? 1 : 0) + (options.IncludeSchedules ? 1 : 0) + (options.IncludeMenu ? 1 : 0)
            + (extractDdl && !readTables ? 1 : 0);
        var step = 0;
        void Report(string message) => progress?.Report(new ProgressInfo(++step, totalSteps, message));

        IReadOnlyList<SeniorService> services = [];
        IReadOnlyList<SeniorTable> tables = [];
        IReadOnlyList<SeniorStandardTable> standardTables = [];
        IReadOnlyList<SeniorList> lists = [];
        IReadOnlyList<SeniorView> views = [];
        IReadOnlyList<SeniorScript> scripts = [];
        IReadOnlyList<SeniorRuleLink> ruleLinks = [];
        IReadOnlyList<SeniorSchedule> schedules = [];
        IReadOnlyList<SeniorMenu> menus = [];
        IReadOnlyList<SeniorTableDdl> ddls = [];
        var warnings = new List<string>();

        if (options.IncludeWebServices)
        {
            Report("Lendo webservices");
            services = await ReadServicesAsync(connection, schema, readRules: !listing,
                readHistory: !listing && options.IncludeHistory, warnings, cancellationToken);
        }

        if (readTables)
        {
            Report("Lendo tabelas do CBDS");
            tables = await ReadTablesAsync(connection, schema, cancellationToken);
        }

        if (options.IncludeCbds)
        {
            Report("Lendo campos de usuário em tabelas padrão");
            var standardFields = await ReadStandardTableFieldsAsync(connection, schema, cancellationToken);
            var standardIndexes = await ReadStandardTableIndexesAsync(connection, schema, cancellationToken);
            Report("Lendo listas do CBDS");
            lists = await ReadListsAsync(connection, schema, cancellationToken);
            Report("Lendo visões do CBDS");
            views = await ReadViewsAsync(connection, schema, cancellationToken);
            Report("Lendo ligações de campos do CBDS");
            var links = await ReadLinksAsync(connection, schema, cancellationToken);
            var relationships = await ReadRelationshipsAsync(connection, schema, cancellationToken);
            (tables, views, standardTables) = GroupByTable(tables, views, standardFields, standardIndexes, links, relationships);
            Report("Lendo scripts do CBDS");
            scripts = await ReadScriptsAsync(connection, schema, cancellationToken);
            warnings.AddRange(await FindUnreadCbdsTablesAsync(connection, owner, cancellationToken));
        }

        if (options.IncludeRuleLinks)
        {
            Report("Lendo vínculos de regras");

            // A E098REG é do Gestão Empresarial: schemas de outros produtos (ex.: VETORH, do HCM) não a têm.
            if (await TableExistsAsync(connection, owner, "E098REG", cancellationToken))
            {
                // O histórico (E098LOG) só é lido na exportação, se marcado: a lista da tela não o usa.
                ILookup<string, SeniorChange> history = Array.Empty<SeniorChange>().ToLookup(_ => "");
                if (!listing && options.IncludeHistory)
                {
                    if (await TableExistsAsync(connection, owner, "E098LOG", cancellationToken))
                    {
                        var withUserNames = await TableExistsAsync(connection, owner, "R999USU", cancellationToken);
                        history = await ReadRuleHistoryAsync(connection, schema, withUserNames, cancellationToken);
                    }
                    else
                    {
                        warnings.Add($"O schema {owner} não tem a tabela E098LOG: o histórico das regras não foi lido.");
                    }
                }

                ruleLinks = await ReadRuleLinksAsync(connection, schema, history, cancellationToken);
            }
            else
            {
                warnings.Add($"O schema {owner} não tem a tabela E098REG: os vínculos de regras não foram lidos.");
            }
        }

        if (options.IncludeSchedules)
        {
            Report("Lendo agendamentos");

            // A E000AGE é do Gestão Empresarial: o VETORH só tem a R999AGE.
            if (await TableExistsAsync(connection, owner, "E000AGE", cancellationToken)
                && await TableExistsAsync(connection, owner, "R999AGE", cancellationToken))
            {
                schedules = await ReadSchedulesAsync(connection, owner, schema, cancellationToken);
            }
            else
            {
                warnings.Add($"O schema {owner} não tem as tabelas E000AGE e R999AGE: os agendamentos não foram lidos.");
            }
        }

        if (options.IncludeMenu)
        {
            Report("Lendo menu");
            if (await TableExistsAsync(connection, owner, "R999MEN", cancellationToken))
            {
                menus = await ReadMenuAsync(connection, schema, cancellationToken);
            }
            else
            {
                warnings.Add($"O schema {owner} não tem a tabela R999MEN: o menu não foi lido.");
            }
        }

        if (extractDdl)
        {
            IReadOnlyList<string> tableNames;
            if (readTables)
            {
                tableNames = tables.Select(t => t.Name).ToList();
            }
            else
            {
                Report("Lendo nomes das tabelas do CBDS");
                tableNames = await ReadTableNamesAsync(connection, schema, cancellationToken);
            }

            tableNames = tableNames.Where(t => options.IsSelected(new SeniorItemKey(SeniorItemKind.Table, t))).ToList();
            totalSteps += tableNames.Count;
            ddls = await ReadTableDdlsAsync(connection, owner, tableNames, t => Report($"Extraindo DDL: {t}"), cancellationToken);
        }

        return new SeniorExportData(owner, services, tables, standardTables, lists, views, scripts, ruleLinks, schedules, menus, ddls, warnings);
    }

    private static async Task<bool> TableExistsAsync(
        OracleConnection connection, string owner, string tableName, CancellationToken cancellationToken)
    {
        const string sql = "SELECT COUNT(*) FROM ALL_TABLES WHERE OWNER = :owner AND TABLE_NAME = :tableName";
        await using var command = connection.CreateTextCommand(sql, ("owner", owner), ("tableName", tableName));
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken)) > 0;
    }

    private static async Task<IReadOnlyList<string>> GetOwnersAsync(OracleConnection connection, CancellationToken cancellationToken)
    {
        const string sql = "SELECT OWNER FROM ALL_TABLES WHERE TABLE_NAME = 'R960SRV' ORDER BY OWNER";
        await using var command = connection.CreateTextCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var owners = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            owners.Add(reader.GetString(0));
        }

        return owners;
    }

    // Webservices -------------------------------------------------------------------------------------

    private async Task<IReadOnlyList<SeniorService>> ReadServicesAsync(
        OracleConnection connection, string schema, bool readRules, bool readHistory, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var serviceRows = await ReadRowsAsync(connection,
            $"""
            SELECT s.*
            FROM {schema}.R960SRV s
            WHERE s.SRVNAM NOT LIKE '{StandardServicePrefix}%'
            """, cancellationToken);

        var customServiceFilter =
            $"""
            EXISTS (SELECT 1
                    FROM {schema}.R960SRV s
                    WHERE s.PRVID = x.PRVID
                      AND s.SRVID = x.SRVID
                      AND s.SRVNAM NOT LIKE '{StandardServicePrefix}%')
            """;

        var portRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R960PRT x WHERE {customServiceFilter}", cancellationToken);

        // Sem decodificar (lista da tela), só as chaves: a existência da regra decide se o serviço é publicado.
        var ruleColumns = readRules ? "x.PRVID, x.SRVID, x.PRTID, x.RULDAT" : "x.PRVID, x.SRVID, x.PRTID";
        var ruleRows = await ReadRowsAsync(connection,
            $"SELECT {ruleColumns} FROM {schema}.R960RUL x WHERE {customServiceFilter}", cancellationToken);

        var portsByService = portRows.ToLookup(p => p.Key("PRVID", "SRVID"));
        var rulesByService = ruleRows.ToLookup(r => r.Key("PRVID", "SRVID"));
        var rulesByPort = ruleRows.ToLookup(r => r.Key("PRVID", "SRVID", "PRTID"));

        var records = new List<SeniorServiceRecord>();
        foreach (var serviceRow in serviceRows)
        {
            var serviceName = serviceRow.Text("SRVNAM").Trim();
            var ports = new List<SeniorPort>();
            var servicePortRows = portsByService[serviceRow.Key("PRVID", "SRVID")].ToList();
            var publishedPorts = 0;

            // O Senior grava o PRMDEF em partes de até 8000 caracteres, uma linha do R960PRT por parte (PRMSEQ 0, 1, 2...):
            // o XML é a junção das partes em ordem. Os demais campos vêm da primeira parte.
            var portParts = servicePortRows
                .GroupBy(p => p.Key("PRVID", "SRVID", "PRTID"))
                .Select(g => g.OrderBy(p => p["PRMSEQ"] is decimal sequence ? sequence : 0).ToList());
            foreach (var parts in portParts
                         .OrderBy(g => g[0].Text("PRTNAM"), StringComparer.Ordinal)
                         .ThenBy(g => g[0]["PRTID"] is decimal id ? id : 0))
            {
                var portRow = parts[0];
                var portName = portRow.Text("PRTNAM").Trim();
                var parameters = string.Concat(parts.Select(p => p.Text("PRMDEF"))).Trim();
                var (ruleSource, ruleError) = readRules
                    ? DecodeRule(rulesByPort[portRow.Key("PRVID", "SRVID", "PRTID")].ToList())
                    : (null, null);
                if (portRow.Text("TIPSER").Trim().Length > 0)
                {
                    publishedPorts++;
                }

                // A pasta definitiva só é conhecida depois de juntar os registros de mesmo nome.
                ports.Add(new SeniorPort(
                    serviceName,
                    serviceName,
                    portName,
                    SeniorColumns.ToAttributes(portRow, SeniorColumns.Port, "PRVID", "SRVID", "PRTID", "PRTNAM", "PRMDEF", "PRMSEQ"),
                    parameters.Length == 0 ? null : RemoveChangeHistory(parameters),
                    ruleSource,
                    ruleError,
                    readHistory ? ReadChangeHistory(serviceName, portName, parameters, warnings) : []));
            }

            records.Add(new SeniorServiceRecord(
                Convert.ToInt32(serviceRow["PRVID"], CultureInfo.InvariantCulture),
                Convert.ToInt32(serviceRow["SRVID"], CultureInfo.InvariantCulture),
                serviceName,
                rulesByService[serviceRow.Key("PRVID", "SRVID")].Any(),
                publishedPorts,
                SeniorColumns.ToAttributes(serviceRow, SeniorColumns.Service, "PRVID", "SRVID", "SRVNAM"),
                ports,
                SeniorColumns.LastChange([serviceRow, .. servicePortRows])));
        }

        return SeniorServiceGrouper.Group(records);
    }

    private (string? Source, string? Error) DecodeRule(IReadOnlyList<SeniorRow> rules)
    {
        if (rules.Count == 0)
        {
            return (null, null);
        }

        if (rules.Count > 1)
        {
            return (null, $"{rules.Count} linhas em R960RUL para a mesma porta");
        }

        var result = decoder.Decode(rules[0].Bytes("RULDAT"));
        return (result.Source, result.Error);
    }

    // O histórico de alterações do PRMDEF muda a cada gravação: sai do parametros.xml e vai para o historico.yaml.
    private static string RemoveChangeHistory(string parameters) =>
        ChangeHistoryRegex().Replace(parameters.ReplaceLineEndings("\n"), "");

    private static IReadOnlyList<SeniorChange> ReadChangeHistory(
        string serviceName, string portName, string parameters, List<string> warnings)
    {
        try
        {
            return SeniorChangeHistory.Parse(parameters);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            warnings.Add($"Histórico de alterações da porta {serviceName}/{portName} não foi lido: {ex.Message}");
            return [];
        }
    }

    // CBDS ---------------------------------------------------------------------------------------------

    private static async Task<IReadOnlyList<string>> ReadTableNamesAsync(OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection,
            $"""SELECT t.TBLNAM FROM {schema}.R998TBL t WHERE UPPER(t.TBLNAM) LIKE 'USU\_T%' ESCAPE '\'""", cancellationToken);
        return rows.Select(r => r.Text("TBLNAM").Trim()).Order(StringComparer.Ordinal).ToList();
    }

    private static async Task<IReadOnlyList<SeniorTable>> ReadTablesAsync(OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        const string customTable = """UPPER(x.TBLNAM) LIKE 'USU\_T%' ESCAPE '\'""";
        var tableRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998TBL x WHERE {customTable}", cancellationToken);
        var fieldRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998FLD x WHERE {customTable}", cancellationToken);
        var indexRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998IND x WHERE {customTable}", cancellationToken);
        var indexFieldRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998FND x WHERE {customTable}", cancellationToken);

        var fieldsByTable = fieldRows.ToLookup(f => NameKey(f.Text("TBLNAM")));
        var indexesByTable = BuildIndexes(indexRows, indexFieldRows).ToLookup(i => NameKey(i.TableName));

        var tables = new List<SeniorTable>();
        foreach (var tableRow in tableRows.OrderBy(t => t.Text("TBLNAM"), StringComparer.Ordinal))
        {
            var tableName = tableRow.Text("TBLNAM").Trim();
            var tableKey = NameKey(tableName);

            var tableFieldRows = fieldsByTable[tableKey].ToList();
            var indexes = indexesByTable[tableKey].ToList();
            var fields = tableFieldRows
                .Select(f => ToField(tableName, f))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Name, StringComparer.Ordinal)
                .ToList();

            // As ligações e os relacionamentos são lidos depois, para todas as tabelas de uma vez (GroupByTable).
            tables.Add(new SeniorTable(tableName, SeniorColumns.ToAttributes(tableRow, SeniorColumns.Table, "TBLNAM"), fields, indexes,
                [], [], indexes.Select(i => i.LastChange).Append(SeniorColumns.LastChange([tableRow, .. tableFieldRows])).Max()));
        }

        return tables;
    }

    // Índices (R998IND) com os campos (R998FND) na ordem do índice, ordenados por tabela e nome.
    private static List<SeniorIndex> BuildIndexes(IReadOnlyList<SeniorRow> indexRows, IReadOnlyList<SeniorRow> indexFieldRows)
    {
        var fieldsByIndex = indexFieldRows.ToLookup(f => NameKey(f.Text("TBLNAM")) + "|" + NameKey(f.Text("INDNAM")));
        var fieldOrder = new SeniorRowComparer(FirstSequenceColumn(indexFieldRows, "TBLNAM", "INDNAM", "FLDNAM"));

        return indexRows
            .OrderBy(i => i.Text("TBLNAM"), StringComparer.Ordinal)
            .ThenBy(i => i.Text("INDNAM"), StringComparer.Ordinal)
            .Select(i => new SeniorIndex(
                i.Text("TBLNAM").Trim(),
                i.Text("INDNAM").Trim(),
                SeniorColumns.ToAttributes(i, SeniorColumns.Index, "TBLNAM", "INDNAM"),
                fieldsByIndex[NameKey(i.Text("TBLNAM")) + "|" + NameKey(i.Text("INDNAM"))]
                    .Order(fieldOrder)
                    .Select(f => f.Text("FLDNAM").Trim())
                    .ToList(),
                SeniorColumns.LastChange([i])))
            .ToList();
    }

    private static async Task<IReadOnlyList<SeniorIndex>> ReadStandardTableIndexesAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        const string customIndex = """UPPER(x.TBLNAM) NOT LIKE 'USU\_%' ESCAPE '\' AND UPPER(x.INDNAM) LIKE 'USU\_%' ESCAPE '\'""";
        var indexRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998IND x WHERE {customIndex}", cancellationToken);
        var indexFieldRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998FND x WHERE {customIndex}", cancellationToken);
        return BuildIndexes(indexRows, indexFieldRows);
    }

    private static async Task<IReadOnlyList<SeniorField>> ReadStandardTableFieldsAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection,
            $"""
            SELECT x.*
            FROM {schema}.R998FLD x
            WHERE UPPER(x.TBLNAM) NOT LIKE 'USU\_%' ESCAPE '\'
              AND UPPER(x.FLDNAM) LIKE 'USU\_%' ESCAPE '\'
            """, cancellationToken);

        return rows
            .Select(r => ToField(r.Text("TBLNAM").Trim(), r))
            .OrderBy(f => f.TableName, StringComparer.Ordinal)
            .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static SeniorField ToField(string tableName, SeniorRow row) =>
        new(tableName, row.Text("FLDNAM").Trim(), SeniorColumns.ToAttributes(row, SeniorColumns.Field, "TBLNAM", "FLDNAM"),
            SeniorColumns.LastChange([row]));

    private static async Task<IReadOnlyList<SeniorLink>> ReadLinksAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var linkRows = await ReadRowsAsync(connection,
            $"""
            SELECT x.*
            FROM {schema}.R998LNK x
            WHERE UPPER(x.TBLSRC) LIKE 'USU\_%' ESCAPE '\'
               OR UPPER(x.FLDNAM) LIKE 'USU\_%' ESCAPE '\'
            """, cancellationToken);
        var fieldRows = await ReadRowsAsync(connection,
            $"""
            SELECT x.*
            FROM {schema}.R998LNF x
            WHERE UPPER(x.TBLLNK) LIKE 'USU\_%' ESCAPE '\'
               OR UPPER(x.FLDLNK) LIKE 'USU\_%' ESCAPE '\'
            """, cancellationToken);

        var fieldsByLink = fieldRows.ToLookup(f => NameKey(f.Text("TBLLNK")) + "|" + NameKey(f.Text("FLDLNK")));
        var fieldOrder = new SeniorRowComparer("FLDORD", "FLDSRC", "FLDTRG");

        // A ordem dos pares já está na posição na lista, e o OBJSIS é o mesmo da ligação.
        return linkRows
            .OrderBy(l => l.Text("TBLSRC"), StringComparer.Ordinal)
            .ThenBy(l => l.Text("FLDNAM"), StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Text("FLDNAM"), StringComparer.Ordinal)
            .Select(l => new SeniorLink(
                l.Text("TBLSRC").Trim(),
                l.Text("FLDNAM").Trim(),
                SeniorColumns.ToAttributes(l, SeniorColumns.Link, "TBLSRC", "FLDNAM"),
                fieldsByLink[NameKey(l.Text("TBLSRC")) + "|" + NameKey(l.Text("FLDNAM"))]
                    .Order(fieldOrder)
                    .Select(f => new SeniorRecord(
                        SeniorColumns.ToAttributes(f, SeniorColumns.LinkField, "TBLLNK", "FLDLNK", "FLDORD", "OBJSIS")))
                    .ToList()))
            .ToList();
    }

    private static async Task<IReadOnlyList<SeniorRelationship>> ReadRelationshipsAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        const string customRelationship = """(UPPER(r.FORTBL) LIKE 'USU\_%' ESCAPE '\' OR UPPER(r.RELNAM) LIKE 'USU\_%' ESCAPE '\')""";
        var relationshipRows = await ReadRowsAsync(connection,
            $"SELECT r.* FROM {schema}.R998REL r WHERE {customRelationship}", cancellationToken);
        var fieldRows = await ReadRowsAsync(connection,
            $"""
            SELECT x.*
            FROM {schema}.R998RFL x
            WHERE EXISTS (SELECT 1 FROM {schema}.R998REL r WHERE r.RELNAM = x.RELNAM AND {customRelationship})
            """, cancellationToken);

        var fieldsByRelationship = fieldRows.ToLookup(f => NameKey(f.Text("RELNAM")));
        var fieldOrder = new SeniorRowComparer("RELORD", "FORFLD", "REFFLD");

        return relationshipRows
            .OrderBy(r => r.Text("FORTBL"), StringComparer.Ordinal)
            .ThenBy(r => r.Text("RELNAM"), StringComparer.Ordinal)
            .Select(r => new SeniorRelationship(
                r.Text("FORTBL").Trim(),
                r.Text("RELNAM").Trim(),
                SeniorColumns.ToAttributes(r, SeniorColumns.Relationship, "FORTBL", "RELNAM"),
                fieldsByRelationship[NameKey(r.Text("RELNAM"))]
                    .Order(fieldOrder)
                    .Select(f => new SeniorRecord(
                        SeniorColumns.ToAttributes(f, SeniorColumns.RelationshipField, "RELNAM", "RELORD", "OBJSIS")))
                    .ToList(),
                SeniorColumns.LastChange([r])))
            .ToList();
    }

    // Leva cada ligação e relacionamento para a tabela USU_T* ou visão de origem. O resto vai para as tabelas
    // padrão, inclusive o que é de uma tabela USU_* que não existe mais na R998TBL, para nada ficar de fora.
    private static (IReadOnlyList<SeniorTable> Tables, IReadOnlyList<SeniorView> Views, IReadOnlyList<SeniorStandardTable> StandardTables) GroupByTable(
        IReadOnlyList<SeniorTable> tables, IReadOnlyList<SeniorView> views, IReadOnlyList<SeniorField> standardFields,
        IReadOnlyList<SeniorIndex> standardIndexes, IReadOnlyList<SeniorLink> links, IReadOnlyList<SeniorRelationship> relationships)
    {
        var linksByTable = links.ToLookup(l => NameKey(l.TableName));
        var relationshipsByTable = relationships.ToLookup(r => NameKey(r.TableName));
        var tableKeys = tables.Select(t => NameKey(t.Name)).ToHashSet();
        var viewKeys = views.Select(v => NameKey(v.Name)).Where(v => !tableKeys.Contains(v)).ToHashSet();

        var linkedTables = tables
            .Select(t =>
            {
                var tableRelationships = relationshipsByTable[NameKey(t.Name)].ToList();
                return t with
                {
                    Links = linksByTable[NameKey(t.Name)].ToList(),
                    Relationships = tableRelationships,
                    LastChange = tableRelationships.Select(r => r.LastChange).Append(t.LastChange).Max()
                };
            })
            .ToList();
        var linkedViews = views
            .Select(v => viewKeys.Contains(NameKey(v.Name)) ? v with { Links = linksByTable[NameKey(v.Name)].ToList() } : v)
            .ToList();

        var fieldsByTable = standardFields.ToLookup(f => NameKey(f.TableName));
        var indexesByTable = standardIndexes.ToLookup(i => NameKey(i.TableName));
        var standardTables = standardFields.Select(f => f.TableName)
            .Concat(standardIndexes.Select(i => i.TableName))
            .Concat(links.Select(l => l.TableName).Where(t => !tableKeys.Contains(NameKey(t)) && !viewKeys.Contains(NameKey(t))))
            .Concat(relationships.Select(r => r.TableName).Where(t => !tableKeys.Contains(NameKey(t))))
            .GroupBy(NameKey)
            .Select(g =>
            {
                var fields = fieldsByTable[g.Key].ToList();
                var indexes = indexesByTable[g.Key].ToList();
                var tableRelationships = relationshipsByTable[g.Key].ToList();
                return new SeniorStandardTable(
                    g.First(),
                    fields,
                    indexes,
                    viewKeys.Contains(g.Key) ? [] : linksByTable[g.Key].ToList(),
                    tableRelationships,
                    fields.Select(f => f.LastChange)
                        .Concat(indexes.Select(i => i.LastChange))
                        .Concat(tableRelationships.Select(r => r.LastChange))
                        .Max());
            })
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToList();

        return (linkedTables, linkedViews, standardTables);
    }

    private static async Task<IReadOnlyList<SeniorList>> ReadListsAsync(OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        const string customList = """UPPER(x.LSTNAM) LIKE 'USU\_%' ESCAPE '\'""";
        var listRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998LST x WHERE {customList}", cancellationToken);
        var itemRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998LSF x WHERE {customList}", cancellationToken);
        var itemsByList = itemRows.ToLookup(i => NameKey(i.Text("LSTNAM")));
        var itemOrder = new SeniorRowComparer(FirstSequenceColumn(itemRows, "LSTNAM"));

        return listRows
            .OrderBy(l => l.Text("LSTNAM"), StringComparer.Ordinal)
            .Select(l =>
            {
                var items = itemsByList[NameKey(l.Text("LSTNAM"))].Order(itemOrder).ToList();
                return new SeniorList(
                    l.Text("LSTNAM").Trim(),
                    SeniorColumns.ToAttributes(l, SeniorColumns.List, "LSTNAM"),
                    items.Select(i => new SeniorRecord(SeniorColumns.ToAttributes(i, [], "LSTNAM"))).ToList(),
                    SeniorColumns.LastChange([l, .. items]));
            })
            .ToList();
    }

    private static async Task<IReadOnlyList<SeniorView>> ReadViewsAsync(OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection,
            $"""SELECT x.* FROM {schema}.R998VIW x WHERE UPPER(x.VIWNAM) LIKE 'USU\_%' ESCAPE '\'""", cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var textColumn = FindViewTextColumn(rows);
        var views = new List<SeniorView>();
        foreach (var group in rows.GroupBy(r => r.Text("VIWNAM").Trim()).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var parts = group.Order(new SeniorRowComparer("VIWSEQ")).ToList();
            var sql = textColumn is null ? "" : JoinViewText(parts.Select(p => p.Text(textColumn)).ToList());
            string[] excluded = textColumn is null ? ["VIWNAM", "VIWSEQ"] : ["VIWNAM", "VIWSEQ", textColumn];
            views.Add(new SeniorView(group.Key, SeniorColumns.ToAttributes(parts[0], [], excluded), sql, [], SeniorColumns.LastChange(parts)));
        }

        return views;
    }

    // O nome da coluna com o SQL da visão não é fixo entre versões: procura um nome conhecido e, se não
    // achar, usa a coluna de texto mais longa.
    private static string? FindViewTextColumn(IReadOnlyList<SeniorRow> rows)
    {
        var candidates = rows[0].Columns
            .Where(c => c is not ("VIWNAM" or "VIWSEQ") && !SeniorColumns.Volatile.Contains(c))
            .ToList();

        return candidates.FirstOrDefault(c => ViewTextColumns.Contains(c, StringComparer.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(c => c.Contains("SQL", StringComparison.OrdinalIgnoreCase))
            ?? candidates
                .Where(c => rows.Any(r => r[c] is string))
                .OrderByDescending(c => rows.Sum(r => r[c] is string text ? text.Length : 0))
                .FirstOrDefault();
    }

    // Os scripts longos são partidos em várias linhas (SCPSEQ), como o SQL das visões.
    private static async Task<IReadOnlyList<SeniorScript>> ReadScriptsAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R998SCP x", cancellationToken);
        var partOrder = new SeniorRowComparer("SCPSEQ");

        return rows
            .GroupBy(r => (Start: r.Text("EXEINI").Trim(), Order: r.Text("EXEORD").Trim()))
            .Select(g => (g.Key.Start, g.Key.Order, Parts: g.Order(partOrder).ToList()))
            .OrderByDescending(s => s.Start, StringComparer.Ordinal)
            .ThenBy(s => s.Parts[0]["EXEORD"] is decimal order ? order : 0)
            .Select(s => new SeniorScript(
                $"{ScriptMoment(s.Start)}-{s.Order}",
                SeniorColumns.ToAttributes(s.Parts[0], SeniorColumns.Script, "SCPSEQ", "EXESCP"),
                JoinViewText(s.Parts.Select(p => p.Text("EXESCP")).ToList())))
            .ToList();
    }

    // EXEINI: T roda no início da personalização da base; F, no fim.
    private static string ScriptMoment(string start) => start switch
    {
        "T" => "inicio",
        "F" => "fim",
        _ => start.ToLowerInvariant()
    };

    // Tabelas do CBDS que não são lidas nem foram excluídas de propósito, mas têm dados: só verifica se existe
    // alguma linha (ROWNUM = 1), sem ler o conteúdo nem contar.
    private static async Task<IReadOnlyList<string>> FindUnreadCbdsTablesAsync(
        OracleConnection connection, string owner, CancellationToken cancellationToken)
    {
        var tableRows = await ReadRowsAsync(connection,
            "SELECT t.TABLE_NAME FROM ALL_TABLES t WHERE t.OWNER = :owner AND t.TABLE_NAME LIKE 'R998%'",
            cancellationToken, ("owner", owner));
        var candidates = tableRows
            .Select(t => t.Text("TABLE_NAME"))
            .Except(ReadCbdsTables)
            .Except(ExcludedCbdsTables)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        var sql = string.Join("\nUNION ALL\n", candidates.Select((table, i) =>
            $"SELECT CAST(:t{i} AS VARCHAR2(128)) AS TABLE_NAME FROM {OracleExtensions.Quote(owner, table)} WHERE ROWNUM = 1"));
        try
        {
            var withData = await ReadRowsAsync(connection, sql, cancellationToken,
                [.. candidates.Select((table, i) => ($"t{i}", (object?)table))]);
            return withData
                .Select(t => t.Text("TABLE_NAME"))
                .Order(StringComparer.Ordinal)
                .Select(t => $"A tabela {t} do schema {owner} tem dados, mas não é extraída: avalie incluí-la na extração ou na lista de exclusões.")
                .ToList();
        }
        catch (OracleException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // É só uma verificação: não pode derrubar a extração (ex.: tabela sem privilégio de SELECT).
            return [$"Não foi possível verificar se há tabelas do CBDS não extraídas no schema {owner} ({string.Join(", ", candidates)}): {ex.Message}"];
        }
    }

    // No banco, cada pedaço do SQL vem entre aspas. Se todos vierem assim, tira as aspas de cada pedaço;
    // senão, só as que envolvem o texto inteiro.
    private static string JoinViewText(IReadOnlyList<string> parts)
    {
        static bool IsQuoted(string text) => text.Length >= 2 && text[0] == '"' && text[^1] == '"';

        string text;
        if (parts.All(IsQuoted))
        {
            text = string.Concat(parts.Select(p => p[1..^1]));
        }
        else
        {
            text = string.Concat(parts);
            if (IsQuoted(text))
            {
                text = text[1..^1];
            }
        }

        return text.ReplaceLineEndings("\n").TrimEnd();
    }

    // Regras -------------------------------------------------------------------------------------------

    private static async Task<IReadOnlyList<SeniorRuleLink>> ReadRuleLinksAsync(
        OracleConnection connection, string schema, ILookup<string, SeniorChange> history, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.E098REG x", cancellationToken);
        var linkOrder = new SeniorRowComparer("CODEMP", "CODTNS");

        var links = new List<SeniorRuleLink>();
        foreach (var group in rows
                     .GroupBy(r => (Module: r.Text("MODSIS").Trim(), Identifier: r.Text("IDEREG").Trim()))
                     .OrderBy(g => g.Key.Module, StringComparer.Ordinal)
                     .ThenBy(g => g.Key.Identifier, StringComparer.Ordinal))
        {
            var groupRows = group.Order(linkOrder).ToList();

            // O código da regra é o mesmo em todos os vínculos do identificador; fica no topo do arquivo.
            var header = new List<SeniorAttribute>();
            var excluded = new List<string> { "MODSIS", "IDEREG" };
            if (groupRows[0].Has("CODREG") && groupRows.Select(r => r.Text("CODREG")).Distinct().Count() == 1)
            {
                header.Add(new SeniorAttribute("codigo_regra", "CODREG", groupRows[0]["CODREG"]));
                excluded.Add("CODREG");
            }

            links.Add(new SeniorRuleLink(
                group.Key.Module,
                group.Key.Identifier,
                header,
                groupRows.Select(r => new SeniorRecord(SeniorColumns.ToAttributes(r, SeniorColumns.RuleLink, [.. excluded]))).ToList(),
                SeniorColumns.LastChange(groupRows),
                history[RuleKey(group.Key.Module, group.Key.Identifier)].ToList()));
        }

        return links;
    }

    // Alterações dos vínculos (E098LOG), por módulo e identificador, da mais antiga para a mais nova. O nome
    // do usuário vem da R999USU; sem ela, fica o código.
    private static async Task<ILookup<string, SeniorChange>> ReadRuleHistoryAsync(
        OracleConnection connection, string schema, bool withUserNames, CancellationToken cancellationToken)
    {
        var sql = withUserNames
            ? $"SELECT x.*, u.NOMUSU FROM {schema}.E098LOG x LEFT JOIN {schema}.R999USU u ON u.CODUSU = x.USUGER"
            : $"SELECT x.* FROM {schema}.E098LOG x";
        var rows = await ReadRowsAsync(connection, sql, cancellationToken);
        var order = new SeniorRowComparer("CODEMP", "CODTNS", "SEQREG");

        return rows
            .Select(r => (Row: r, Date: SeniorColumns.LastChange([r])))
            .OrderBy(r => r.Date)
            .ThenBy(r => r.Row, order)
            .ToLookup(
                r => RuleKey(r.Row.Text("MODSIS"), r.Row.Text("IDEREG")),
                r =>
                {
                    var userName = r.Row.Text("NOMUSU").Trim();
                    var attributes = SeniorColumns.ToAttributes(r.Row, SeniorColumns.RuleHistory, "MODSIS", "IDEREG", "NOMUSU").ToList();
                    if (r.Row.Has("USUGER"))
                    {
                        attributes.Add(new SeniorAttribute("codigo_usuario", "USUGER", r.Row["USUGER"]));
                    }

                    return new SeniorChange(r.Date, userName.Length > 0 ? userName : r.Row.Text("USUGER"), attributes);
                });
    }

    private static string RuleKey(string module, string identifier) => module.Trim() + "|" + identifier.Trim();

    // Agendamentos e menu ------------------------------------------------------------------------------

    // Exceção ao SELECT *: a E000AGE.SENUSU guarda a senha do usuário de execução e não pode nem ser lida. As colunas
    // vêm do dicionário, sem ela.
    private static async Task<IReadOnlyList<SeniorSchedule>> ReadSchedulesAsync(
        OracleConnection connection, string owner, string schema, CancellationToken cancellationToken)
    {
        var columnRows = await ReadRowsAsync(connection,
            """
            SELECT c.COLUMN_NAME
            FROM ALL_TAB_COLUMNS c
            WHERE c.OWNER = :owner
              AND c.TABLE_NAME = :tableName
              AND UPPER(c.COLUMN_NAME) <> 'SENUSU'
            ORDER BY c.COLUMN_ID
            """, cancellationToken, ("owner", owner), ("tableName", "E000AGE"));
        var columns = string.Join(", ", columnRows.Select(c => "x." + OracleExtensions.Quote(c.Text("COLUMN_NAME"))));

        var rows = await ReadRowsAsync(connection, $"SELECT {columns} FROM {schema}.E000AGE x", cancellationToken);
        var periodicityRows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R999AGE x", cancellationToken);
        var periodicityByCode = periodicityRows.ToLookup(p => p.Text("CODPRO"));

        return rows
            .OrderBy(r => r["CODPRA"] is decimal code ? code : 0)
            .Select(r => new SeniorSchedule(
                r.Text("CODPRA").Trim(),
                r.Text("DESPRA").Trim(),
                SeniorColumns.ToAttributes(r, SeniorColumns.Schedule, ["CMDSQL", "TXTMS1", .. SeniorColumns.ScheduleVolatile]),
                periodicityByCode[r.Text("CODPRA")].FirstOrDefault() is { } periodicity
                    ? SeniorColumns.ToAttributes(periodicity, SeniorColumns.Periodicity, ["CODPRO", .. SeniorColumns.ScheduleVolatile])
                    : [],
                r.Text("CMDSQL").ReplaceLineEndings("\n").TrimEnd(),
                r.Text("TXTMS1").ReplaceLineEndings("\n").TrimEnd(),
                SeniorColumns.LastChange([r])))
            .ToList();
    }

    // Só o menu geral: os de CODUSU diferente de zero são preferência do usuário.
    private static async Task<IReadOnlyList<SeniorMenu>> ReadMenuAsync(
        OracleConnection connection, string schema, CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(connection, $"SELECT x.* FROM {schema}.R999MEN x WHERE x.CODUSU = 0", cancellationToken);
        var itemOrder = new SeniorRowComparer("NAMPAR", "SEQMEN", "NAMMEN");

        return rows
            .GroupBy(r => r.Text("MODID").Trim())
            .OrderBy(g => g.First()["MODID"] is decimal module ? module : 0)
            .Select(g => new SeniorMenu(
                $"modulo-{g.Key}",
                [new SeniorAttribute("modulo", "MODID", g.First()["MODID"])],
                g.Order(itemOrder)
                    .Select(r => new SeniorRecord(SeniorColumns.ToAttributes(r, SeniorColumns.MenuItem, "MODID")))
                    .ToList()))
            .ToList();
    }

    // DDL ----------------------------------------------------------------------------------------------

    private static async Task<IReadOnlyList<SeniorTableDdl>> ReadTableDdlsAsync(
        OracleConnection connection, string owner, IReadOnlyList<string> tableNames, Action<string> reportTable,
        CancellationToken cancellationToken)
    {
        if (tableNames.Count == 0)
        {
            return [];
        }

        // Sem os parâmetros de armazenamento (tablespace, storage), que variam entre ambientes. A
        // conexão volta ao pool, então os parâmetros da sessão são restaurados no final.
        const string setTransforms = """
            BEGIN
              DBMS_METADATA.SET_TRANSFORM_PARAM(DBMS_METADATA.SESSION_TRANSFORM, 'SEGMENT_ATTRIBUTES', FALSE);
              DBMS_METADATA.SET_TRANSFORM_PARAM(DBMS_METADATA.SESSION_TRANSFORM, 'SQLTERMINATOR', TRUE);
            END;
            """;
        const string resetTransforms = "BEGIN DBMS_METADATA.SET_TRANSFORM_PARAM(DBMS_METADATA.SESSION_TRANSFORM, 'DEFAULT'); END;";
        const string sql = "SELECT DBMS_METADATA.GET_DDL('TABLE', :tableName, :owner) FROM DUAL";

        await using (var command = connection.CreateTextCommand(setTransforms))
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var ddls = new List<SeniorTableDdl>();
        try
        {
            foreach (var tableName in tableNames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                reportTable(tableName);
                try
                {
                    await using var command = connection.CreateTextCommand(sql, ("tableName", tableName.ToUpperInvariant()), ("owner", owner));
                    command.InitialLOBFetchSize = -1;
                    var ddl = await command.ExecuteScalarAsync(cancellationToken) as string ?? "";
                    ddls.Add(new SeniorTableDdl(tableName, ddl.ReplaceLineEndings("\n").Trim('\n'), null));
                }
                catch (OracleException ex)
                {
                    ddls.Add(new SeniorTableDdl(tableName, null, ex.Message));
                }
            }
        }
        finally
        {
            await using var command = connection.CreateTextCommand(resetTransforms);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }

        return ddls;
    }

    // Leitura genérica ---------------------------------------------------------------------------------

    private static async Task<List<SeniorRow>> ReadRowsAsync(
        OracleConnection connection, string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateTextCommand(sql, parameters);
        command.InitialLOBFetchSize = -1;
        command.InitialLONGFetchSize = -1;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var columns = Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetName(i).ToUpperInvariant()).ToArray();
        var rows = new List<SeniorRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var values = new object?[columns.Length];
            for (var i = 0; i < columns.Length; i++)
            {
                values[i] = ReadValue(reader, i);
            }

            rows.Add(new SeniorRow(columns, values));
        }

        return rows;
    }

    // Textos chegam já convertidos do charset do banco (ISO-8859-1); BLOBs voltam como bytes.
    private static object? ReadValue(OracleDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        var type = reader.GetFieldType(ordinal);
        if (type == typeof(decimal))
        {
            var number = reader.GetOracleDecimal(ordinal);
            return decimal.TryParse(number.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
                ? value
                : number.ToString();
        }

        if (type == typeof(byte[]))
        {
            if (reader.GetDataTypeName(ordinal).Equals("Blob", StringComparison.OrdinalIgnoreCase))
            {
                using var blob = reader.GetOracleBlob(ordinal);
                return blob.Value;
            }

            return (byte[])reader.GetValue(ordinal);
        }

        if (type == typeof(string))
        {
            return reader.GetString(ordinal);
        }

        // O driver devolve NUMBER(p) como inteiro (Int16, Int32 ou Int64, conforme a precisão). Vira decimal, o tipo
        // que a ordenação das sequências e as horas em minutos esperam.
        var raw = reader.GetValue(ordinal);
        return raw is byte or short or int or long ? Convert.ToDecimal(raw, CultureInfo.InvariantCulture) : raw;
    }

    // Sequência dos itens (campos de índice, itens de lista): a primeira coluna numérica que não é chave.
    private static string[] FirstSequenceColumn(IReadOnlyList<SeniorRow> rows, params string[] keys)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var column = rows[0].Columns.FirstOrDefault(c =>
            !keys.Contains(c, StringComparer.OrdinalIgnoreCase) && !SeniorColumns.Volatile.Contains(c) && rows.Any(r => r[c] is decimal));
        return column is null ? [] : [column];
    }

    private static string NameKey(string name) => name.Trim().ToUpperInvariant();

    [GeneratedRegex(@"[ \t]*<changeHistory\b[^>]*/>\n?|[ \t]*<changeHistory\b.*?</changeHistory>\n?", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ChangeHistoryRegex();
}
