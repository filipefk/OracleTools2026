using OracleTools2026.Models.Git;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace OracleTools2026.Services;

// Leitura de um repositório Git pelo git.exe instalado (PATH). Só comandos de consulta: nada é gravado no
// repositório (GIT_OPTIONAL_LOCKS=0 evita até a atualização do índice pelo "git status"). Os argumentos
// vão separados (ArgumentList), sem montar linha de comando, e nunca são gravados no log.
public sealed class GitClient
{
    private const char FieldSeparator = '\x1f';
    private const char RecordSeparator = '\x1e';
    private const string LogFormat = "--format=%x1e%H%x1f%aI%x1f%an%x1f%s";
    private const string NotFoundMessage = "O git não foi encontrado. Instale o Git for Windows e deixe o git.exe no PATH.";

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private static readonly string[] GlobalArguments =
    [
        "--no-pager",
        "-c", "core.quotepath=off",
        "-c", "color.ui=never",
        "-c", "i18n.logOutputEncoding=UTF-8",
        "-c", "core.fsmonitor=false"
    ];

    public async Task<GitRepositoryInfo> GetRepositoryInfoAsync(string folder, CancellationToken cancellationToken)
    {
        var topLevel = (await RunAsync(folder, ["rev-parse", "--show-toplevel"], cancellationToken)).Trim();
        var prefix = (await RunAsync(folder, ["rev-parse", "--show-prefix"], cancellationToken)).Trim();

        // Repositório sem commits: não há HEAD.
        var branch = "";
        GitCommit? head = null;
        try
        {
            branch = (await RunAsync(folder, ["rev-parse", "--abbrev-ref", "HEAD"], cancellationToken)).Trim();
            head = ParseLog(await RunAsync(folder, ["log", "-1", LogFormat], cancellationToken), _ => null).FirstOrDefault();
        }
        catch (GitException)
        {
        }

        return new GitRepositoryInfo(folder, topLevel, prefix, branch, head);
    }

    // Commits que alteraram a pasta aberta (ou só os pathspecs informados), do mais novo para o mais antigo,
    // com os arquivos alterados em cada um. Renomeações aparecem como remoção + inclusão.
    public async Task<IReadOnlyList<GitCommit>> GetLogAsync(GitRepositoryInfo repository, IReadOnlyList<string> pathSpecs,
        int? maxCount, CancellationToken cancellationToken)
    {
        List<string> arguments = ["log", "--no-renames", "--name-status", LogFormat];
        if (maxCount is { } max)
        {
            arguments.Add("--max-count=" + max.ToString(CultureInfo.InvariantCulture));
        }

        arguments.Add("--");
        arguments.AddRange(Specs(pathSpecs));
        return ParseLog(await RunAsync(repository.Folder, arguments, cancellationToken), repository.ToFolderPath);
    }

    // Alterações ainda não commitadas na pasta aberta (inclusive arquivos novos não rastreados).
    public async Task<IReadOnlyList<GitFileChange>> GetStatusAsync(GitRepositoryInfo repository, CancellationToken cancellationToken)
    {
        var output = await RunAsync(repository.Folder,
            ["status", "--porcelain=v1", "-z", "--no-renames", "--untracked-files=all", "--", "."], cancellationToken);

        var changes = new List<GitFileChange>();
        foreach (var entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (entry.Length < 4 || repository.ToFolderPath(entry[3..]) is not { } path)
            {
                continue;
            }

            var code = entry[..2];
            var status = code == "??" ? "?" : code[1] != ' ' ? code[1].ToString() : code[0].ToString();
            changes.Add(new GitFileChange(status, path));
        }

        return changes;
    }

    public Task<string> GetCommitDiffAsync(GitRepositoryInfo repository, string sha, IReadOnlyList<string> pathSpecs,
        CancellationToken cancellationToken) =>
        RunAsync(repository.Folder,
            ["show", "--no-renames", "--no-ext-diff", "--no-textconv", "--format=", sha, "--", .. Specs(pathSpecs)],
            cancellationToken);

    // Diferença entre o último commit e os arquivos da pasta (alterações já indexadas ou não).
    public Task<string> GetPendingDiffAsync(GitRepositoryInfo repository, IReadOnlyList<string> pathSpecs,
        CancellationToken cancellationToken) =>
        RunAsync(repository.Folder,
            ["diff", "--no-renames", "--no-ext-diff", "--no-textconv", "HEAD", "--", .. Specs(pathSpecs)],
            cancellationToken);

    public static string LiteralPathSpec(string path) => ":(literal)" + path;

    private static IEnumerable<string> Specs(IReadOnlyList<string> pathSpecs) => pathSpecs.Count > 0 ? pathSpecs : ["."];

    private static List<GitCommit> ParseLog(string output, Func<string, string?> toFolderPath)
    {
        var commits = new List<GitCommit>();
        foreach (var record in output.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = record.Split('\n');
            var fields = lines[0].TrimEnd('\r').Split(FieldSeparator);
            if (fields.Length < 4 ||
                !DateTimeOffset.TryParse(fields[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            var files = new List<GitFileChange>();
            foreach (var line in lines.Skip(1).Select(l => l.TrimEnd('\r')))
            {
                var tab = line.IndexOf('\t');
                if (tab > 0 && toFolderPath(Unquote(line[(tab + 1)..])) is { } path)
                {
                    files.Add(new GitFileChange(line[..1], path));
                }
            }

            commits.Add(new GitCommit(fields[0], date.LocalDateTime, fields[2], string.Join(FieldSeparator, fields.Skip(3)), files));
        }

        return commits;
    }

    // Caminhos com caracteres de controle, aspas ou barra invertida vêm entre aspas, no estilo C.
    private static string Unquote(string path)
    {
        if (path.Length < 2 || path[0] != '"' || path[^1] != '"')
        {
            return path;
        }

        var bytes = new List<byte>(path.Length);
        for (var i = 1; i < path.Length - 1; i++)
        {
            var c = path[i];
            if (c != '\\' || i + 1 >= path.Length - 1)
            {
                bytes.AddRange(Utf8.GetBytes(c.ToString()));
                continue;
            }

            var next = path[++i];
            if (next is >= '0' and <= '7' && i + 2 < path.Length - 1)
            {
                bytes.Add(Convert.ToByte(path.Substring(i, 3), 8));
                i += 2;
                continue;
            }

            bytes.AddRange(Utf8.GetBytes(next switch
            {
                'n' => "\n",
                't' => "\t",
                'r' => "\r",
                'a' => "\a",
                'b' => "\b",
                'f' => "\f",
                'v' => "\v",
                _ => next.ToString()
            }));
        }

        return Utf8.GetString(bytes.ToArray());
    }

    private static async Task<string> RunAsync(string folder, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8
        };

        foreach (var argument in GlobalArguments.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new GitException(NotFoundMessage);
        }
        catch (Win32Exception)
        {
            throw new GitException(NotFoundMessage);
        }

        using (process)
        {
            using var registration = cancellationToken.Register(() =>
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }
                catch (Win32Exception)
                {
                }
            });

            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
            await process.WaitForExitAsync(CancellationToken.None);
            var text = await output;
            var message = (await error).Trim();
            cancellationToken.ThrowIfCancellationRequested();

            if (process.ExitCode != 0)
            {
                throw new GitException(message.Length > 0 ? message : $"O git terminou com o código {process.ExitCode}.");
            }

            return text;
        }
    }
}
