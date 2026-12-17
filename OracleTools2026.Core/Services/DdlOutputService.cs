using OracleTools2026.Data;
using OracleTools2026.Models;
using System.Diagnostics;
using System.Text;

namespace OracleTools2026.Services;

public sealed class DdlOutputService
{
    private static readonly Encoding FileEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public const string UserScriptsFolder = "USUARIOS";

    // Retorna false quando o arquivo já tinha o mesmo conteúdo: não é regravado, para não mexer na data de
    // alteração (e o git não vê mudança).
    public async Task<bool> SaveAsync(string folder, DdlExtractionResult result, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(folder, result.Owner, TypeFolder(result.ObjectType), result.FileName);
        var bytes = FileEncoding.GetBytes(result.Source);
        if (File.Exists(path) && (await File.ReadAllBytesAsync(path, cancellationToken)).AsSpan().SequenceEqual(bytes))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return true;
    }

    private static string TypeFolder(string objectType) => objectType.Replace(' ', '_');

    // Arquivos em <pasta>\OWNER\<TIPO>\ que não correspondem a nenhum dos objetos existentes do owner. Só olha as
    // pastas dos tipos extraídos pela ferramenta e os arquivos no formato OWNER.NOME.ext do tipo; o resto da
    // pasta (outros arquivos do repositório) é ignorado. Um objeto que mudou de tipo deixa o arquivo antigo aqui.
    public IReadOnlyList<DdlRemovedFile> FindRemovedFiles(string folder, string owner, IEnumerable<DatabaseObject> existing)
    {
        var ownerFolder = Path.Combine(folder, owner);
        if (!Directory.Exists(ownerFolder))
        {
            return [];
        }

        var existingFiles = existing
            .Select(o => Path.Combine(TypeFolder(o.Type), o.FileName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removed = new List<DdlRemovedFile>();
        foreach (var type in DatabaseObjectRepository.SupportedTypes)
        {
            var typeFolder = Path.Combine(ownerFolder, TypeFolder(type));
            if (!Directory.Exists(typeFolder))
            {
                continue;
            }

            var prefix = owner + ".";
            var extension = Path.GetExtension(DatabaseObject.BuildFileName(owner, "X", type));
            foreach (var path in Directory.EnumerateFiles(typeFolder))
            {
                var fileName = Path.GetFileName(path);
                if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    !fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
                    fileName.Length <= prefix.Length + extension.Length ||
                    existingFiles.Contains(Path.Combine(TypeFolder(type), fileName)))
                {
                    continue;
                }

                var name = fileName[prefix.Length..^extension.Length];
                removed.Add(new DdlRemovedFile(path, Path.GetRelativePath(folder, path), owner, name.ToUpperInvariant(), type));
            }
        }

        return [.. removed.OrderBy(r => r.RelativePath, StringComparer.OrdinalIgnoreCase)];
    }

    // Apaga os arquivos e as pastas que ficaram vazias (tipo e owner), sem tocar na pasta escolhida.
    public int DeleteFiles(string folder, IReadOnlyList<DdlRemovedFile> files)
    {
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        var deleted = 0;
        foreach (var file in files)
        {
            if (File.Exists(file.Path))
            {
                File.Delete(file.Path);
                deleted++;
            }
        }

        foreach (var directory in files
                     .Select(f => Path.GetDirectoryName(Path.GetFullPath(f.Path)))
                     .OfType<string>()
                     .SelectMany(d => new[] { d, Path.GetDirectoryName(d) })
                     .OfType<string>()
                     .Where(d => d.Length > root.Length && d.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderByDescending(d => d.Length))
        {
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }

        return deleted;
    }

    // Scripts de usuários vão para a subpasta USUARIOS, como no original.
    public async Task SaveUserScriptAsync(string folder, UserScriptResult result, CancellationToken cancellationToken = default)
    {
        var targetFolder = Path.Combine(folder, UserScriptsFolder);
        Directory.CreateDirectory(targetFolder);
        await File.WriteAllTextAsync(Path.Combine(targetFolder, FileNames.ToSafeFileName(result.FileName)), result.Script, FileEncoding, cancellationToken);
    }

    // Erros de disco ao gravar um item: viram erro só daquele item, e a extração continua.
    public static bool IsWriteError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException;


    public async Task OpenInEditorAsync(string text, string fileName, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(Path.GetTempPath(), FileNames.ToSafeFileName(fileName));
        await File.WriteAllTextAsync(path, text, FileEncoding, cancellationToken);
        OpenWithShell(path);
    }

    public void OpenFolder(string folder) => OpenWithShell(folder);

    public static string Combine(IEnumerable<DdlExtractionResult> results) =>
        string.Join("\r\n\r\n", results.Where(r => r.Succeeded).Select(r => r.Source));

    public static string Combine(IEnumerable<UserScriptResult> results) =>
        string.Join("\r\n\r\n", results.Where(r => r.Succeeded).Select(r => r.Script));

    private static void OpenWithShell(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}
