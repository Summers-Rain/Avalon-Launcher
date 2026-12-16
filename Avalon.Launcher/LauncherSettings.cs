using System;
using System.IO;

namespace Avalon.Launcher;

public static class LauncherSettings
{
    public const string DistributionServer =
        "http://199.180.205";

    public const string ModpackName =
        "SkyrimTogether";

    public const string ModpackVersion =
        "1.0.0";

    private static readonly string SavedInstallPathFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AvalonServers",
        "modpack-path.txt");

    public static bool HasConfiguredInstallDirectory()
    {
        try
        {
            if (!File.Exists(SavedInstallPathFile)) return false;
            var saved = File.ReadAllText(SavedInstallPathFile).Trim();
            return !string.IsNullOrWhiteSpace(saved);
        }
        catch
        {
            return false;
        }
    }

    public static void SetInstallDirectory(string selectedFolder)
    {
        var clean = selectedFolder.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var folderName = Path.GetFileName(clean);
        var finalInstallDir = string.Equals(folderName, ModpackName, StringComparison.OrdinalIgnoreCase)
            ? clean
            : Path.Combine(clean, ModpackName);

        Directory.CreateDirectory(Path.GetDirectoryName(SavedInstallPathFile)!);
        File.WriteAllText(SavedInstallPathFile, finalInstallDir);
    }

    public static string InstallDirectory
    {
        get
        {
            try
            {
                if (File.Exists(SavedInstallPathFile))
                {
                    var saved = File.ReadAllText(SavedInstallPathFile).Trim();
                    if (!string.IsNullOrWhiteSpace(saved))
                        return saved;
                }
            }
            catch { }

            return Path.Combine(AppContext.BaseDirectory, ModpackName);
        }
    }

    public static string DataDirectory =>
        Path.Combine(InstallDirectory, "Data");

    public static string ModsDirectory =>
        Path.Combine(InstallDirectory, "Mods");

    public static string AvalonDirectory =>
        Path.Combine(InstallDirectory, "Avalon");
}