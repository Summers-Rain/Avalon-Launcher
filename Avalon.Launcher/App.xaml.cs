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
            var newInstallDir = LauncherSettings.InstallDirectory;

            if (!Directory.Exists(legacyInstallDir))
                return;

            // Skip if the player chose C:\AvalonServers\Client so we don't move onto ourselves
            if (string.Equals(
                Path.GetFullPath(legacyInstallDir).TrimEnd('\\'),
                Path.GetFullPath(newInstallDir).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var legacySavesDir = Path.Combine(legacyInstallDir, "Avalon", "MultiplayerSaves");
            bool hadSaves = Directory.Exists(legacySavesDir) &&
                            Directory.GetFiles(legacySavesDir, "*", SearchOption.AllDirectories).Length > 0;

            bool movedAnything = false;

            // Move all files (Avalon saves/config + Mods, Data, Root, and .avalon_manifest.sha256)
            foreach (var srcFile in Directory.GetFiles(legacyInstallDir, "*", SearchOption.AllDirectories))
            {
                var relPath = Path.GetRelativePath(legacyInstallDir, srcFile);
                var dstFile = Path.Combine(newInstallDir, relPath);
                Directory.CreateDirectory(Path.GetDirectoryName(dstFile)!);

                if (!File.Exists(dstFile))
                {
                    File.Move(srcFile, dstFile);
                    movedAnything = true;
                }
                else
                {
                    // Destination already has this file; remove duplicate legacy copy
                    File.Delete(srcFile);
                    movedAnything = true;
                }
            }

            // Clean up empty folders bottom-up (will NOT touch C:\AvalonServers\Launcher or Publish)
            DeleteDirectoryIfEmptyRecursive(legacyInstallDir);
            DeleteDirectoryIfEmptyRecursive(@"C:\AvalonServers\Client");
            DeleteDirectoryIfEmptyRecursive(@"C:\AvalonServers");

            if (movedAnything)
            {
                var msg = hadSaves
                    ? $"Your existing modpack files and multiplayer saves were automatically moved to:\n\n{newInstallDir}"
                    : $"Your existing modpack files were automatically moved to:\n\n{newInstallDir}";

                MessageBox.Show(
                    msg,
                    "Avalon Launcher - Files Migrated",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch { }
    }

    private static void DeleteDirectoryIfEmptyRecursive(string dirPath)
    {
        try
        {
            if (!Directory.Exists(dirPath)) return;

            foreach (var subDir in Directory.GetDirectories(dirPath))
            {
                DeleteDirectoryIfEmptyRecursive(subDir);
            }

            if (Directory.GetFileSystemEntries(dirPath).Length == 0)
            {
                Directory.Delete(dirPath, recursive: false);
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

            var currentDir = Path.GetDirectoryName(currentExe) ?? "";
            var currentDirName = Path.GetFileName(currentDir);
            if (string.Equals(currentDirName, "Avalon Launcher", StringComparison.OrdinalIgnoreCase))
            {
                if (!LauncherSettings.HasConfiguredInstallDirectory())
                LauncherSettings.SaveInstallDirectory(Path.Combine(currentDir, LauncherSettings.ModpackName));
                return false;
            }
            var dialog = new OpenFolderDialog
            {
                Title = "Choose where to install Avalon Launcher (modpack files and saves will also be stored inside this folder)",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
                return false;

            var targetDir = Path.Combine(dialog.FolderName, "Avalon Launcher");
            var targetExe = Path.Combine(targetDir, "Avalon Launcher.exe");

            LauncherSettings.SaveInstallDirectory(Path.Combine(targetDir, LauncherSettings.ModpackName));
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