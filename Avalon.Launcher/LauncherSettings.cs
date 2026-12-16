using System;
using System.IO;

namespace Avalon.Launcher;

public static class LauncherSettings
{
    public const string DistributionServer =
        "http://199.180.205.135/";

    public const string LauncherVersion =
        "1.0.6";

    public const string ModpackName =
        "SkyrimTogether";

    public const string ModpackVersion =
        "1.0.0";

    public static string InstallDirectory =>
        Path.Combine(AppContext.BaseDirectory, ModpackName);

    public static string DataDirectory =>
        Path.Combine(InstallDirectory, "Data");

    public static string ModsDirectory =>
        Path.Combine(InstallDirectory, "Mods");

    public static string AvalonDirectory =>
        Path.Combine(InstallDirectory, "Avalon");
}