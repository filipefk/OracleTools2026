namespace OracleTools2026.Models.Senior;

// Os erros por item (regra que não decodificou, DDL não gerada) ficam nos próprios itens
// (SeniorPort.RuleError, SeniorTableDdl.Error) e não interrompem a exportação. Warnings traz o que não
// pôde ser lido no schema (ex.: tabela que não existe nele).
public sealed record SeniorExportData(
    string Owner,
    IReadOnlyList<SeniorService> Services,
    IReadOnlyList<SeniorTable> Tables,
    IReadOnlyList<SeniorStandardTable> StandardTables,
    IReadOnlyList<SeniorList> Lists,
    IReadOnlyList<SeniorView> Views,
    IReadOnlyList<SeniorScript> Scripts,
    IReadOnlyList<SeniorRuleLink> RuleLinks,
    IReadOnlyList<SeniorSchedule> Schedules,
    IReadOnlyList<SeniorMenu> Menus,
    IReadOnlyList<SeniorTableDdl> TableDdls,
    IReadOnlyList<string> Warnings)
{
    public int LinkCount => Tables.Sum(t => t.Links.Count) + StandardTables.Sum(t => t.Links.Count) + Views.Sum(v => v.Links.Count);

    public int RelationshipCount => Tables.Sum(t => t.Relationships.Count) + StandardTables.Sum(t => t.Relationships.Count);

    // Um item por arquivo principal da exportação, na ordem em que são gravados.
    public IReadOnlyList<SeniorItemSummary> Items(SeniorExportOptions options)
    {
        var items = new List<SeniorItemSummary>();
        if (options.IncludeWebServices)
        {
            items.AddRange(Services.Select(s => new SeniorItemSummary(s.Key, $"{s.Ports.Count} porta(s)", s.LastChange)));
        }

        if (options.IncludeCbds || options.IncludeTableDdl)
        {
            var detail = options.IncludeCbds ? null : "só DDL";
            items.AddRange(Tables.Select(t => new SeniorItemSummary(
                new SeniorItemKey(SeniorItemKind.Table, t.Name),
                detail ?? Details(t.Fields.Count, t.Indexes.Count, t.Links.Count, t.Relationships.Count),
                t.LastChange)));

            // Sem o CBDS, a exportação lê só os nomes das tabelas para gerar o DDL.
            var tableNames = Tables.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            items.AddRange(TableDdls
                .Where(d => !tableNames.Contains(d.TableName))
                .Select(d => new SeniorItemSummary(new SeniorItemKey(SeniorItemKind.Table, d.TableName), "só DDL", null)));
        }

        if (options.IncludeCbds)
        {
            items.AddRange(StandardTables.Select(t => new SeniorItemSummary(
                t.Key, Details(t.Fields.Count, t.Indexes.Count, t.Links.Count, t.Relationships.Count), t.LastChange)));
            items.AddRange(Lists.Select(l => new SeniorItemSummary(
                new SeniorItemKey(SeniorItemKind.List, l.Name), $"{l.Items.Count} item(ns)", l.LastChange)));
            items.AddRange(Views.Select(v => new SeniorItemSummary(
                new SeniorItemKey(SeniorItemKind.View, v.Name), v.Links.Count > 0 ? $"{v.Links.Count} ligação(ões)" : "", v.LastChange)));
            items.AddRange(Scripts.Select(s => new SeniorItemSummary(s.Key, s.FirstLine, null)));
        }

        if (options.IncludeRuleLinks)
        {
            items.AddRange(RuleLinks.Select(r => new SeniorItemSummary(r.Key, $"{r.Links.Count} vínculo(s)", r.LastChange)));
        }

        if (options.IncludeSchedules)
        {
            items.AddRange(Schedules.Select(s => new SeniorItemSummary(s.Key, s.Description, s.LastChange)));
        }

        if (options.IncludeMenu)
        {
            items.AddRange(Menus.Select(m => new SeniorItemSummary(m.Key, $"{m.Items.Count} item(ns)", null)));
        }

        return items;
    }

    private static string Details(int fields, int indexes, int links, int relationships) =>
        $"{fields} campo(s), {indexes} índice(s)" +
        (links > 0 ? $", {links} ligação(ões)" : "") +
        (relationships > 0 ? $", {relationships} relacionamento(s)" : "");

    public SeniorExportData Filter(IReadOnlySet<SeniorItemKey> selection) =>
        this with
        {
            Services = Services.Where(s => selection.Contains(s.Key)).ToList(),
            Tables = Tables.Where(t => selection.Contains(new SeniorItemKey(SeniorItemKind.Table, t.Name))).ToList(),
            StandardTables = StandardTables.Where(t => selection.Contains(t.Key)).ToList(),
            Lists = Lists.Where(l => selection.Contains(new SeniorItemKey(SeniorItemKind.List, l.Name))).ToList(),
            Views = Views.Where(v => selection.Contains(new SeniorItemKey(SeniorItemKind.View, v.Name))).ToList(),
            Scripts = Scripts.Where(s => selection.Contains(s.Key)).ToList(),
            RuleLinks = RuleLinks.Where(r => selection.Contains(r.Key)).ToList(),
            Schedules = Schedules.Where(s => selection.Contains(s.Key)).ToList(),
            Menus = Menus.Where(m => selection.Contains(m.Key)).ToList(),
            TableDdls = TableDdls.Where(d => selection.Contains(new SeniorItemKey(SeniorItemKind.Table, d.TableName))).ToList()
        };
}
