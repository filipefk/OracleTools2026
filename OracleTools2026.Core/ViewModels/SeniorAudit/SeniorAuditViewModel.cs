using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OracleTools2026.Formatting;
using OracleTools2026.Models;
using OracleTools2026.Models.Git;
using OracleTools2026.Models.Senior.Audit;
using OracleTools2026.Presentation;
using OracleTools2026.Services;
using OracleTools2026.Settings;
using System.Collections.ObjectModel;
using System.Globalization;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Auditoria do repositório gravado por "Exportar artefatos Senior": última extração, alterações recentes
// (Git + historico.yaml) e navegação pelos artefatos. Só lê a pasta e o Git; não usa o banco.
public sealed partial class SeniorAuditViewModel : ToolViewModelBase
{
    public const string AllSchemas = "Todos";

    private const int BulkCommitArtifacts = 200;
    private const int MaxContentMatches = 2000;
    private const int AutoExpandLimit = 150;
    private const int MaxListedErrors = 5;
    private const long MaxFileLength = 4 * 1024 * 1024;
    private const string NoChangeSelectedText = "Selecione uma alteração para ver o que mudou.";
    private const string SummaryStartFormat = "dd/MM/yyyy HH:mm:ss";
    private const string CutoffSettingFormat = "yyyy-MM-dd HH:mm";

    // A observação das regras repete a descrição em todas as linhas; aparece só no detalhe.
    private static readonly HashSet<string> ChangeDetailSkippedKeys =
        new(StringComparer.OrdinalIgnoreCase) { "data", "usuario", "codigo_usuario", "observacao" };

    private static readonly (string Prefix, SeniorArtifactKind Kind)[] ReportItemPrefixes =
    [
        // Antes de "Webservice ", que também é prefixo deste.
        ("Webservice consumido ", SeniorArtifactKind.ConsumedWebService),
        ("Webservice ", SeniorArtifactKind.WebService),
        ("Tabela ", SeniorArtifactKind.Table),
        ("Campos em tabela padrão ", SeniorArtifactKind.StandardTableFields),
        ("Lista ", SeniorArtifactKind.List),
        ("Visão ", SeniorArtifactKind.View),
        ("Regra ", SeniorArtifactKind.RuleLink)
    ];

    private readonly GitClient _git;
    private readonly SeniorArtifactCatalog _catalog;
    private readonly SeniorHistoryReader _historyReader;
    private readonly SeniorExportReportReader _reportReader;
    private readonly SeniorContentSearch _contentSearch;
    private readonly DdlOutputService _output;
    private readonly IAppSettings _settings;
    private readonly LatestOperation _artifactFile = new();
    private SeniorAuditData? _data;
    private (string FileName, int Line, string Highlight)? _artifactFileTarget;
    private string _contentSearchText = "";
    private Dictionary<string, ArtifactNode> _nodesById = new(StringComparer.OrdinalIgnoreCase);
    private bool _cutoffLoaded;

