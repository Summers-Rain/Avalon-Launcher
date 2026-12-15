using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Avalon.Launcher;

public class GameLocatorService
{
    private static readonly string ConfigPath = Path.Combine(
        LauncherSettings.AvalonDirectory,
        "client-config.json");

    public string? FindSkyrimDirectory()
    {
        // 1. Check saved user selection first
        var saved = LoadSavedSkyrimPath();
        if (IsValidSkyrimDirectory(saved))
            return saved;

        // 2. Check Windows Registry (64-bit & 32-bit views)
        string[] registryPaths =
        [
            @"SOFTWARE\WOW6432Node\Bethesda Softworks\Skyrim Special Edition",
            @"SOFTWARE\Bethesda Softworks\Skyrim Special Edition"
        ];

        foreach (var regPath in registryPaths)
        {
            using var key = Registry.LocalMachine.OpenSubKey(regPath);
            var installedPath = key?.GetValue("Installed Path") as string;
            if (IsValidSkyrimDirectory(installedPath))
                return installedPath;
        }

        // 3. Check common Steam path
        const string defaultSteamPath =
            @"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition";

        if (IsValidSkyrimDirectory(defaultSteamPath))
            return defaultSteamPath;

        return null;
    }

    public string? FindSkyrimTogetherExe(string skyrimDirectory)
    {
        string[] candidates =
        [
            Path.Combine(skyrimDirectory, "Data", "SkyrimTogetherReborn", "SkyrimTogether.exe"),
            Path.Combine(LauncherSettings.DataDirectory, "SkyrimTogetherReborn", "SkyrimTogether.exe"),
            Path.Combine(LauncherSettings.InstallDirectory, "SkyrimTogetherReborn", "SkyrimTogether.exe")
        ];

        var directMatch = candidates.FirstOrDefault(File.Exists);
        if (directMatch is not null)
            return directMatch;

        if (Directory.Exists(LauncherSettings.ModsDirectory))
        {
            return Directory.EnumerateFiles(
                LauncherSettings.ModsDirectory,
                "SkyrimTogether.exe",
                SearchOption.AllDirectories).FirstOrDefault();
        }

        return null;
    }

    public void SaveSkyrimDirectory(string skyrimDirectory)
    {
        Directory.CreateDirectory(LauncherSettings.AvalonDirectory);
        var json = JsonSerializer.Serialize(
            new ClientConfig { SkyrimDirectory = skyrimDirectory },
            new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(ConfigPath, json);
    }

    public static bool IsValidSkyrimDirectory(string? path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
               File.Exists(Path.Combine(path, "SkyrimSE.exe"));
    }

    private static string? LoadSavedSkyrimPath()
    {
        if (!File.Exists(ConfigPath))
            return null;

        try
        {
            var json = File.ReadAllText(ConfigPath);
            var config = JsonSerializer.Deserialize<ClientConfig>(json);
            return config?.SkyrimDirectory;
        }
        catch
        {
            return null;
        }
    }

    private sealed class ClientConfig
    {
        public string? SkyrimDirectory { get; set; }
    }
}
