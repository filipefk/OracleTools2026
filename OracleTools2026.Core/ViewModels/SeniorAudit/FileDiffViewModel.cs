using CommunityToolkit.Mvvm.ComponentModel;
using OracleTools2026.Formatting;
using OracleTools2026.Models.Git;
using OracleTools2026.Presentation;
using OracleTools2026.Services;
using System.Collections.ObjectModel;

namespace OracleTools2026.ViewModels.SeniorAudit;

// Diferença de um commit (ou das pendências, com commit nulo), arquivo por arquivo: a versão anterior e a nova
// vêm do "git show <rev>:<arquivo>" (ou do disco, nas pendências) e vão para o visualizador lado a lado.
public sealed partial class FileDiffViewModel(GitClient git, Action<string> showError, long maxFileLength) : ObservableObject
{
    private readonly LatestOperation _load = new();
    private GitRepositoryInfo? _repository;
    private string _folder = "";
    private GitCommit? _commit;
    private bool _filling;

    public ObservableCollection<FileDiffItem> Files { get; } = [];

    public bool HasFiles => Files.Count > 0;

    public string FilesCountText => Files.Count == 1 ? "1 arquivo alterado" : $"{Files.Count} arquivos alterados";

    [ObservableProperty]
    public partial FileDiffItem? SelectedFile { get; set; }

    [ObservableProperty]
    public partial CodeDocument? Document { get; private set; }

    public void Show(GitRepositoryInfo repository, string folder, GitCommit? commit, IReadOnlyList<GitFileChange> files)
    {
        _repository = repository;
        _folder = folder;
        _commit = commit;
        FillFiles(SeniorAuditTexts.HistoryLast(files).Select(f => new FileDiffItem(f)));
        SelectedFile = Files.FirstOrDefault();
        if (SelectedFile is null)
        {
            Document = null;
        }
    }

    // Conteúdo que não é uma diferença do Git (ex.: os arquivos de um commit em lote): só o texto.
    public void ShowText(string fileName, string text)
    {
        _load.Cancel();
        _repository = null;
        _commit = null;
        FillFiles([]);
        SelectedFile = null;
        Document = new CodeDocument(fileName, text);
    }

    public void Clear()
    {
        _load.Cancel();
        _repository = null;
        _commit = null;
        FillFiles([]);
        SelectedFile = null;
        Document = null;
    }

    partial void OnSelectedFileChanged(FileDiffItem? value)
    {
        if (!_filling)
        {
            _ = _load.RunAsync(ct => LoadAsync(value, ct), showError);
        }
    }

    private void FillFiles(IEnumerable<FileDiffItem> items)
    {
        _filling = true;
        try
        {
            Files.Clear();
            foreach (var item in items)
            {
                Files.Add(item);
            }
        }
        finally
        {
            _filling = false;
        }

        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(FilesCountText));
    }

    private async Task LoadAsync(FileDiffItem? item, CancellationToken ct)
    {
        if (item is null || _repository is not { } repository)
        {
            Document = null;
            return;
        }

        var change = item.Change;
        var commit = _commit;
        var folder = _folder;
        // Nulo: arquivo grande demais para mostrar.
        var (original, modified) = await Task.Run(async () =>
        {
            var before = change.IsAdded
                ? ""
                : Limit(await git.GetFileAtRevisionAsync(repository, commit is null ? "HEAD" : commit.Sha + "^", change.Path, ct));
            var after = change.IsDeleted ? ""
                : commit is not null ? Limit(await git.GetFileAtRevisionAsync(repository, commit.Sha, change.Path, ct))
                : await ReadDiskFileAsync(Path.Combine(folder, change.Path), ct);
            return (before, after);
        }, ct);

        Document = original is null || modified is null
            ? new CodeDocument("", $"O arquivo {change.Path} tem mais de {DisplayFormat.Bytes(maxFileLength)}: " +
                                   "grande demais para mostrar a diferença aqui.")
            : new CodeDocument(change.Path, modified.ReplaceLineEndings("\n"), original.ReplaceLineEndings("\n"));
    }

    private string? Limit(string text) => text.Length > maxFileLength ? null : text;

    private async Task<string?> ReadDiskFileAsync(string path, CancellationToken ct) =>
        !File.Exists(path) ? ""
        : new FileInfo(path).Length > maxFileLength ? null
        : await File.ReadAllTextAsync(path, ct);
}
