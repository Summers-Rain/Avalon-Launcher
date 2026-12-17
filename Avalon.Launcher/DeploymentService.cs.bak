using System.Text.RegularExpressions;
using System.Windows;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Net.Http;
using System.Net.Http.Json;


namespace Avalon.Launcher;

public class DeploymentService
{
    private static string StateFilePath => Path.Combine(LauncherSettings.AvalonDirectory, "deployed-state.json");

    private static string BackupRootDirectory => Path.Combine(LauncherSettings.AvalonDirectory, "vanilla-backup");

    private static readonly string SkyrimAppDataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Skyrim Special Edition");

    [DllImport("Kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(
        string lpFileName,
        string lpExistingFileName,
        IntPtr lpSecurityAttributes);

    public async Task<string> DeployAsync(string skyrimDirectory)
    {
        StopResidualProcesses();
        await CleanupAsync();

        Directory.CreateDirectory(LauncherSettings.AvalonDirectory);
        Directory.CreateDirectory(BackupRootDirectory);

        var state = new DeploymentState
        {
            SkyrimDirectory = skyrimDirectory
        };

        var skyrimDataDir = Path.Combine(skyrimDirectory, "Data");
        Directory.CreateDirectory(skyrimDataDir);

        var rootSourceDir = Path.Combine(LauncherSettings.InstallDirectory, "Root");
        if (Directory.Exists(rootSourceDir))
        {
            DeployFolderTree(rootSourceDir, skyrimDirectory, skyrimDirectory, state);
        }

        var deployedPlugins = new List<string>();

        if (Directory.Exists(LauncherSettings.ModsDirectory))
        {
            var modFolders = Directory
                .GetDirectories(LauncherSettings.ModsDirectory)
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);

            foreach (var modFolder in modFolders)
            {
                DeployFolderTree(modFolder, skyrimDataDir, skyrimDirectory, state, deployedPlugins);
            }
        }

        ApplyLoadOrder(state, deployedPlugins);
        IsolateMultiplayerSaves(state);
        await EnforceConsolePolicyAsync(state);
        SaveState(state);

        return Path.Combine(skyrimDataDir, "SkyrimTogetherReborn", "SkyrimTogether.exe");
    }

    public async Task WaitForGameExitAndCleanupAsync(Process launcherProcess)
    {
        await launcherProcess.WaitForExitAsync();

        await Task.Delay(2000);

        while (Process.GetProcessesByName("SkyrimSE").Length > 0 ||
               Process.GetProcessesByName("SkyrimTogether").Length > 0)
        {
            await Task.Delay(1500);
        }

        StopResidualProcesses();
        await Task.Delay(500);
        await CleanupAsync();
    }

    public Task CleanupAsync()
    {
        if (!File.Exists(StateFilePath))
            return Task.CompletedTask;

        StopResidualProcesses();

        DeploymentState? state;
        try
        {
            state = JsonSerializer.Deserialize<DeploymentState>(
                File.ReadAllText(StateFilePath));
        }
        catch
        {
            File.Delete(StateFilePath);
            return Task.CompletedTask;
        }

        if (state is null)
        {
            File.Delete(StateFilePath);
            return Task.CompletedTask;
        }

        foreach (var deployedPath in state.DeployedFiles)
        {
            try
            {
                if (File.Exists(deployedPath))
                    File.Delete(deployedPath);
            }
            catch
            {
            }
        }

        foreach (var entry in state.BackedUpFiles)
        {
            try
            {
                if (File.Exists(entry.BackupPath))
                {
                    MoveFileCrossVolume(entry.BackupPath, entry.OriginalPath);
                }
            }
            catch
            {
            }
        }

        foreach (var dir in state.CreatedDirectories.OrderByDescending(d => d.Length))
        {
            try
            {
                if (Directory.Exists(dir) &&
                    !Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir);
                }
            }
            catch
            {
            }
        }

        try
        {
            if (state.SavesIsolated)
                RestoreMultiplayerSaves();

            if (Directory.Exists(BackupRootDirectory))
                Directory.Delete(BackupRootDirectory, recursive: true);

            if (File.Exists(StateFilePath))
                File.Delete(StateFilePath);
        }
        catch
        {
        }

