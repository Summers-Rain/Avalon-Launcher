using System.IO;
using System.Security.Cryptography;

namespace Avalon.Launcher;

public class FileVerificationService
{
    private static readonly HashSet<string> ProtectedClientFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        Path.Combine("Avalon", "client-config.json"),
        Path.Combine("Avalon", "deployed-state.json"),
        Path.Combine("Avalon", "admin.key")
    };

    private static readonly string[] ProtectedClientFolders =
    [
        Path.Combine("Avalon", "vanilla-backup"),
        Path.Combine("Avalon", "MultiplayerSaves"),
        Path.Combine("Avalon", "SinglePlayerSavesBackup")
    ];

    public async Task<bool> VerifyFileAsync(
        string filePath,
        string expectedHash)
    {
        if (!File.Exists(filePath))
            return false;

        await using var stream = File.OpenRead(filePath);

        var hash = await SHA256.HashDataAsync(stream);

        var actualHash = Convert.ToHexString(hash).ToLowerInvariant();

        return string.Equals(
            actualHash,
            expectedHash,
            StringComparison.OrdinalIgnoreCase);
    }

    public async Task<List<ManifestFile>> GetFilesNeedingUpdateAsync(
        ModpackManifest manifest,
        string installDirectory,
        IProgress<(int current, int total, string filePath)>? progress = null)
    {
        var filesNeedingUpdate = new List<ManifestFile>();
        var root = Path.GetFullPath(installDirectory);
        int total = manifest.Files.Count;

        for (int i = 0; i < total; i++)
        {
            var file = manifest.Files[i];
            progress?.Report((i + 1, total, file.Path));

            var localPath = Path.GetFullPath(
                Path.Combine(root, file.Path));

            var relativePath = Path.GetRelativePath(
                root,
                localPath);

            if (Path.IsPathRooted(relativePath) ||
                relativePath == ".." ||
                relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Invalid manifest path: {file.Path}");
            }

            var info = new FileInfo(localPath);
            if (!info.Exists || info.Length != file.Size)
            {
                filesNeedingUpdate.Add(file);
                continue;
            }

            if (!await VerifyFileAsync(localPath, file.Sha256))
            {
                filesNeedingUpdate.Add(file);
            }
        }

        return filesNeedingUpdate;
    }

    public int CountStaleFiles(
        ModpackManifest manifest,
        string installDirectory)
    {
        var root = Path.GetFullPath(installDirectory);
        if (!Directory.Exists(root))
            return 0;

        var expectedPaths = new HashSet<string>(
            manifest.Files.Select(f => f.Path.Replace('/', Path.DirectorySeparatorChar)),
            StringComparer.OrdinalIgnoreCase);

        int staleCount = 0;

        foreach (var localFile in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, localFile);

            if (IsProtectedClientPath(rel))
                continue;

            if (!expectedPaths.Contains(rel))
                staleCount++;
        }

        return staleCount;
    }

    public int RemoveStaleFiles(
        ModpackManifest manifest,
        string installDirectory)
    {
        var root = Path.GetFullPath(installDirectory);
        if (!Directory.Exists(root))
            return 0;

        var expectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            var normalized = file.Path.Replace('/', Path.DirectorySeparatorChar);
            expectedPaths.Add(normalized);
        }

        int removedCount = 0;

        foreach (var localFile in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(root, localFile);

            if (IsProtectedClientPath(relativePath))
                continue;

            if (!expectedPaths.Contains(relativePath))
            {
                try
                {
                    File.Delete(localFile);
                    removedCount++;
                }
                catch
                {
                }
            }
        }

        var directories = Directory
            .EnumerateDirectories(root, "*", SearchOption.AllDirectories)
            .OrderByDescending(d => d.Length);

        foreach (var dir in directories)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir);
                }
            }
            catch
            {
            }
        }

        return removedCount;
    }

    private static bool IsProtectedClientPath(string relativePath)
    {
        if (ProtectedClientFiles.Contains(relativePath))
            return true;

        return ProtectedClientFolders.Any(folder =>
            relativePath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }
}
