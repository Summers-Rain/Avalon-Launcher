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

        EnsureModpackFolderChosen();

        Directory.CreateDirectory(LauncherSettings.InstallDirectory);
        base.OnStartup(e);
    }

    private static void EnsureModpackFolderChosen()
    {
        if (LauncherSettings.HasConfiguredInstallDirectory())
            return;

        var dialog = new OpenFolderDialog
        {
            Title = "Choose where to install the Skyrim Together modpack files (a 'SkyrimTogether' folder will be created there)",
            InitialDirectory = AppContext.BaseDirectory
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            LauncherSettings.SetInstallDirectory(dialog.FolderName);
        }
        else
        {
            LauncherSettings.SetInstallDirectory(AppContext.BaseDirectory);
        }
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
                Title = "Choose where to move Avalon Launcher (an 'Avalon Launcher' folder will be created there)",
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