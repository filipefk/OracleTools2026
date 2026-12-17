using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OracleTools2026.Data;
using OracleTools2026.Models;
using OracleTools2026.Models.Git;
using OracleTools2026.Presentation;
using OracleTools2026.Services;
using OracleTools2026.Settings;
using System.Collections.ObjectModel;

namespace OracleTools2026.ViewModels.ExtractDdl;

public sealed partial class ExtractDdlViewModel : ToolViewModelBase
{
    public const string AllOption = "Todos";

    private const int MaxListedItems = 15;

    private readonly DdlExtractor _extractor;
    private readonly InvalidObjectRecompiler _recompiler;
    private readonly DdlOutputService _output;
    private readonly DdlExtractionReportWriter _reportWriter;
    private readonly DdlExtractionReportReader _reportReader;
    private readonly GitClient _git;
    private readonly IAppSettings _settings;
    private bool _loadingSettings;
    private CancellationTokenSource? _gitCheck;

    public ExtractDdlViewModel(ToolServices services, DdlExtractor extractor, InvalidObjectRecompiler recompiler,
        DdlOutputService output, DdlExtractionReportWriter reportWriter, DdlExtractionReportReader reportReader, GitClient git,
        IAppSettings settings)
        : base(services, "Extract DDL Oracle")
    {
        _extractor = extractor;
        _recompiler = recompiler;
        _output = output;
        _reportWriter = reportWriter;
        _reportReader = reportReader;
        _git = git;
        _settings = settings;
        GitFolderText = "";
        CompiledAfterText = "";
        CompiledAfterDate = DateTime.Today;

        Owner = "";
        SelectedType = AllOption;
        NameFilter = "";
        Days = double.NaN;
        ManualList = "";
        OutputFolder = "";
        ReloadSettings();

        Objects.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Objects.Count) or nameof(Objects.CheckedCount))
            {
                OnPropertyChanged(nameof(CountText));
            }
        };
    }

    public ObservableCollection<string> Owners { get; } = [AllOption];

    public IReadOnlyList<string> Types { get; } = [AllOption, .. DatabaseObjectRepository.SupportedTypes];

    [ObservableProperty]
    public partial string Owner { get; set; }

    [ObservableProperty]
    public partial string SelectedType { get; set; }

    [ObservableProperty]
    public partial string NameFilter { get; set; }

    [ObservableProperty]
    public partial double Days { get; set; }

    // Filtro do Listar: só os objetos compilados a partir desta data e hora. Na pasta versionada vem do início da
    // última extração do owner no relatorio-extracao-ddl.txt.
    [ObservableProperty]
    public partial bool UseCompiledAfter { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset? CompiledAfterDate { get; set; }

    [ObservableProperty]
    public partial TimeSpan CompiledAfterTime { get; set; }

    [ObservableProperty]
    public partial string CompiledAfterText { get; set; }

    public DateTime? CompiledAfter => UseCompiledAfter && CompiledAfterDate is { } date ? date.Date + CompiledAfterTime : null;

    [ObservableProperty]
    public partial string ManualList { get; set; }

    [ObservableProperty]
    public partial int SourceIndex { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFileDestination))]
    [NotifyPropertyChangedFor(nameof(CanUseGitMode))]
    public partial int DestinationIndex { get; set; }

    partial void OnDestinationIndexChanged(int value) => ApplyLastExtractionFilter();

    public bool IsFileDestination => Destination == ExtractionDestination.Files;

    [ObservableProperty]
    public partial string OutputFolder { get; set; }

    [ObservableProperty]
    public partial bool IncludeHeader { get; set; }

    [ObservableProperty]
    public partial bool InlineCompileErrors { get; set; }

    // Pasta versionada pelo git: cabeçalho estável, relatório na pasta e pergunta para apagar os arquivos dos
    // objetos removidos do banco. Só vale quando a pasta está num repositório git.
    [ObservableProperty]
    public partial bool UseGitMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUseGitMode))]
    public partial bool IsGitFolder { get; set; }

    [ObservableProperty]
    public partial string GitFolderText { get; set; }

    public bool CanUseGitMode => IsFileDestination && IsGitFolder;

    private bool IsGitModeActive => UseGitMode && CanUseGitMode;

    partial void OnIsGitFolderChanged(bool value) => ApplyLastExtractionFilter();

    partial void OnOwnerChanged(string value) => ApplyLastExtractionFilter();

    // Pasta versionada: o filtro de data passa a ser o início da última extração do owner escolhido. Sem o relatório
    // ou sem a seção do owner (ou com Todos os owners), o filtro é retirado e o Listar traz tudo. Fora da pasta
    // versionada o filtro fica como o usuário deixou.
    private void ApplyLastExtractionFilter()
    {
        if (!IsGitModeActive)
        {
            CompiledAfterText = "";
            return;
        }

        var owner = NullIfAll(Owner)?.ToUpperInvariant();
        DateTime? started = null;
        string? error = null;
        if (owner is not null)
        {
            try
            {
                started = _reportReader.GetLastExtractionStart(OutputFolder.Trim(), owner);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        if (started is { } date)
        {
            CompiledAfterDate = date.Date;
            CompiledAfterTime = new TimeSpan(date.Hour, date.Minute, 0);
            UseCompiledAfter = true;
            CompiledAfterText = $"Última extração de {owner} no {DdlExtractionReportWriter.SummaryFileName}.";
        }
        else
        {
            UseCompiledAfter = false;
            CompiledAfterText = owner is null
                ? "Escolha um owner para usar a data da última extração."
                : error is not null
                    ? $"Não foi possível ler o {DdlExtractionReportWriter.SummaryFileName}: {error}"
                    : $"Sem extração anterior de {owner} no {DdlExtractionReportWriter.SummaryFileName}: lista todos os objetos.";
        }
    }

    public CheckableItemList<DatabaseObjectItem> Objects { get; } = new();

    public string CountText => $"{Objects.Count} itens listados - {Objects.CheckedCount} itens selecionados";

    private ExtractionSource Source => (ExtractionSource)SourceIndex;

    private ExtractionDestination Destination => (ExtractionDestination)DestinationIndex;

    private DdlExtractionOptions ExtractionOptions => new(IncludeHeader, InlineCompileErrors);

    private sealed class OwnerResults
    {
        public List<DdlReportItem> Written { get; } = [];
        public List<DdlReportItem> Unchanged { get; } = [];
        public List<string> Errors { get; } = [];
    }

    // Relê as opções gravadas (podem ter sido alteradas na página de Parâmetros).
    public void ReloadSettings()
    {
        _loadingSettings = true;
        try
        {
            IncludeHeader = _settings.IncludeHeaderOnDdlExtraction;
            InlineCompileErrors = _settings.InlineCompileErrorsOnDdlExtraction;
            UseGitMode = _settings.GetFlag(SettingNames.GitModeOnDdlExtraction);
            OutputFolder = _settings.DefaultOutputFolder ?? "";
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    partial void OnIncludeHeaderChanged(bool value)
    {
        if (!_loadingSettings)
        {
            _settings.IncludeHeaderOnDdlExtraction = value;
        }
    }

    partial void OnInlineCompileErrorsChanged(bool value)
    {
        if (!_loadingSettings)
        {
            _settings.InlineCompileErrorsOnDdlExtraction = value;
        }
    }

    partial void OnUseGitModeChanged(bool value)
    {
        if (!_loadingSettings)
        {
            _settings.SetFlag(SettingNames.GitModeOnDdlExtraction, value);
        }

        ApplyLastExtractionFilter();
    }

    partial void OnOutputFolderChanged(string value) => _ = CheckGitFolderAsync(value);

    // Verifica se a pasta está num repositório git (só "git rev-parse"/"git log -1"). A pasta muda a cada tecla:
    // espera a digitação parar e descarta a verificação anterior. Os erros ficam aqui dentro (a chamada não é
    // aguardada).
    private async Task CheckGitFolderAsync(string folder)
    {
        _gitCheck?.Cancel();
        var check = _gitCheck = new CancellationTokenSource();
        try
        {
            await Task.Delay(400, check.Token);
            var repository = await Task.Run(() => FindRepositoryAsync(folder.Trim(), check.Token), check.Token);
            if (!check.IsCancellationRequested)
            {
                (IsGitFolder, GitFolderText) = repository is null
                    ? (false, folder.Trim().Length == 0 ? "" : "A pasta não está num repositório git.")
                    : (true, $"Repositório git: {repository.TopLevel.Replace('/', Path.DirectorySeparatorChar)}" +
                             (repository.Branch.Length > 0 ? $" (branch {repository.Branch})" : ""));
                ApplyLastExtractionFilter();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!check.IsCancellationRequested)
            {
                IsGitFolder = false;
                GitFolderText = ex.Message;
            }
        }
    }

    // null quando a pasta não existe ou não está num repositório; o git ausente vira exceção (mensagem na tela).
    private async Task<GitRepositoryInfo?> FindRepositoryAsync(string folder, CancellationToken cancellationToken)
    {
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            return null;
        }

        try
        {
            return await _git.GetRepositoryInfoAsync(folder, cancellationToken);
        }
        catch (GitException ex) when (ex.Message != GitClient.NotFoundMessage)
        {
            return null;
        }
    }

    protected override async Task OnActivatedAsync()
    {
        if (Session.IsConnected)
        {
            await LoadOwnersAsync();
        }
    }

    // A conexão é compartilhada com as outras telas. Os objetos listados são do banco anterior e não
    // podem ser extraídos/recompilados no novo.
    protected override async Task OnConnectionChangedAsync()
    {
        Objects.Clear();
        if (Session.IsConnected)
        {
            await LoadOwnersAsync();
        }
    }

    private async Task LoadOwnersAsync()
    {
        try
        {
            var owners = await Task.Run(() => Services.Repository.GetOwnersAsync());
            var typed = Owner;
            Owners.Clear();
            Owners.Add(AllOption);
            foreach (var owner in owners)
            {
                Owners.Add(owner);
            }

            Owner = typed;
        }
        catch (Exception ex)
        {
            ShowError($"Problemas ao buscar informações do banco:\n{ex.Message}");
        }
    }

    private static string? NullIfAll(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Equals(AllOption, StringComparison.OrdinalIgnoreCase) ? null : value.Trim();

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SearchAsync()
    {
        var owner = NullIfAll(Owner);
        var type = NullIfAll(SelectedType);
        var name = NameFilter;
        var compiledAfter = CompiledAfter;
        var afterText = compiledAfter is { } after ? $" compilados após {after:dd/MM/yyyy HH:mm}" : "";
        IReadOnlyList<DatabaseObject> objects = [];
        if (await RunAsync($"Listando objetos{afterText}", async (_, ct) =>
                objects = await Task.Run(() => Services.Repository.SearchAsync(owner, type, name, compiledAfter, ct), ct)))
        {
            ShowObjects(objects, compiledAfter is null ? "Nenhum objeto encontrado!" : $"Nenhum objeto{afterText}.");
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ListRecentAsync()
    {
        if (double.IsNaN(Days))
        {
            ShowWarning("Informe no campo Dias o período das últimas compilações.");
            return;
        }

        var days = (int)Math.Clamp(Days, 1, 3650);
        Owner = "";
        SelectedType = AllOption;
        NameFilter = "";

        IReadOnlyList<DatabaseObject> objects = [];
        if (await RunAsync($"Listando objetos compilados nos últimos {days} dias", async (_, ct) =>
                objects = await Task.Run(() => Services.Repository.GetRecentlyCompiledAsync(days, ct), ct)))
        {
            ShowObjects(objects, $"Nenhum objeto compilado nos últimos {days} dias.");
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ListInvalidAsync() => ListInvalidObjectsAsync();

    private async Task ListInvalidObjectsAsync()
    {
        var owner = NullIfAll(Owner);
        var type = NullIfAll(SelectedType);
        var name = NameFilter;
        IReadOnlyList<DatabaseObject> objects = [];
        if (await RunAsync("Listando objetos inválidos", async (_, ct) =>
                objects = await Task.Run(() => Services.Repository.GetInvalidAsync(owner, type, name, ct), ct)))
        {
            ShowObjects(objects, "Nenhum objeto inválido.");
        }
    }

    private void ShowObjects(IReadOnlyList<DatabaseObject> objects, string emptyMessage)
    {
        Objects.Reset(objects.Select(o => new DatabaseObjectItem(o)));
        if (objects.Count == 0)
        {
            ShowInfo(emptyMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RecompileInvalidAsync()
    {
        if (!await Host.AskAsync("Recompilar inválidos", "Recompilar todos os objetos inválidos do banco?"))
        {
            return;
        }

        RecompileResult? result = null;
        await RunAsync("Recompilando objetos inválidos", async (progress, ct) =>
            result = await Task.Run(() => _recompiler.RecompileAsync(progress, ct), ct));

        if (result is null)
        {
            return;
        }

        if (result.AnyRecompiled && await AskAsync("A quantidade de objetos inválidos mudou. Deseja atualizar a lista de objetos inválidos?"))
        {
            await ListInvalidObjectsAsync();
        }

        if (await AskAsync("Deseja visualizar o relatório de compilações?"))
        {
            await OpenInEditorAsync(result.Report, "RelatorioRecompilacao.txt");
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task BrowseFolderAsync() => await SelectFolderAsync();

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task OpenDdlAsync(DatabaseObjectItem? item) =>
        item is null ? Task.CompletedTask : ExtractSingleAsync(item.QualifiedName, toClipboard: false);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CopyDdlAsync(DatabaseObjectItem? item) =>
        item is null ? Task.CompletedTask : ExtractSingleAsync(item.QualifiedName, toClipboard: true);

    [RelayCommand]
    private async Task ShowErrorMessageAsync(DatabaseObjectItem? item)
    {
        if (item is { HasError: true })
        {
            await ShowMessageAsync($"Erros de {item.QualifiedName}", item.Object.ErrorMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExtractAsync()
    {
        var names = GetNamesToExtract();
        if (names is null)
        {
            return;
        }

        string? folder = null;
        if (Destination == ExtractionDestination.Files)
        {
            folder = OutputFolder.Trim();
            if (folder.Length == 0 || !Directory.Exists(folder))
            {
                folder = await SelectFolderAsync();
                if (folder is null)
                {
                    return;
                }
            }

            _settings.DefaultOutputFolder = folder;
        }

        // O modo git é confirmado na pasta escolhida agora (a verificação da tela pode estar desatualizada).
        var gitMode = false;
        if (folder is not null && UseGitMode)
        {
            try
            {
                gitMode = await Task.Run(() => FindRepositoryAsync(folder, CancellationToken.None)) is not null;
            }
            catch (Exception)
            {
                gitMode = false;
            }

            if (!gitMode)
            {
                ShowWarning("A pasta não está num repositório git (ou o git não foi encontrado): extração sem o modo de pasta versionada.");
            }
        }

        var destination = Destination;
        var options = ExtractionOptions with { VersionControlled = gitMode };
        var started = DateTime.Now;

        // Resultados por owner, para o relatório da pasta versionada (só nomes, sem o texto da DDL).
        var byOwner = names
            .Select(OwnerOf)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(o => o, _ => new OwnerResults(), StringComparer.OrdinalIgnoreCase);
        var otherErrors = new List<string>();

        // No destino Arquivos cada objeto é gravado assim que é extraído: só ficam na memória os contadores e os
        // erros. Editor e área de transferência precisam do texto de todos para juntar no fim.
        var combined = new List<DdlExtractionResult>();
        var failures = new List<string>();
        var saved = 0;
        async Task HandleAsync(DdlExtractionResult result, CancellationToken ct)
        {
            var owner = byOwner.GetValueOrDefault(OwnerOf(result.QualifiedName));
            void Fail(string message)
            {
                failures.Add(message);
                (owner?.Errors ?? otherErrors).Add(message);
            }

            if (!result.Succeeded)
            {
                Fail($"{result.QualifiedName}: {result.Error}");
            }
            else if (folder is null)
            {
                combined.Add(result);
            }
            else
            {
                try
                {
                    var written = await _output.SaveAsync(folder, result, ct);
                    saved++;
                    (written ? owner?.Written : owner?.Unchanged)?.Add(new DdlReportItem(result.QualifiedName, result.ObjectType));
                }
                catch (Exception ex) when (DdlOutputService.IsWriteError(ex))
                {
                    Fail($"{result.QualifiedName}: erro ao gravar o arquivo: {ex.Message}");
                }
            }
        }

        var completed = await RunAsync("Extraindo DDL", (progress, ct) =>
            Task.Run(() => _extractor.ExtractManyAsync(names, options, HandleAsync, progress, ct), ct));

        try
        {
            if (!completed)
            {
                if (folder is not null && saved > 0)
                {
                    ShowInterrupted($"Extração interrompida: {saved} objeto(s) já salvo(s) em {folder}.");
                    _output.OpenFolder(folder);
                }

                return;
            }

            var reportMessage = gitMode && folder is not null
                ? await CompleteVersionedExtractionAsync(folder, options, started, byOwner, otherErrors)
                : null;
            if (reportMessage is not null)
            {
                ApplyLastExtractionFilter();
            }

            var succeeded = folder is null ? combined.Count : saved;
            if (combined.Count > 0)
            {
                if (destination == ExtractionDestination.Clipboard)
                {
                    Clipboard.SetText(DdlOutputService.Combine(combined));
                }
                else
                {
                    var fileName = combined.Count == 1 ? combined[0].FileName : $"DDL_{DateTime.Now:yyyyMMdd_HHmmss}.sql";
                    await _output.OpenInEditorAsync(DdlOutputService.Combine(combined), fileName);
                }
            }

            var summary = destination == ExtractionDestination.Clipboard
                ? $"DDL de {succeeded} objeto(s) copiada para a área de transferência."
                : gitMode
                    ? $"Extraídos {succeeded} objeto(s): {byOwner.Values.Sum(o => o.Written.Count)} gravado(s), " +
                      $"{byOwner.Values.Sum(o => o.Unchanged.Count)} sem alteração."
                    : $"Extraídos {succeeded} objeto(s)!";
            if (reportMessage is not null)
            {
                summary += "\n" + reportMessage.Text;
            }

            if (failures.Count > 0)
            {
                if (reportMessage is not null)
                {
                    ShowWarning(summary);
                }

                if (await AskAsync($"{summary}\n{failures.Count} objeto(s) com erro. Deseja ver as mensagens de erro?"))
                {
                    await _output.OpenInEditorAsync(string.Join("\r\n", failures), "ErrosExtracaoDDL.txt");
                }
            }
            else if (reportMessage is { IsWarning: true })
            {
                ShowWarning(summary);
            }
            else if (destination != ExtractionDestination.Editor)
            {
                ShowSuccess(summary);
            }

            if (folder is not null && saved > 0)
            {
                _output.OpenFolder(folder);
            }
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private sealed record ReportMessage(string Text, bool IsWarning);

    // Pasta versionada: procura os arquivos de objetos removidos do banco nos owners extraídos, pergunta se apaga
    // e grava os relatórios. Retorna a mensagem para a tela.
    private async Task<ReportMessage> CompleteVersionedExtractionAsync(string folder, DdlExtractionOptions options, DateTime started,
        Dictionary<string, OwnerResults> byOwner, List<string> otherErrors)
    {
        var removedByOwner = new Dictionary<string, IReadOnlyList<DdlRemovedFile>>(StringComparer.OrdinalIgnoreCase);
        var owners = byOwner.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList();
        var checkedRemoved = await RunAsync("Verificando objetos removidos do banco", (progress, ct) => Task.Run(async () =>
        {
            for (var i = 0; i < owners.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                progress.Report(new ProgressInfo(i + 1, owners.Count, $"Verificando objetos removidos do owner {owners[i]}"));
                var existing = await Services.Repository.SearchAsync(owners[i], null, null, compiledAfter: null, ct);
                removedByOwner[owners[i]] = _output.FindRemovedFiles(folder, owners[i], existing);
            }
        }, ct));

        var warning = !checkedRemoved;
        if (!checkedRemoved)
        {
            otherErrors.Add("Objetos removidos do banco não verificados" +
                            (IsNoticeOpen && NoticeKind == NoticeKind.Error ? $": {NoticeMessage}" : " (operação cancelada)."));
            removedByOwner.Clear();
        }

        var deletedByOwner = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var removed = removedByOwner.Values.SelectMany(r => r).ToList();
        if (removed.Count > 0)
        {
            var ownersText = string.Join(", ", removedByOwner.Where(r => r.Value.Count > 0).Select(r => r.Key));
            if (await AskWithCopyAsync(
                    $"{removed.Count} objeto(s) de {ownersText} têm arquivo em {folder}, mas não existem mais no banco " +
                    $"(ou o usuário conectado não tem acesso a eles):\n\n{ListItems([.. removed.Select(r => r.DisplayText)])}\n\n" +
                    "Deseja apagar os arquivos?",
                    string.Join("\r\n", removed.Select(r => $"{r.DisplayText}\t{r.RelativePath}"))))
            {
                foreach (var (owner, files) in removedByOwner.Where(r => r.Value.Count > 0))
                {
                    try
                    {
                        deletedByOwner[owner] = _output.DeleteFiles(folder, files);
                    }
                    catch (Exception ex)
                    {
                        otherErrors.Add($"Erro ao apagar os arquivos removidos do owner {owner}: {ex.Message}");
                        warning = true;
                    }
                }
            }
        }

        var report = new DdlExtractionReport(
            started,
            DateTime.Now,
            Session.Current?.DisplayName ?? "",
            ServerInfo,
            folder,
            options,
            [.. owners.Select(o => new DdlOwnerReport(
                o,
                byOwner[o].Written,
                byOwner[o].Unchanged,
                byOwner[o].Errors,
                checkedRemoved ? removedByOwner[o] : null,
                deletedByOwner.GetValueOrDefault(o)))],
            otherErrors);

        try
        {
            var paths = await Task.Run(() => _reportWriter.Write(report));
            var deleted = deletedByOwner.Values.Sum();
            var removedText = removed.Count == 0 ? "" :
                deleted > 0 ? $" {deleted} arquivo(s) de objetos removidos do banco apagado(s)." :
                $" {removed.Count} arquivo(s) de objetos removidos do banco mantido(s).";
            return new ReportMessage(
                $"Relatórios salvos em {folder}: {Path.GetFileName(paths.Summary)} (resumo) e {Path.GetFileName(paths.Details)}.{removedText}",
                warning);
        }
        catch (Exception ex)
        {
            return new ReportMessage($"O relatório da extração não foi salvo: {ex.Message}", IsWarning: true);
        }
    }

    private static string OwnerOf(string qualifiedName) =>
        qualifiedName.Replace("\"", "").Split('.')[0].Trim().ToUpperInvariant();

    private static string ListItems(IReadOnlyList<string> items)
    {
        var text = string.Join("\n", items.Take(MaxListedItems).Select(i => "• " + i));
        return items.Count > MaxListedItems ? $"{text}\n... e mais {items.Count - MaxListedItems}" : text;
    }

    private IReadOnlyList<string>? GetNamesToExtract()
    {
        if (Source == ExtractionSource.Manual)
        {
            var lines = ManualList.ReplaceLineEndings("\n").Split('\n')
                .Select(l => l.Trim().ToUpperInvariant())
                .Where(l => l.Length > 0)
                .Distinct()
                .ToList();

            if (lines.Count == 0)
            {
                ShowError("Nenhum objeto informado na lista.");
                return null;
            }

            var invalid = lines.Where(l => l.Split('.', StringSplitOptions.RemoveEmptyEntries).Length != 2 || l.Any(char.IsWhiteSpace)).ToList();
            if (invalid.Count > 0)
            {
                ShowError($"Lista de objetos inválida. Use OWNER.NOME, um por linha:\n{string.Join("\n", invalid.Take(10))}");
                return null;
            }

            return lines;
        }

        var items = Source == ExtractionSource.All ? Objects.Items.ToList() : Objects.CheckedItems;
        var names = items.Select(i => i.QualifiedName).Distinct().ToList();
        if (names.Count == 0)
        {
            ShowError(Source == ExtractionSource.All ? "A lista está vazia." : "Nenhum objeto marcado.");
            return null;
        }

        return names;
    }

    private async Task ExtractSingleAsync(string qualifiedName, bool toClipboard)
    {
        var options = ExtractionOptions;
        DdlExtractionResult? result = null;
        await RunAsync($"Extraindo DDL do objeto {qualifiedName}", async (_, ct) =>
            result = await Task.Run(() => _extractor.ExtractAsync(qualifiedName, options, ct), ct));

        if (result is null)
        {
            return;
        }

        if (!result.Succeeded)
        {
            ShowError(result.Error ?? "DDL não encontrada.");
        }
        else if (toClipboard)
        {
            Clipboard.SetText(result.Source);
            ShowInfo($"DDL do objeto {qualifiedName} na área de transferência.");
        }
        else
        {
            await OpenInEditorAsync(result.Source, result.FileName);
        }
    }

    private async Task OpenInEditorAsync(string text, string fileName)
    {
        try
        {
            await _output.OpenInEditorAsync(text, fileName);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private async Task<string?> SelectFolderAsync()
    {
        var initial = Directory.Exists(OutputFolder) ? OutputFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var folder = await Host.PickFolderAsync("Pasta onde os arquivos de DDL serão gravados", initial);
        if (folder is null)
        {
            return null;
        }

        OutputFolder = folder;
        _settings.DefaultOutputFolder = folder;
        return folder;
    }
}
