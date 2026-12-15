using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace Avalon.Launcher;

public class DownloadService
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri(LauncherSettings.DistributionServer),
        Timeout = TimeSpan.FromMinutes(30)
    };

    public async Task DownloadFileAsync(
        ManifestFile file,
        string installDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(installDirectory);
        var destination = GetSafeDestination(root, file.Path);

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        var temporaryPath = destination + ".avalon-download";

        try
        {
            var escapedPath = string.Join("/", file.Path
                .Replace('\\', '/')
                .Split('/')
                .Select(Uri.EscapeDataString));

            using var response = await Http.GetAsync(
                $"api/files/{escapedPath}",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            await using var source = await response.Content.ReadAsStreamAsync(
                cancellationToken);

            await using (var target = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int bytesRead;

                while ((bytesRead = await source.ReadAsync(
                    buffer.AsMemory(0, buffer.Length),
                    cancellationToken)) > 0)
                {
                    await target.WriteAsync(
                        buffer.AsMemory(0, bytesRead),
                        cancellationToken);

                    downloaded += bytesRead;

                    if (file.Size > 0)
                    {
                        progress?.Report(
                            Math.Min(100.0, downloaded * 100.0 / file.Size));
                    }
                }

                await target.FlushAsync(cancellationToken);

                if (downloaded != file.Size)
                {
                    throw new InvalidDataException(
                        $"File size mismatch: {file.Path}");
                }
            }

            string actualHash;
            await using (var verifyStream = File.OpenRead(temporaryPath))
            {
                var hash = await SHA256.HashDataAsync(
                    verifyStream,
                    cancellationToken);

                actualHash = Convert.ToHexString(hash).ToLowerInvariant();
            }

            if (!string.Equals(
                actualHash,
                file.Sha256,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"SHA-256 verification failed: {file.Path}");
            }

            File.Move(temporaryPath, destination, overwrite: true);
            progress?.Report(100);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static string GetSafeDestination(
        string root,
        string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            Path.IsPathRooted(relativePath))
        {
            throw new InvalidDataException("Invalid manifest file path.");
        }

        var destination = Path.GetFullPath(
            Path.Combine(root, relativePath));

        var relative = Path.GetRelativePath(root, destination);

        if (relative == ".." ||
            relative.StartsWith(
                ".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
        {
            throw new InvalidDataException("Manifest path escapes install directory.");
        }

        return destination;
    }
}