        return Task.CompletedTask;
    }
    
    private static void StopResidualProcesses()
    {
        foreach (var proc in Process.GetProcessesByName("TPProcess"))
        {
            try
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(3000);
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

        private static void DeployFolderTree(
        string sourceRoot,
        string targetRoot,
        string skyrimDirectory,
        DeploymentState state,
        List<string>? discoveredPlugins = null)
    {
        var deployedSet = new HashSet<string>(
            state.DeployedFiles,
            StringComparer.OrdinalIgnoreCase);

        foreach (var sourceFile in Directory.EnumerateFiles(
            sourceRoot,
            "*",
            SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceRoot, sourceFile);
            var targetFile = Path.Combine(targetRoot, relativePath);

            if (discoveredPlugins is not null &&
                Path.GetDirectoryName(relativePath) is "" or null)
            {
                var ext = Path.GetExtension(sourceFile);
                if (ext.Equals(".esm", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".esp", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".esl", StringComparison.OrdinalIgnoreCase))
                {
                    var pluginName = Path.GetFileName(sourceFile);
                    if (!discoveredPlugins.Contains(pluginName, StringComparer.OrdinalIgnoreCase))
                        discoveredPlugins.Add(pluginName);
                }
            }

            var targetDir = Path.GetDirectoryName(targetFile)!;
            EnsureDirectoryTracked(targetDir, skyrimDirectory, state);

            if (File.Exists(targetFile))
            {
                if (!deployedSet.Contains(targetFile))
                {
                    var relToSkyrim = Path.GetRelativePath(skyrimDirectory, targetFile);
                    var backupPath = Path.Combine(BackupRootDirectory, relToSkyrim);
                    MoveFileCrossVolume(targetFile, backupPath);

                    state.BackedUpFiles.Add(new BackupEntry
                    {
                        OriginalPath = targetFile,
                        BackupPath = backupPath
                    });
                }
                else
                {
                    File.Delete(targetFile);
                }
            }

            if (!CreateHardLink(targetFile, sourceFile, IntPtr.Zero))
            {
                File.Copy(sourceFile, targetFile, overwrite: true);
            }

            if (deployedSet.Add(targetFile))
            {
                state.DeployedFiles.Add(targetFile);
            }
        }
    }

    private static void MoveFileCrossVolume(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            File.Move(source, destination, overwrite: true);
        }
        catch (IOException)
        {
            File.Copy(source, destination, overwrite: true);
            File.Delete(source);
        }
    }

    private static void MoveDirectoryCrossVolume(string sourceDir, string destDir)
    {
        try
        {
            Directory.Move(sourceDir, destDir);
        }
        catch (IOException)
        {
            Directory.CreateDirectory(destDir);
            foreach (var dir in Directory.GetDirectories(sourceDir, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(destDir, Path.GetRelativePath(sourceDir, dir)));
            }
            foreach (var file in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(destDir, Path.GetRelativePath(sourceDir, file));
                File.Copy(file, target, overwrite: true);
            }
            Directory.Delete(sourceDir, recursive: true);
        }
    }

    private static void ApplyLoadOrder(
        DeploymentState state,
        List<string> discoveredPlugins)
    {
        Directory.CreateDirectory(SkyrimAppDataDirectory);

        ApplyAppDataFile(
            state,
            fileName: "plugins.txt",
            fallbackLines: discoveredPlugins.Select(p => $"*{p}"));

        ApplyAppDataFile(
            state,
            fileName: "loadorder.txt",
            fallbackLines: discoveredPlugins);
    }

    private static void ApplyAppDataFile(
        DeploymentState state,
        string fileName,
        IEnumerable<string> fallbackLines)
    {
        var targetFile = Path.Combine(SkyrimAppDataDirectory, fileName);
        var customFile = Path.Combine(LauncherSettings.AvalonDirectory, fileName);

        if (File.Exists(targetFile))
        {
            var backupPath = Path.Combine(BackupRootDirectory, $"AppData_{fileName}");
            File.Copy(targetFile, backupPath, overwrite: true);
            state.BackedUpFiles.Add(new BackupEntry
            {
                OriginalPath = targetFile,
                BackupPath = backupPath
            });
        }
        else
        {
            state.DeployedFiles.Add(targetFile);
        }

        if (File.Exists(customFile))
        {
            File.Copy(customFile, targetFile, overwrite: true);
        }
        else
        {
            var lines = fallbackLines.ToList();
            if (lines.Count > 0)
            {
                File.WriteAllLines(targetFile, lines);
            }
        }
    }

    private static void EnsureDirectoryTracked(
        string directory,
        string skyrimDirectory,
        DeploymentState state)
    {
        var stack = new Stack<string>();
        var current = Path.GetFullPath(directory);
        var root = Path.GetFullPath(skyrimDirectory);

        while (!string.IsNullOrEmpty(current) &&
               !current.Equals(root, StringComparison.OrdinalIgnoreCase) &&
               !Directory.Exists(current))
        {
            stack.Push(current);
            current = Path.GetDirectoryName(current)!;
        }

        while (stack.Count > 0)
        {
            var dirToCreate = stack.Pop();
            Directory.CreateDirectory(dirToCreate);
            if (!state.CreatedDirectories.Contains(dirToCreate, StringComparer.OrdinalIgnoreCase))
            {
                state.CreatedDirectories.Add(dirToCreate);
            }
        }
    }


    private static void IsolateMultiplayerSaves(DeploymentState state)
    {
        var docsDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var skyrimSaves = Path.Combine(docsDir, "My Games", "Skyrim Special Edition", "Saves");
        var mpSaves = Path.Combine(LauncherSettings.AvalonDirectory, "MultiplayerSaves");
        var spBackup = Path.Combine(LauncherSettings.AvalonDirectory, "SinglePlayerSavesBackup");

        Directory.CreateDirectory(Path.GetDirectoryName(skyrimSaves)!);
        Directory.CreateDirectory(mpSaves);

        if (Directory.Exists(skyrimSaves))
        {
            if (Directory.Exists(spBackup))
                Directory.Delete(spBackup, recursive: true);

            MoveDirectoryCrossVolume(skyrimSaves, spBackup);
        }

        MoveDirectoryCrossVolume(mpSaves, skyrimSaves);
        state.SavesIsolated = true;
    }

    private static void EnforceConsoleDisabled(DeploymentState state)
    {
        var docsDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var skyrimIni = Path.Combine(docsDir, "My Games", "Skyrim Special Edition", "Skyrim.ini");

        if (!File.Exists(skyrimIni))
            return;

        var backupPath = Path.Combine(BackupRootDirectory, "Documents_Skyrim.ini");
        File.Copy(skyrimIni, backupPath, overwrite: true);

        state.BackedUpFiles.Add(new BackupEntry { OriginalPath = skyrimIni, BackupPath = backupPath });

        var lines = File.ReadAllLines(skyrimIni).ToList();
        bool replaced = false;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].TrimStart().StartsWith("bAllowConsole", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = "bAllowConsole=0";
                replaced = true;
                break;
            }
        }

        if (!replaced)
        {
            int generalIdx = lines.FindIndex(l => l.Trim().Equals("[General]", StringComparison.OrdinalIgnoreCase));
            if (generalIdx >= 0)
                lines.Insert(generalIdx + 1, "bAllowConsole=0");
            else
                lines.AddRange(["[General]", "bAllowConsole=0"]);
        }

        File.WriteAllLines(skyrimIni, lines);
    }


    private static void RestoreMultiplayerSaves()
    {
        var docsDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var skyrimSaves = Path.Combine(docsDir, "My Games", "Skyrim Special Edition", "Saves");
        var mpSaves = Path.Combine(LauncherSettings.AvalonDirectory, "MultiplayerSaves");
        var spBackup = Path.Combine(LauncherSettings.AvalonDirectory, "SinglePlayerSavesBackup");

        if (Directory.Exists(skyrimSaves))
        {
            if (Directory.Exists(mpSaves))
                Directory.Delete(mpSaves, recursive: true);

            MoveDirectoryCrossVolume(skyrimSaves, mpSaves);
        }

        if (Directory.Exists(spBackup))
        {
            MoveDirectoryCrossVolume(spBackup, skyrimSaves);
        }
    }

    private static async Task EnforceConsolePolicyAsync(DeploymentState state)
    {
        bool isAdmin = await CheckAdminConsoleAccessAsync();
        if (isAdmin) return;

        // 1. Create temporary SkyrimCustom.ini with bAllowConsole=0
        var docsDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var customIni = Path.Combine(docsDir, "My Games", "Skyrim Special Edition", "SkyrimCustom.ini");
        if (!File.Exists(customIni))
        {
            await File.WriteAllTextAsync(customIni, "[General]\r\nbAllowConsole=0\r\n\r\n[Archive]\r\nbInvalidateOlderFiles=1\r\n");
            state.DeployedFiles.Add(customIni);
        }

        // 2. Deploy a blank console.swf so the console UI cannot render or accept commands
        var interfaceDir = Path.Combine(state.SkyrimDirectory, "Data", "Interface");
        Directory.CreateDirectory(interfaceDir);
        var targetSwf = Path.Combine(interfaceDir, "console.swf");

        if (!File.Exists(targetSwf))
        {
            byte[] emptySwf =
            [
                0x46, 0x57, 0x53, 0x09, 0x24, 0x00, 0x00, 0x00,
                0x78, 0x00, 0x05, 0x5F, 0x00, 0x00, 0x0F, 0xA0,
                0x00, 0x00, 0x0C, 0x01, 0x00, 0x44, 0x11, 0x08,
                0x00, 0x00, 0x00, 0x43, 0x02, 0xFF, 0xFF, 0xFF,
                0x40, 0x00, 0x00, 0x00
            ];
            await File.WriteAllBytesAsync(targetSwf, emptySwf);
            state.DeployedFiles.Add(targetSwf);
        }
    }

    private static async Task<bool> CheckAdminConsoleAccessAsync()
    {
        var keyPath = Path.Combine(LauncherSettings.AvalonDirectory, "admin.key");
        if (!File.Exists(keyPath))
            return false;

        try
        {
            var key = (await File.ReadAllTextAsync(keyPath)).Trim();
            using var http = new HttpClient
            {
                BaseAddress = new Uri(LauncherSettings.DistributionServer),
                Timeout = TimeSpan.FromSeconds(5)
            };

            using var response = await http.PostAsJsonAsync("api/admin/verify", new { Key = key });
            if (!response.IsSuccessStatusCode)
                return false;

            var result = await response.Content.ReadFromJsonAsync<AdminVerifyResponse>();
            return result?.IsAdmin == true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class AdminVerifyResponse
    {
        public bool IsAdmin { get; set; }
    }


    private static void SaveState(DeploymentState state)
    {
        var json = JsonSerializer.Serialize(
            state,
            new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(StateFilePath, json);
    }

    private sealed class DeploymentState
    {
        public string SkyrimDirectory { get; set; } = string.Empty;
        public List<string> DeployedFiles { get; set; } = [];
        public List<string> CreatedDirectories { get; set; } = [];
        public List<BackupEntry> BackedUpFiles { get; set; } = [];
        public bool SavesIsolated { get; set; }
    }

    private sealed class BackupEntry
    {
        public string OriginalPath { get; set; } = string.Empty;
        public string BackupPath { get; set; } = string.Empty;
    }

    private static void ConfigureBorderlessFullscreen(string gameFolder)
    {
        try
        {
            int width = (int)Math.Round(SystemParameters.PrimaryScreenWidth);
            int height = (int)Math.Round(SystemParameters.PrimaryScreenHeight);
            if (width <= 0 || height <= 0) return;

            var prefsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games",
                "Skyrim Special Edition");
            Directory.CreateDirectory(prefsDir);

            var prefsPath = Path.Combine(prefsDir, "SkyrimPrefs.ini");
            var content = File.Exists(prefsPath)
                ? File.ReadAllText(prefsPath)
                : "[Display]\r\n";

            if (!Regex.IsMatch(content, @"(?im)^\[Display\]\s*$"))
                content = "[Display]\r\n" + content;

            content = SetIniKey(content, "Display", "bBorderless", "1");
            content = SetIniKey(content, "Display", "bFull Screen", "0");
            content = SetIniKey(content, "Display", "iSize W", width.ToString());
            content = SetIniKey(content, "Display", "iSize H", height.ToString());
            File.WriteAllText(prefsPath, content);

            // Also update SSEDisplayTweaks.ini if installed in Data\SKSE\Plugins
            var tweaksPath = Path.Combine(gameFolder, "Data", "SKSE", "Plugins", "SSEDisplayTweaks.ini");
            if (File.Exists(tweaksPath))
            {
                var tweaks = File.ReadAllText(tweaksPath);
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Fullscreen\s*=.*$", "Fullscreen=false");
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Borderless\s*=.*$", "Borderless=true");
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Resolution\s*=.*$", $"Resolution={width}x{height}");
                File.WriteAllText(tweaksPath, tweaks);
            }
        }
        catch { }
    }

    private static string SetIniKey(string ini, string section, string key, string value)
    {
        var keyPattern = $@"(?im)^{Regex.Escape(key)}\s*=.*$";
        if (Regex.IsMatch(ini, keyPattern))
            return Regex.Replace(ini, keyPattern, $"{key}={value}");

        var secPattern = $@"(?im)^\[{Regex.Escape(section)}\]\s*$";
        if (Regex.IsMatch(ini, secPattern))
            return Regex.Replace(ini, secPattern, $"[{section}]\r\n{key}={value}");

        return ini + $"\r\n[{section}]\r\n{key}={value}\r\n";
    }
}