    public SeniorAuditViewModel(ToolServices services, GitClient git, SeniorArtifactCatalog catalog,
        SeniorHistoryReader historyReader, SeniorExportReportReader reportReader, SeniorContentSearch contentSearch,
        DdlOutputService output, IAppSettings settings)
        : base(services, "Auditar artefatos Senior")
    {
        _git = git;
        _catalog = catalog;
        _historyReader = historyReader;
        _reportReader = reportReader;
        _contentSearch = contentSearch;
        _output = output;
        _settings = settings;
        ExtractionDiff = new FileDiffViewModel(git, ShowError, MaxFileLength);
        ChangeDiff = new FileDiffViewModel(git, ShowError, MaxFileLength);
        ArtifactDiff = new FileDiffViewModel(git, ShowError, MaxFileLength);

        RepositoryFolder = InitialFolder(settings);
        RepositoryHeader = "Repositório não aberto";
        RepositoryText = "Escolha a pasta do repositório de artefatos (a pasta com o relatorio-extracao.txt).";
        RepositorySummary = "";
        PendingText = "";
        IsRepositoryExpanded = RepositoryFolder.Length == 0 || !Directory.Exists(RepositoryFolder);
        ExtractionCards = [];
        SelectedSchema = AllSchemas;
        SelectedPeriodIndex = 1;
        ChangeFilterText = "";
        ShowSavedWithoutChange = true;
        LoadCutoff(settings);
        IsChangeFilterExpanded = true;
        ChangeCountText = "";
        ChangeDetailTitle = NoChangeSelectedText;
        ArtifactNodes = [];
        SearchText = "";
        ArtifactCountText = "";
        ArtifactTitle = "Nenhum artefato selecionado";
        ArtifactSubtitle = "";

        Changes.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Changes.SelectedItem))
            {
                ShowChange(Changes.SelectedItem);
            }
        };
        ExtractionCommits.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExtractionCommits.SelectedItem))
            {
                ShowCommitDiff(ExtractionDiff, ExtractionCommits.SelectedItem);
            }
        };
        ArtifactCommits.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ArtifactCommits.SelectedItem))
            {
                ShowCommitDiff(ArtifactDiff, ArtifactCommits.SelectedItem);
            }
        };
        ContentMatches.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ContentMatches.SelectedItem) && ContentMatches.SelectedItem is { } match)
            {
                // Abre o arquivo na linha encontrada, com o texto procurado em destaque.
                ShowArtifact(match.Match.Artifact);
                _artifactFileTarget = (match.FileName, match.LineNumber, _contentSearchText);
                if (SelectedArtifactFile == match.FileName)
                {
                    _ = LoadArtifactFileAsync(match.FileName);
                }
                else
                {
                    SelectedArtifactFile = match.FileName;
                }
            }
        };
    }

    // A tela pede para mostrar a aba de artefatos e selecionar o nó (nulo se o artefato não está na árvore).
    public event EventHandler<ArtifactNode?>? ArtifactRequested;

    public static IReadOnlyList<string> PeriodOptions { get; } =
        ["Últimos 7 dias", "Últimos 30 dias", "Últimos 90 dias", "Último ano", "Tudo"];

    public static IReadOnlyList<string> OriginOptions { get; } =
        ["Git e Senior", "Git (commits e pendências)", "Senior (historico.yaml)"];

    [ObservableProperty]
    public partial string RepositoryFolder { get; set; }

    [ObservableProperty]
    public partial string RepositoryHeader { get; private set; }

    [ObservableProperty]
    public partial string RepositoryText { get; private set; }

    // Resumo do Git para o cabeçalho do bloco do repositório (recolhido): branch, commit e data.
    [ObservableProperty]
    public partial string RepositorySummary { get; private set; }

    // Bloco do repositório aberto: na primeira vez (sem pasta) e quando a leitura falha.
    [ObservableProperty]
    public partial bool IsRepositoryExpanded { get; set; }

    [ObservableProperty]
    public partial string PendingText { get; private set; }

    [ObservableProperty]
    public partial bool HasPending { get; private set; }

    // Última extração
    [ObservableProperty]
    public partial IReadOnlyList<ReportCardItem> ExtractionCards { get; private set; }

    public ItemList<CommitItem> ExtractionCommits { get; } = new();

    public FileDiffViewModel ExtractionDiff { get; }

    // Alterações recentes
    public ItemList<ChangeItem> Changes { get; } = new();

    public ObservableCollection<string> Schemas { get; } = [AllSchemas];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial string? SelectedSchema { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial int SelectedPeriodIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial int SelectedOriginIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial string ChangeFilterText { get; set; }

    // Commits/pendências em que só o historico.yaml mudou. Não é gravado no registro: abre sempre marcado.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial bool ShowSavedWithoutChange { get; set; }

    // Corte: as alterações recentes mostram só o que aconteceu depois desta data e hora (ex.: ignora
    // extrações e ajustes feitos antes). As outras abas não usam o corte.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial bool UseCutoff { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial DateTimeOffset? CutoffDate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeFilterSummary))]
    public partial TimeSpan CutoffTime { get; set; }

    public DateTime? Cutoff => UseCutoff && CutoffDate is { } date ? date.Date + CutoffTime : null;

    [ObservableProperty]
    public partial bool IsChangeFilterExpanded { get; set; }

    // Cabeçalho do bloco de filtros (útil recolhido): os filtros em uso numa linha.
    public string ChangeFilterSummary
    {
        get
        {
            List<string> parts =
            [
                PeriodOptions[Math.Clamp(SelectedPeriodIndex, 0, PeriodOptions.Count - 1)],
                SelectedSchema is null or AllSchemas ? "Todos os schemas" : $"Schema {SelectedSchema}",
                OriginOptions[Math.Clamp(SelectedOriginIndex, 0, OriginOptions.Count - 1)]
            ];
            if (Cutoff is { } cutoff)
            {
                parts.Add($"Depois de {DisplayFormat.Date(cutoff)}");
            }

            if (ChangeFilterText?.Trim() is { Length: > 0 } text)
            {
                parts.Add($"\"{text}\"");
            }

            if (!ShowSavedWithoutChange)
            {
                parts.Add("Sem gravações sem alteração");
            }

            return string.Join(" · ", parts);
        }
    }

    [ObservableProperty]
    public partial string ChangeCountText { get; private set; }

    [ObservableProperty]
    public partial string ChangeDetailTitle { get; private set; }

    public FileDiffViewModel ChangeDiff { get; }

    // Artefatos
    [ObservableProperty]
    public partial IReadOnlyList<ArtifactNode> ArtifactNodes { get; private set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    [ObservableProperty]
    public partial bool SearchInContent { get; set; }

    public ItemList<ContentMatchItem> ContentMatches { get; } = new();

    [ObservableProperty]
    public partial string ArtifactCountText { get; private set; }

    [ObservableProperty]
    public partial ArtifactNode? SelectedNode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArtifact))]
    public partial SeniorArtifact? SelectedArtifact { get; private set; }

    public bool HasArtifact => SelectedArtifact is not null;

    [ObservableProperty]
    public partial string ArtifactTitle { get; private set; }

    [ObservableProperty]
    public partial string ArtifactSubtitle { get; private set; }

    public ObservableCollection<string> ArtifactFiles { get; } = [];

    [ObservableProperty]
    public partial string? SelectedArtifactFile { get; set; }

    [ObservableProperty]
    public partial CodeDocument? ArtifactDocument { get; private set; }

    public ItemList<HistoryEntryItem> ArtifactHistory { get; } = new();

    public ItemList<CommitItem> ArtifactCommits { get; } = new();

    public FileDiffViewModel ArtifactDiff { get; }

    protected override async Task OnActivatedAsync()
    {
        if (RepositoryFolder.Length > 0 && Directory.Exists(RepositoryFolder))
        {
            await LoadRepositoryAsync();
        }
    }

    partial void OnSelectedSchemaChanged(string? value) => ApplyChangeFilter();

    partial void OnSelectedPeriodIndexChanged(int value) => ApplyChangeFilter();

    partial void OnSelectedOriginIndexChanged(int value) => ApplyChangeFilter();

    partial void OnChangeFilterTextChanged(string value) => ApplyChangeFilter();

    partial void OnShowSavedWithoutChangeChanged(bool value) => ApplyChangeFilter();

    partial void OnUseCutoffChanged(bool value) => OnCutoffChanged();

    partial void OnCutoffDateChanged(DateTimeOffset? value) => OnCutoffChanged();

    partial void OnCutoffTimeChanged(TimeSpan value) => OnCutoffChanged();

    partial void OnSearchTextChanged(string value)
    {
        if (!SearchInContent)
        {
            RebuildTree();
        }
    }

    partial void OnSearchInContentChanged(bool value)
    {
        ContentMatches.Clear();
        RebuildTree();
    }

    partial void OnSelectedNodeChanged(ArtifactNode? value)
    {
        if (value?.Artifact is { } artifact)
        {
            ShowArtifact(artifact);
        }
    }

    partial void OnSelectedArtifactFileChanged(string? value) => _ = LoadArtifactFileAsync(value);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RefreshAsync() => LoadRepositoryAsync();

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task BrowseFolderAsync()
    {
        if (await SelectFolderAsync() is not null)
        {
            await LoadRepositoryAsync();
        }
    }

    [RelayCommand]
    private void SetCutoffToNow()
    {
        var now = DateTime.Now;
        _cutoffLoaded = false;
        CutoffDate = now.Date;
        CutoffTime = new TimeSpan(now.Hour, now.Minute, 0);
        UseCutoff = true;
        _cutoffLoaded = true;
        OnCutoffChanged();
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void OpenFolder() => OpenInExplorer(RepositoryFolder.Trim());

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void OpenArtifactFolder()
    {
        if (SelectedArtifact is { } artifact && _data is not null)
        {
            OpenInExplorer(Path.Combine(_data.Folder, artifact.Folder));
        }
    }

    [RelayCommand]
    private void CopyArtifactPath()
    {
        if (SelectedArtifact is { } artifact && _data is not null)
        {
            Clipboard.SetText(Path.GetFullPath(Path.Combine(_data.Folder, artifact.Folder.Length > 0 ? artifact.Folder : artifact.Id)));
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SearchAsync()
    {
        if (!SearchInContent)
        {
            RebuildTree();
            return;
        }

        if (_data is null)
        {
            ShowError("Abra a pasta do repositório antes de procurar.");
            return;
        }

        var text = SearchText.Trim();
        if (text.Length < 2)
        {
            ShowError("Digite pelo menos 2 caracteres para procurar no conteúdo dos arquivos.");
            return;
        }

        var index = _data.Index;
        (IReadOnlyList<ContentMatch> Matches, bool Truncated) result = ([], false);
        if (!await RunAsync($"Procurando \"{text}\" nos arquivos", async (progress, ct) =>
                result = await Task.Run(() => _contentSearch.Search(index, text, MaxContentMatches, progress, ct), ct),
                requiresConnection: false))
        {
            return;
        }

        _contentSearchText = text;
        ContentMatches.Reset(result.Matches.Select(m => new ContentMatchItem(m)));
        var artifacts = result.Matches.Select(m => m.Artifact.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        ArtifactCountText = $"{result.Matches.Count} ocorrência(s) em {artifacts} artefato(s)" +
                            (result.Truncated ? $" - mostrando só as primeiras {MaxContentMatches}" : "");
        StatusText = $"Pesquisa concluída às {Now()}";
    }

    // Mostra o artefato na aba Artefatos (a partir das outras listas).
    public void GoToArtifact(SeniorArtifact artifact)
    {
        if (_data is null)
        {
            return;
        }

        if (!_nodesById.ContainsKey(artifact.Id) && (SearchInContent || SearchText.Length > 0))
        {
            SearchInContent = false;
            SearchText = "";
        }

        var node = _nodesById.GetValueOrDefault(artifact.Id);
        node?.ExpandAncestors();
        if (node is not null)
        {
            SelectedNode = node;
        }

        if (SelectedArtifact?.Id != artifact.Id)
        {
            ShowArtifact(node?.Artifact ?? _data.Index.Find(artifact.Id) ?? artifact);
        }

        ArtifactRequested?.Invoke(this, node);
    }
    private async Task LoadRepositoryAsync()
    {
        var folder = RepositoryFolder.Trim();
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            folder = await SelectFolderAsync() ?? "";
            if (folder.Length == 0)
            {
                IsRepositoryExpanded = true;
                return;
            }
        }

        SeniorAuditData? data = null;
        if (!await RunAsync("Lendo o repositório de artefatos Senior", async (progress, ct) =>
                data = await Task.Run(() => LoadAsync(folder, progress, ct), ct), requiresConnection: false) || data is null)
        {
            IsRepositoryExpanded = true;
            return;
        }

        _settings.SetValue(SettingNames.SeniorArtifactsFolder, folder);
        Apply(data);
        StatusText = $"Repositório lido às {Now()}";
    }

    private async Task<SeniorAuditData> LoadAsync(string folder, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        const int steps = 4;
        progress.Report(new ProgressInfo(0, steps, "Lendo os artefatos"));
        var index = _catalog.Load(folder, ct);

        progress.Report(new ProgressInfo(1, steps, "Lendo os históricos (historico.yaml)"));
        var (histories, historyErrors) = _historyReader.ReadAll(index, ct);

        progress.Report(new ProgressInfo(2, steps, "Lendo os relatórios de extração"));
        var summaries = _reportReader.ReadSummary(folder);
        var details = _reportReader.ReadLatestDetails(folder, ct);

        progress.Report(new ProgressInfo(3, steps, "Lendo o histórico do Git"));
        GitRepositoryInfo? repository = null;
        string? gitError = null;
        IReadOnlyList<GitCommit> commits = [];
        IReadOnlyList<GitFileChange> pending = [];
        try
        {
            repository = await _git.GetRepositoryInfoAsync(folder, ct);
            if (repository.Head is not null)
            {
                commits = await _git.GetLogAsync(repository, [], null, ct);
            }

            pending = await _git.GetStatusAsync(repository, ct);
        }
        catch (GitException ex)
        {
            gitError = ex.Message;
        }

        // Arquivos ignorados (README, .gitignore...) somem das listas; commits só com eles também.
        pending = [.. pending.Where(p => !SeniorArtifactPaths.IsIgnored(p.Path))];
        commits =
        [
            .. commits
                .Select(c => c with { Files = [.. c.Files.Where(f => !SeniorArtifactPaths.IsIgnored(f.Path))] })
                .Where(c => c.Files.Count > 0)
        ];

        var pendingDates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in pending.Where(p => !p.IsDeleted))
        {
            var path = Path.Combine(folder, change.Path);
            if (File.Exists(path))
            {
                pendingDates[change.Path] = File.GetLastWriteTime(path);
            }
        }

        progress.Report(new ProgressInfo(steps, steps, "Montando a lista de alterações"));
        var commitsByArtifact = GroupCommitsByArtifact(index, commits, pending);
        var changes = BuildChanges(index, histories, commits, pending, pendingDates);
        return new SeniorAuditData(folder, index, histories, historyErrors, summaries, details, repository, gitError,
            commits, pending, commitsByArtifact, changes);
    }

    private void Apply(SeniorAuditData data)
    {
        var previousArtifact = SelectedArtifact;
        _data = data;

        var repository = data.Repository;
        RepositoryHeader = $"{data.Index.Artifacts.Count} artefato(s)" +
                           (data.Index.Schemas.Count > 0 ? $" nos schemas {string.Join(", ", data.Index.Schemas)}" : "");
        var branch = repository is null ? "" : repository.Branch.Length > 0 ? repository.Branch : "(sem commits)";
        RepositoryText = repository is null
            ? $"Histórico do Git indisponível: {data.GitError}"
            : $"Branch {branch}" +
              (repository.Head is { } head
                  ? $" - último commit {head.ShortSha} em {DisplayFormat.Date(head.Date)} por {head.Author}: {head.Subject}"
                  : "");
        RepositorySummary = repository is null
            ? "Git indisponível"
            : branch + (repository.Head is { } last ? $" · {last.ShortSha} · {DisplayFormat.Date(last.Date)}" : "");
        HasPending = data.Pending.Count > 0;
        PendingText = repository is null ? ""
            : HasPending ? $"{data.Pending.Count} arquivo(s) sem commit"
            : "sem pendências";
        IsRepositoryExpanded = false;

        var previousSchema = SelectedSchema;
        Schemas.Clear();
        Schemas.Add(AllSchemas);
        foreach (var schema in data.Index.Schemas)
        {
            Schemas.Add(schema);
        }

        SelectedSchema = previousSchema is not null && Schemas.Contains(previousSchema) ? previousSchema : AllSchemas;

        ExtractionCards = BuildCards(data);
        ExtractionCommits.Reset(data.CommitsByArtifact.GetValueOrDefault(SeniorExportReportWriter.SummaryFileName) ?? []);
        ExtractionDiff.Clear();
        ApplyChangeFilter();

        ContentMatches.Clear();
        RebuildTree();
        if (previousArtifact is not null)
        {
            var node = _nodesById.GetValueOrDefault(previousArtifact.Id);
            node?.ExpandAncestors();
            SelectedNode = node;
            ShowArtifact(data.Index.Find(previousArtifact.Id) ?? previousArtifact);
        }
        else
        {
            ShowArtifact(null);
        }

        var warnings = new List<string>();
        if (data.Index.Artifacts.Count == 0 && data.Summaries.Count == 0)
        {
            warnings.Add("A pasta não tem artefatos Senior (pastas de schema com webservices, cbds ou regras) nem o relatorio-extracao.txt.");
        }

        if (data.GitError is not null)
        {
            warnings.Add($"Git: {data.GitError}");
        }

        if (data.HistoryErrors.Count > 0)
        {
            warnings.Add($"{data.HistoryErrors.Count} historico.yaml não puderam ser lidos: " +
                         string.Join("; ", data.HistoryErrors.Take(MaxListedErrors)));
        }

        if (warnings.Count > 0)
        {
            ShowWarning(string.Join("\n", warnings));
        }
        else
        {
            HideNotice();
        }
    }

    private static Dictionary<string, IReadOnlyList<CommitItem>> GroupCommitsByArtifact(SeniorArtifactIndex index,
        IReadOnlyList<GitCommit> commits, IReadOnlyList<GitFileChange> pending)
    {
        var groups = new Dictionary<string, List<CommitItem>>(StringComparer.OrdinalIgnoreCase);

        void Add(GitCommit? commit, IEnumerable<GitFileChange> files)
        {
            foreach (var group in files.GroupBy(f => ArtifactKey(index, f.Path), StringComparer.OrdinalIgnoreCase))
            {
                if (!groups.TryGetValue(group.Key, out var list))
                {
                    groups[group.Key] = list = [];
                }

                list.Add(new CommitItem(commit, group.ToList()));
            }
        }

        Add(null, pending);
        foreach (var commit in commits)
        {
            Add(commit, commit.Files);
        }

        return groups.ToDictionary(g => g.Key, g => (IReadOnlyList<CommitItem>)g.Value, StringComparer.OrdinalIgnoreCase);
    }

    private static List<ChangeItem> BuildChanges(SeniorArtifactIndex index, IReadOnlyDictionary<string, SeniorHistory> histories,
        IReadOnlyList<GitCommit> commits, IReadOnlyList<GitFileChange> pending, IReadOnlyDictionary<string, DateTime> pendingDates)
    {
        // O relatorio-extracao.txt muda a cada extração: fica de fora da lista (o histórico dele está na aba
        // "Última extração"); um commit só com ele também.
        bool Listed(GitFileChange file) =>
            index.FindByFile(file.Path)?.Kind is not SeniorArtifactKind.ExtractionReport;

        pending = [.. pending.Where(Listed)];
        commits =
        [
            .. commits
                .Select(c => c with { Files = [.. c.Files.Where(Listed)] })
                .Where(c => c.Files.Count > 0)
        ];

        var changes = new List<ChangeItem>();
        foreach (var group in pending.GroupBy(p => ArtifactKey(index, p.Path), StringComparer.OrdinalIgnoreCase))
        {
            var files = group.ToList();
            var date = files.Select(f => pendingDates.TryGetValue(f.Path, out var d) ? d : (DateTime?)null).Max();
            changes.Add(CreateGitChange(ChangeOrigin.Pending, null, index.FindByFile(files[0].Path), files, date, "",
                "Ainda sem commit"));
        }

        foreach (var commit in commits)
        {
            var groups = commit.Files.GroupBy(f => ArtifactKey(index, f.Path), StringComparer.OrdinalIgnoreCase).ToList();
            if (groups.Count > BulkCommitArtifacts)
            {
                changes.Add(new ChangeItem
                {
                    Origin = ChangeOrigin.Commit,
                    Date = commit.Date,
                    Schema = string.Join(", ", commit.Files
                        .Select(f => index.FindByFile(f.Path)?.Schema)
                        .OfType<string>()
                        .Where(s => s.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase)),
                    KindText = "Vários",
                    ArtifactName = $"{groups.Count} artefatos",
                    Action = SeniorAuditTexts.ActionText(commit.Files),
                    User = commit.Author,
                    Detail = $"{commit.Subject}: {commit.Files.Count} arquivo(s)",
                    Commit = commit,
                    Files = commit.Files,
                    IsBulk = true
                });
                continue;
            }

            foreach (var group in groups)
            {
                var files = group.ToList();
                changes.Add(CreateGitChange(ChangeOrigin.Commit, commit, index.FindByFile(files[0].Path), files, commit.Date,
                    commit.Author, commit.Subject));
            }
        }

        foreach (var (id, history) in histories)
        {
            var artifact = index.Find(id);
            foreach (var entry in history.Entries)
            {
                changes.Add(new ChangeItem
                {
                    Origin = ChangeOrigin.Senior,
                    Date = entry.Date,
                    Schema = artifact?.Schema ?? "",
                    KindText = artifact is null ? "" : SeniorAuditTexts.KindText(artifact.Kind),
                    ArtifactName = artifact?.FullName ?? id,
                    Action = "Gravação no Senior",
                    User = entry.User,
                    Detail = HistoryEntryItem.FieldsText(entry, ChangeDetailSkippedKeys),
                    Artifact = artifact,
                    History = history,
                    Entry = entry
                });
            }
        }

        return changes;
    }

    private static ChangeItem CreateGitChange(ChangeOrigin origin, GitCommit? commit, SeniorArtifact? artifact,
        IReadOnlyList<GitFileChange> files, DateTime? date, string user, string subject) =>
        new()
        {
            Origin = origin,
            Date = date,
            Schema = artifact?.Schema ?? "",
            KindText = artifact is null ? "Repositório" : SeniorAuditTexts.KindText(artifact.Kind),
            ArtifactName = artifact?.FullName ?? files[0].Path,
            Action = SeniorAuditTexts.ActionText(files),
            User = user,
            Detail = $"{subject}: {SeniorAuditTexts.FilesText(files)}",
            Artifact = artifact,
            Commit = commit,
            Files = files
        };

    // Arquivos que não são artefatos (README, .gitignore...) ficam agrupados pelo próprio caminho.
    private static string ArtifactKey(SeniorArtifactIndex index, string path) => index.FindByFile(path)?.Id ?? path;

    private IReadOnlyList<ReportCardItem> BuildCards(SeniorAuditData data)
    {
        var artifacts = new Dictionary<string, SeniorArtifact>(StringComparer.OrdinalIgnoreCase);
        foreach (var artifact in data.Index.Artifacts)
        {
            artifacts.TryAdd(ReportKey(artifact.Schema, artifact.Kind, artifact.FullName), artifact);
        }

        var schemas = data.Summaries.Select(s => s.Schema)
            .Union(data.Details.Select(d => d.Schema), StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase);

        var cards = new List<ReportCardItem>();
        foreach (var schema in schemas)
        {
            var summary = data.Summaries.FirstOrDefault(s => s.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase));
            var details = data.Details.FirstOrDefault(d => d.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase));

            var subtitle = summary is null
                ? "Sem seção no relatorio-extracao.txt"
                : $"Início {summary.Get("Início:")} - fim {summary.Get("Fim:")} - duração {summary.Get("Duração:")}";

            var groups = summary?.Groups
                .Select(g => new ReportGroupItem(g.Title, g.Fields.Select(f => new ReportFieldItem(f)).ToList()))
                .ToList() ?? [];

            string detailsText;
            if (details is null)
            {
                detailsText = "Relatório detalhado não encontrado na pasta (ele não é versionado; fica só onde a extração foi feita).";
            }
            else
            {
                detailsText = $"Relatório detalhado: {details.FileName}";
                if (DateTime.TryParseExact(summary?.Get("Início:"), SummaryStartFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var started) && Math.Abs((started - details.Started).TotalSeconds) > 1)
                {
                    detailsText += " - atenção: é de outra extração, não da que está no resumo";
                }
            }

            var sections = details?.Sections.Select(s => BuildSection(artifacts, schema, s)).ToList() ?? [];
            cards.Add(new ReportCardItem($"Schema {schema}", subtitle, groups, detailsText, sections));
        }

        return cards;
    }

    // Itens repetidos (ex.: o mesmo erro para cada registro duplicado) aparecem uma vez, com a contagem.
    private static ReportSectionItem BuildSection(IReadOnlyDictionary<string, SeniorArtifact> artifacts, string schema,
        SeniorReportSection section)
    {
        var lines = section.Notes.Select(n => new ReportLineItem(n, null)).ToList();
        lines.AddRange(section.Items
            .GroupBy(i => i, StringComparer.Ordinal)
            .Select(g => new ReportLineItem(g.Count() > 1 ? $"{g.Key} ({g.Count()} vezes)" : g.Key,
                FindReportArtifact(artifacts, schema, g.Key))));

        var count = section.Count;
        var header = count is null ? section.Title : $"{section.Title} ({count}){section.Suffix}";
        var critical = count > 0 &&
                       (section.Title.StartsWith("Erros", StringComparison.OrdinalIgnoreCase) ||
                        section.Title.StartsWith("Possíveis credenciais", StringComparison.OrdinalIgnoreCase));
        var caution = count > 0 && !critical &&
                      (section.Title.StartsWith("Avisos", StringComparison.OrdinalIgnoreCase) ||
                       section.Title.StartsWith("Nomes repetidos", StringComparison.OrdinalIgnoreCase) ||
                       section.Title.StartsWith("Arquivos órfãos", StringComparison.OrdinalIgnoreCase) ||
                       section.Title.StartsWith("Itens da lista não encontrados", StringComparison.OrdinalIgnoreCase));
        return new ReportSectionItem(header, lines, critical, caution);
    }

    // "Webservice X", "Tabela X"... (itens gravados, não encontrados) ou "serviço/porta, linha N: ..."
    // (possíveis credenciais).
    private static SeniorArtifact? FindReportArtifact(IReadOnlyDictionary<string, SeniorArtifact> artifacts, string schema,
        string text)
    {
        foreach (var (prefix, kind) in ReportItemPrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                return artifacts.GetValueOrDefault(ReportKey(schema, kind, text[prefix.Length..].Trim()));
            }
        }

        var line = text.IndexOf(", linha ", StringComparison.Ordinal);
        return line > 0 ? artifacts.GetValueOrDefault(ReportKey(schema, SeniorArtifactKind.Port, text[..line])) : null;
    }

    private static string ReportKey(string schema, SeniorArtifactKind kind, string fullName) => $"{schema}|{kind}|{fullName}";

    private void ApplyChangeFilter()
    {
        if (_data is null)
        {
            Changes.Clear();
            ChangeCountText = "";
            return;
        }

        var since = SelectedPeriodIndex switch
        {
            0 => DateTime.Today.AddDays(-7),
            1 => DateTime.Today.AddDays(-30),
            2 => DateTime.Today.AddDays(-90),
            3 => DateTime.Today.AddYears(-1),
            _ => (DateTime?)null
        };
        var cutoff = Cutoff;
        var schema = SelectedSchema is null or AllSchemas ? null : SelectedSchema;
        var text = ChangeFilterText.Trim();

        // O corte vale também para as pendências (data de gravação do arquivo); sem data, a linha fica.
        var matching = _data.Changes
            .Where(c => c.Origin == ChangeOrigin.Pending || since is null || c.Date >= since)
            .Where(c => cutoff is null || c.Date is null || c.Date >= cutoff)
            .Where(c => SelectedOriginIndex switch
            {
                1 => c.Origin != ChangeOrigin.Senior,
                2 => c.Origin == ChangeOrigin.Senior,
                _ => true
            })
            .Where(c => schema is null || c.Schema.Split(", ").Contains(schema, StringComparer.OrdinalIgnoreCase))
            .Where(c => text.Length == 0 || c.MatchesText(text))
            .ToList();
        var items = matching
            .Where(c => ShowSavedWithoutChange || !c.IsSavedWithoutChange)
            .OrderBy(c => c.Origin == ChangeOrigin.Pending ? 0 : 1)
            .ThenByDescending(c => c.Date ?? DateTime.MinValue)
            .ThenBy(c => c.ArtifactName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var savedShown = items.Count(c => c.IsSavedWithoutChange);
        var savedHidden = matching.Count - items.Count;
        Changes.Reset(items);
        ChangeCountText = $"{items.Count} alteração(ões): " +
                          $"{items.Count(c => c.Origin == ChangeOrigin.Pending)} pendente(s) de commit, " +
                          $"{items.Count(c => c.Origin == ChangeOrigin.Commit)} em commits, " +
                          $"{items.Count(c => c.Origin == ChangeOrigin.Senior)} registrada(s) pelo Senior" +
                          (savedShown > 0 ? $", {savedShown} gravação(ões) sem alteração" : "") +
                          (cutoff is null ? "" : $" - depois de {DisplayFormat.Date(cutoff)}") +
                          (savedHidden > 0 ? $" - {savedHidden} gravação(ões) sem alteração oculta(s)" : "");
    }

    private void LoadCutoff(IAppSettings settings)
    {
        var saved = DateTime.TryParseExact(settings.GetValue(SettingNames.SeniorAuditCutoff), CutoffSettingFormat,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : DateTime.Today;
        CutoffDate = saved.Date;
        CutoffTime = saved.TimeOfDay;
        UseCutoff = settings.GetFlag(SettingNames.SeniorAuditUseCutoff);
        _cutoffLoaded = true;
    }

    private void OnCutoffChanged()
    {
        if (!_cutoffLoaded)
        {
            return;
        }

        _settings.SetFlag(SettingNames.SeniorAuditUseCutoff, UseCutoff);
        if (CutoffDate is { } date)
        {
            _settings.SetValue(SettingNames.SeniorAuditCutoff,
                (date.Date + CutoffTime).ToString(CutoffSettingFormat, CultureInfo.InvariantCulture));
        }

        ApplyChangeFilter();
    }

    private void ShowChange(ChangeItem? change)
    {
        if (change is null || _data is null)
        {
            ChangeDetailTitle = NoChangeSelectedText;
            ChangeDiff.Clear();
            return;
        }

        ChangeDetailTitle = $"{change.OriginText}{(change.CommitText.Length > 0 ? " " + change.CommitText : "")} - " +
                            $"{change.KindText} {change.ArtifactName}".Trim();

        if (change is { History: { } history, Entry: { } entry })
        {
            ChangeDiff.ShowText("historico.yaml", EntryText(history, entry));
        }
        else if (change.IsBulk)
        {
            ChangeDiff.ShowText("", $"{change.Files.Count} arquivo(s) neste commit; a diferença não é mostrada para não pesar. " +
                                    "Abra o artefato para ver a diferença dele.\n\n" +
                                    string.Join("\n", SeniorAuditTexts.HistoryLast(change.Files).Select(f => $"{SeniorAuditTexts.StatusText(f.Status),-9} {f.Path}")));
        }
        else
        {
            ShowDiff(ChangeDiff, change.Commit, change.Files);
        }
    }

    // Registro do historico.yaml: identificação do artefato e todos os campos da linha.
    private static string EntryText(SeniorHistory history, SeniorHistoryEntry entry)
    {
        var lines = new List<string>
        {
            $"# {history.RelativeFile}",
            "# Gravação registrada pelo próprio Senior (não é uma diferença de conteúdo vista pelo Git)"
        };
        lines.AddRange(history.Header.Concat(entry.Fields).Select(f => $"{f.Key}: {f.Value}"));
        return string.Join("\n", lines);
    }

    private void ShowCommitDiff(FileDiffViewModel target, CommitItem? item)
    {
        if (item is null)
        {
            target.Clear();
        }
        else
        {
            ShowDiff(target, item.Commit, item.Files);
        }
    }

    private void ShowDiff(FileDiffViewModel target, GitCommit? commit, IReadOnlyList<GitFileChange> files)
    {
        if (_data is not { Repository: { } repository } data)
        {
            target.Clear();
            ShowError(_data?.GitError ?? "A pasta não é um repositório Git.");
            return;
        }

        target.Show(repository, data.Folder, commit, files);
    }

    private void RebuildTree()
    {
        _nodesById = new Dictionary<string, ArtifactNode>(StringComparer.OrdinalIgnoreCase);
        if (_data is null)
        {
            ArtifactNodes = [];
            ArtifactCountText = "";
            return;
        }

        var index = _data.Index;
        var filter = SearchInContent ? "" : SearchText.Trim();
        var matched = index.Artifacts
            .Where(a => filter.Length == 0 ||
                        a.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                        a.Id.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var roots = new List<ArtifactNode>();
        foreach (var schemaGroup in matched.GroupBy(a => a.Schema, StringComparer.OrdinalIgnoreCase))
        {
            if (schemaGroup.Key.Length == 0)
            {
                roots.AddRange(schemaGroup.Select(a => AddLeaf(a.Name, a, null)));
                continue;
            }

            var schemaNode = new ArtifactNode(schemaGroup.Key) { IsExpanded = true };
            roots.Add(schemaNode);
            var items = schemaGroup.ToList();
            AddWebServices(schemaNode, schemaGroup.Key, items, index, consumed: false);
            AddWebServices(schemaNode, schemaGroup.Key, items, index, consumed: true);
            AddFlat(schemaNode, "Tabelas USU_T*", items, SeniorArtifactKind.Table);
            AddFlat(schemaNode, "Campos USU_* em tabelas padrão", items, SeniorArtifactKind.StandardTableFields);
            AddFlat(schemaNode, "Listas", items, SeniorArtifactKind.List);
            AddFlat(schemaNode, "Visões", items, SeniorArtifactKind.View);
            AddRules(schemaNode, items);
            foreach (var dependencies in items.Where(a => a.Kind == SeniorArtifactKind.Dependencies))
            {
                AddLeaf(dependencies.Name, dependencies, schemaNode);
            }
        }

        if (filter.Length > 0 && matched.Count <= AutoExpandLimit)
        {
            foreach (var root in roots)
            {
                root.ExpandAll();
            }
        }

        ArtifactNodes = roots;
        if (!SearchInContent || ContentMatches.Count == 0)
        {
            ArtifactCountText = filter.Length == 0
                ? $"{index.Artifacts.Count} artefato(s)"
                : $"{matched.Count} de {index.Artifacts.Count} artefato(s)";
        }
    }

    private ArtifactNode AddLeaf(string text, SeniorArtifact artifact, ArtifactNode? parent)
    {
        var node = new ArtifactNode(text, artifact, parent);
        _nodesById[artifact.Id] = node;
        return node;
    }

    // Serviços com as portas como filhos; um serviço entra se ele ou uma das portas passou no filtro.
    private void AddWebServices(ArtifactNode schemaNode, string schema, List<SeniorArtifact> items, SeniorArtifactIndex index,
        bool consumed)
    {
        var (serviceKind, portKind, title) = consumed
            ? (SeniorArtifactKind.ConsumedWebService, SeniorArtifactKind.ConsumedPort, "Webservices consumidos")
            : (SeniorArtifactKind.WebService, SeniorArtifactKind.Port, "Webservices");
        var services = items.Where(a => a.Kind == serviceKind)
            .ToDictionary(a => a.Name, StringComparer.OrdinalIgnoreCase);
        var ports = items.Where(a => a.Kind == portKind)
            .ToLookup(a => a.Container, StringComparer.OrdinalIgnoreCase);
        var names = services.Keys.Union(ports.Select(p => p.Key), StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0)
        {
            return;
        }

        var group = new ArtifactNode($"{title} ({names.Count})", null, schemaNode);
        foreach (var name in names)
        {
            var service = services.GetValueOrDefault(name) ?? index.Find(SeniorArtifactPaths.WebServiceId(schema, name, consumed));
            var serviceNode = service is null ? new ArtifactNode(name, null, group) : AddLeaf(name, service, group);
            foreach (var port in ports[name])
            {
                AddLeaf(port.Name, port, serviceNode);
            }
        }
    }

    private void AddFlat(ArtifactNode schemaNode, string title, List<SeniorArtifact> items, SeniorArtifactKind kind)
    {
        var artifacts = items.Where(a => a.Kind == kind).ToList();
        if (artifacts.Count == 0)
        {
            return;
        }

        var group = new ArtifactNode($"{title} ({artifacts.Count})", null, schemaNode);
        foreach (var artifact in artifacts)
        {
            AddLeaf(artifact.Name, artifact, group);
        }
    }

    private void AddRules(ArtifactNode schemaNode, List<SeniorArtifact> items)
    {
        var rules = items.Where(a => a.Kind == SeniorArtifactKind.RuleLink).ToList();
        if (rules.Count == 0)
        {
            return;
        }

        var group = new ArtifactNode($"Regras - vínculos E098REG ({rules.Count})", null, schemaNode);
        foreach (var module in rules.GroupBy(r => r.Container, StringComparer.OrdinalIgnoreCase))
        {
            var moduleNode = new ArtifactNode($"{module.Key} ({module.Count()})", null, group);
            foreach (var rule in module)
            {
                AddLeaf(rule.Name, rule, moduleNode);
            }
        }
    }

    private void ShowArtifact(SeniorArtifact? artifact)
    {
        // Limpa o arquivo antes, para o conteúdo ser recarregado mesmo com o mesmo nome (ex.: porta.yaml).
        SelectedArtifactFile = null;
        SelectedArtifact = artifact;
        ArtifactFiles.Clear();
        ArtifactDocument = null;
        ArtifactDiff.Clear();
        if (artifact is null || _data is null)
        {
            ArtifactTitle = "Nenhum artefato selecionado";
            ArtifactSubtitle = "Escolha um artefato na árvore ou procure pelo nome.";
            ArtifactHistory.Clear();
            ArtifactCommits.Clear();
            SelectedArtifactFile = null;
            return;
        }

        ArtifactTitle = $"{SeniorAuditTexts.KindText(artifact.Kind)} {artifact.FullName}";
        foreach (var file in artifact.Files)
        {
            ArtifactFiles.Add(Path.GetFileName(file));
        }

        var history = _data.Histories.GetValueOrDefault(artifact.Id);
        ArtifactHistory.Reset(history?.Entries
            .OrderByDescending(e => e.Date ?? DateTime.MinValue)
            .Select(e => new HistoryEntryItem(e)) ?? []);

        var commits = _data.CommitsByArtifact.GetValueOrDefault(artifact.Id) ?? [];
        ArtifactCommits.Reset(commits);

        var place = artifact.Exists
            ? Path.GetFullPath(Path.Combine(_data.Folder, artifact.Folder))
            : "removido (existe só no histórico do Git)";
        ArtifactSubtitle = $"{(artifact.Schema.Length > 0 ? artifact.Schema + " - " : "")}{place} - " +
                           $"{history?.Entries.Count ?? 0} gravação(ões) registrada(s) pelo Senior - " +
                           $"{commits.Count(c => !c.IsPending)} commit(s)" +
                           (commits.Any(c => c.IsPending) ? " - com alterações ainda sem commit" : "");
        SelectedArtifactFile = ArtifactFiles.FirstOrDefault();
    }

    private Task LoadArtifactFileAsync(string? fileName) => _artifactFile.RunAsync(async ct =>
    {
        // Linha e texto a destacar, quando o arquivo foi aberto por um resultado da pesquisa no conteúdo.
        var target = _artifactFileTarget is { } pending && pending.FileName == fileName ? pending : default((string FileName, int Line, string Highlight)?);
        _artifactFileTarget = null;
        ArtifactDocument = null;
        if (fileName is null || SelectedArtifact is not { } artifact || _data is null ||
            artifact.Files.FirstOrDefault(f => Path.GetFileName(f) == fileName) is not { } file)
        {
            return;
        }

        var path = Path.Combine(_data.Folder, file);
        var length = await Task.Run(() => new FileInfo(path).Length, ct);
        if (length > MaxFileLength)
        {
            ArtifactDocument = new CodeDocument("",
                $"Arquivo com {DisplayFormat.Bytes(length)}, grande demais para exibir aqui. Use \"Abrir pasta do artefato\".");
            return;
        }

        var content = await Task.Run(() => File.ReadAllTextAsync(path, ct), ct);
        ArtifactDocument = new CodeDocument(fileName, content.ReplaceLineEndings("\n"), Line: target?.Line, Highlight: target?.Highlight);
    }, ShowError);

    private void OpenInExplorer(string folder)
    {
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            ShowError("A pasta não existe.");
            return;
        }

        try
        {
            _output.OpenFolder(folder);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private async Task<string?> SelectFolderAsync()
    {
        var initial = Directory.Exists(RepositoryFolder)
            ? RepositoryFolder
            : _settings.DefaultOutputFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var folder = await Host.PickFolderAsync("Pasta do repositório de artefatos Senior (com o relatorio-extracao.txt)", initial);
        if (folder is not null)
        {
            RepositoryFolder = folder;
        }

        return folder;
    }

    // Pasta usada antes nesta tela ou, na primeira vez, a pasta da exportação, se já tiver o relatório.
    private static string InitialFolder(IAppSettings settings)
    {
        var saved = settings.GetValue(SettingNames.SeniorArtifactsFolder);
        if (!string.IsNullOrWhiteSpace(saved))
        {
            return saved;
        }

        var output = settings.DefaultOutputFolder;
        return output is not null && File.Exists(Path.Combine(output, SeniorExportReportWriter.SummaryFileName)) ? output : "";
    }
}
