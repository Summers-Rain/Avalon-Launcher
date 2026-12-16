using System;
using System.IO;

namespace Avalon.Launcher;

public static class LauncherSettings
{
    public const string DistributionServer =
        "http://199.180.205.135/";

    public const string LauncherVersion =
        "1.0.10";

    public const string ModpackName =
        "SkyrimTogether";

    public const string ModpackVersion =
        "1.0.0";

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