using System;
using System.IO;

namespace Avalon.Launcher;

public static class LauncherSettings
{
    public const string DistributionServer =
        "http://199.180.205.135/";

    public const string LauncherVersion =
        "1.0.11";

    public const string ModpackName =
        "SkyrimTogether";

    private static string InstalledVersionFilePath =>
        Path.Combine(InstallDirectory, ".avalon_version.txt");

    public static string ModpackVersion
    {
        get
        {
            try
            {
                if (File.Exists(InstalledVersionFilePath))
                {
                    var saved = File.ReadAllText(InstalledVersionFilePath).Trim();
                    if (!string.IsNullOrWhiteSpace(saved)) return saved;
                }
            }
            catch { }
            return "Unknown";
        }
    }

    public static void SaveModpackVersion(string version)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(version)) return;
            Directory.CreateDirectory(InstallDirectory);
            File.WriteAllText(InstalledVersionFilePath, version.Trim());
        }
        catch { }
    }

    private static readonly string InstallDirConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AvalonLauncher",
        "install_dir.txt");

    public static bool HasConfiguredInstallDirectory() =>
        File.Exists(InstallDirConfigPath) && !string.IsNullOrWhiteSpace(File.ReadAllText(InstallDirConfigPath));

    public static string InstallDirectory
    {
        get
        {
            try
            {
                if (File.Exists(InstallDirConfigPath))
                {
                    var saved = File.ReadAllText(InstallDirConfigPath).Trim();
                    if (!string.IsNullOrWhiteSpace(saved)) return saved;
                }
            }
            catch { }
            return @"C:\AvalonServers";
        }
    }

    public static void SaveInstallDirectory(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(InstallDirConfigPath)!);
        File.WriteAllText(InstallDirConfigPath, path.Trim());
    }

    public static string DataDirectory =>
        Path.Combine(InstallDirectory, "Data");

    public static string ModsDirectory =>
        Path.Combine(InstallDirectory, "Mods");

    public static string AvalonDirectory =>
        Path.Combine(InstallDirectory, "Avalon");
}