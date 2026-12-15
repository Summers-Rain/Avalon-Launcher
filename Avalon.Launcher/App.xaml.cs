using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Avalon.Launcher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (EnsureInstalledInChosenFolder())
        {
            Shutdown();
            return;
        }

        Directory.CreateDirectory(LauncherSettings.InstallDirectory);
        base.OnStartup(e);
    }

    private static bool EnsureInstalledInChosenFolder()
    {
        try
        {
            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
                return false;

            // Skip during local dotnet run / Visual Studio debug builds
            if (currentExe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
                return false;

            var currentDirName = Path.GetFileName(Path.GetDirectoryName(currentExe) ?? "");
            if (string.Equals(currentDirName, "Avalon Launcher", StringComparison.OrdinalIgnoreCase))
            {
                CreateDesktopShortcut(currentExe);
                return false;
            }

            var dialog = new OpenFolderDialog
            {
                Title = "Choose where to install Avalon Launcher (an 'Avalon Launcher' folder will be created there)",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            {
                // Player cancelled the folder picker — run from current location without relocating
                return false;
            }

            var targetDir = Path.Combine(dialog.FolderName, "Avalon Launcher");
            var targetExe = Path.Combine(targetDir, "Avalon.Launcher.exe");

            Directory.CreateDirectory(targetDir);
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentExe, targetExe, overwrite: true);
            }

            CreateDesktopShortcut(targetExe);

            Process.Start(new ProcessStartInfo(targetExe)
            {
                WorkingDirectory = targetDir,
                UseShellExecute = true
            });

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