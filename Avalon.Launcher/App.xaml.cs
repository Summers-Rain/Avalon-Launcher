using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace Avalon.Launcher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        CleanupPreviousExeIfRequested(e.Args);

        if (EnsureMovedToChosenFolder())
        {
            Shutdown();
            return;
        }

        Directory.CreateDirectory(LauncherSettings.InstallDirectory);
        Directory.CreateDirectory(LauncherSettings.AvalonDirectory);
        MigrateLegacyAvalonData();

        base.OnStartup(e);
    }

    private static void MigrateLegacyAvalonData()
    {
        try
        {
            var legacyInstallDir = @"C:\AvalonServers\Client\SkyrimTogether";
            var legacyAvalonDir = Path.Combine(legacyInstallDir, "Avalon");
            var newAvalonDir = LauncherSettings.AvalonDirectory;

            if (!Directory.Exists(legacyAvalonDir))
                return;

            // Skip if the player chose C:\AvalonServers\Client so we don't move onto ourselves
            if (string.Equals(
                Path.GetFullPath(legacyAvalonDir).TrimEnd('\\'),
                Path.GetFullPath(newAvalonDir).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            bool migratedAnySaves = false;

            // 1. Move MultiplayerSaves and SinglePlayerSavesBackup folders
            foreach (var folderName in new[] { "MultiplayerSaves", "SinglePlayerSavesBackup" })
            {
                var srcFolder = Path.Combine(legacyAvalonDir, folderName);
                if (!Directory.Exists(srcFolder)) continue;

                var dstFolder = Path.Combine(newAvalonDir, folderName);
                Directory.CreateDirectory(dstFolder);

                foreach (var srcFile in Directory.GetFiles(srcFolder, "*", SearchOption.AllDirectories))
                {
                    var relPath = Path.GetRelativePath(srcFolder, srcFile);
                    var dstFile = Path.Combine(dstFolder, relPath);
                    Directory.CreateDirectory(Path.GetDirectoryName(dstFile)!);

                    if (!File.Exists(dstFile))
                    {
                        File.Move(srcFile, dstFile);
                        migratedAnySaves = true;
                    }
                }
            }

            // 2. Move client-config.json, admin.key, and any INI overrides in legacy Avalon folder
            foreach (var srcFile in Directory.GetFiles(legacyAvalonDir, "*", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(srcFile);
                var dstFile = Path.Combine(newAvalonDir, fileName);
                if (!File.Exists(dstFile))
                {
                    File.Move(srcFile, dstFile);
                }
            }

            if (migratedAnySaves)
            {
                MessageBox.Show(
                    $"Your existing Skyrim Together multiplayer saves were automatically detected and moved to:\n\n{Path.Combine(newAvalonDir, "MultiplayerSaves")}",
                    "Avalon Launcher - Saves Migrated",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch { }
    }

    private static void CleanupPreviousExeIfRequested(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--cleanup-old", StringComparison.OrdinalIgnoreCase))
            {
                var oldExe = args[i + 1];
                if (string.IsNullOrWhiteSpace(oldExe) || !File.Exists(oldExe)) return;

                for (int attempt = 0; attempt < 15; attempt++)
                {
                    try
                    {
                        File.Delete(oldExe);
                        break;
                    }
                    catch
                    {
                        Thread.Sleep(200);
                    }
                }
                return;
            }
        }
    }

    private static bool EnsureMovedToChosenFolder()
    {
        try
        {
            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
                return false;

            if (currentExe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
                return false;

            var currentDirName = Path.GetFileName(Path.GetDirectoryName(currentExe) ?? "");
            if (string.Equals(currentDirName, "Avalon Launcher", StringComparison.OrdinalIgnoreCase))
                return false;

            var dialog = new OpenFolderDialog
            {
                Title = "Choose where to install Avalon Launcher (modpack files and saves will also be stored inside this folder)",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
                return false;

            var targetDir = Path.Combine(dialog.FolderName, "Avalon Launcher");
            var targetExe = Path.Combine(targetDir, "Avalon Launcher.exe");

            Directory.CreateDirectory(targetDir);
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentExe, targetExe, overwrite: true);
            }

            var shortcutChoice = MessageBox.Show(
                "Would you like to create a Desktop shortcut for Avalon Launcher?",
                "Avalon Launcher Setup",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (shortcutChoice == MessageBoxResult.Yes)
            {
                CreateDesktopShortcut(targetExe);
            }

            var psi = new ProcessStartInfo(targetExe)
            {
                WorkingDirectory = targetDir,
                UseShellExecute = true
            };
            psi.ArgumentList.Add("--cleanup-old");
            psi.ArgumentList.Add(currentExe);
            Process.Start(psi);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void CreateDesktopShortcut(string targetExe)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var shortcutPath = Path.Combine(desktop, "Avalon Launcher.lnk");

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return;

            dynamic shell = Activator.CreateInstance(shellType)!;
            var shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetExe;
            shortcut.WorkingDirectory = Path.GetDirectoryName(targetExe);
            shortcut.IconLocation = targetExe + ",0";
            shortcut.Description = "Avalon Servers Launcher";
            shortcut.Save();
        }
        catch { }
    }
}