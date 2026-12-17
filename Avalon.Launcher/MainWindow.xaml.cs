using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Avalon.Launcher;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri(LauncherSettings.DistributionServer),
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly ManifestService _manifestService = new();
    private readonly FileVerificationService _verificationService = new();
    private readonly DownloadService _downloadService = new();
    private readonly GameLocatorService _gameLocator = new();
    private readonly DeploymentService _deploymentService = new();

    public MainWindow()
    {
        InitializeComponent();
        LauncherVersionText.Text = $"LAUNCHER VERSION: {LauncherSettings.LauncherVersion}";
        StartBackgroundSlideshow();
        StartLauncherMusic();
        InitLaunchSoundEffect();

        Loaded += async (_, _) =>
        {
            await _deploymentService.CleanupAsync();
            await CheckServerConnectionAsync();
            await CheckForLauncherUpdateAsync();
            await CheckForUpdatesOnStartupAsync();
        };
    }

    private async Task CheckForUpdatesOnStartupAsync()
    {
        if (_launcherUpdateUrl is not null) return;

        UpdateButton.IsEnabled = false;
        PlayButton.IsEnabled = false;

        try
        {
            var skyrimDir = _gameLocator.FindSkyrimDirectory();
            if (skyrimDir is null)
            {
                InstallationStatusText.Text = "Skyrim SE not detected (click UPDATE to set up)";
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));
                PlayButton.IsEnabled = false;
                return;
            }

            DownloadStatusText.Text = "CHECKING FOR UPDATES...";
            InstallationStatusText.Text = "Checking modpack files...";
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));

            var manifest = await _manifestService.GetManifestAsync();
            var manifestFingerprint = ComputeManifestFingerprint(manifest);
            var quickExeCheck = _gameLocator.FindSkyrimTogetherExe(skyrimDir);

            if (quickExeCheck is not null && IsManifestAlreadyVerified(manifestFingerprint))
            {
                SaveVerifiedManifest(manifestFingerprint);
                LauncherSettings.SaveModpackVersion(manifest.Version);
                DownloadStatusText.Text = "UP TO DATE";
                InstallationStatusText.Text = $"Ready to play (v{LauncherSettings.ModpackVersion})";
                PlayButton.IsEnabled = true;
                UpdateButton.IsEnabled = true;
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));
                UpdateButton.Background = new SolidColorBrush(Color.FromRgb(35, 43, 58));
                UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(61, 76, 102));
                UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 228, 240));
                PlayButton.IsEnabled = true;
                PlayButton.ToolTip = null;
                return;
            }

            var verifyProgress = new Progress<(int current, int total, string filePath)>(status =>
            {
                if (status.total > 0)
                {
                    double pct = (status.current * 100.0) / status.total;
                    DownloadProgressBar.Value = pct;
                    DownloadPercentText.Text = $"{pct:0}%";
                    DownloadStatusText.Text = $"CHECKING ({status.current}/{status.total}): {status.filePath}";
                }
            });

            var filesToUpdate = await Task.Run(() =>
                _verificationService.GetFilesNeedingUpdateAsync(
                    manifest,
                    LauncherSettings.InstallDirectory,
                    verifyProgress));

            DownloadProgressBar.Value = 0;
            DownloadPercentText.Text = "0%";

            int staleCount = await Task.Run(() =>
                _verificationService.CountStaleFiles(
                    manifest,
                    LauncherSettings.InstallDirectory));

            int totalChanges = filesToUpdate.Count + staleCount;

            if (totalChanges > 0)
            {
                DownloadStatusText.Text = $"UPDATE AVAILABLE ({totalChanges} CHANGE{(totalChanges == 1 ? "" : "S")})";
                InstallationStatusText.Text = $"Update available ({totalChanges} change{(totalChanges == 1 ? "" : "s")})";
                UpdateButton.Background = new SolidColorBrush(Color.FromRgb(40, 105, 181)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(112, 175, 255)); UpdateButton.Foreground = Brushes.White;
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));
                PlayButton.IsEnabled = false;
                return;
            }

            var stExe = _gameLocator.FindSkyrimTogetherExe(skyrimDir);
            if (stExe is null)
            {
                DownloadStatusText.Text = "MISSING EXECUTABLE";
                InstallationStatusText.Text = "SkyrimTogether.exe missing (click UPDATE)";
                UpdateButton.Background = new SolidColorBrush(Color.FromRgb(40, 105, 181)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(112, 175, 255)); UpdateButton.Foreground = Brushes.White;
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));
                PlayButton.IsEnabled = false;
                return;
            }

            SaveVerifiedManifest(manifestFingerprint);
            LauncherSettings.SaveModpackVersion(manifest.Version);
            DownloadStatusText.Text = "UP TO DATE";
            InstallationStatusText.Text = $"Ready to play (v{LauncherSettings.ModpackVersion})";
            PlayButton.IsEnabled = true;
            UpdateButton.IsEnabled = true;
            UpdateButton.Background = new SolidColorBrush(Color.FromRgb(35, 43, 58)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(61, 76, 102)); UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 228, 240));
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));
            PlayButton.IsEnabled = true;
            PlayButton.ToolTip = null;
        }
        catch (Exception)
        {
            // Offline fallback: allow playing if local files already exist
            var skyrimDir = _gameLocator.FindSkyrimDirectory();
            var stExe = skyrimDir is not null ? _gameLocator.FindSkyrimTogetherExe(skyrimDir) : null;

            DownloadStatusText.Text = "OFFLINE MODE";
            PlayButton.ToolTip = "Cannot be played while offline";
            InstallationStatusText.Text = stExe is not null
                ? "Server offline — updates unavailable"
                : "Server offline — cannot check updates";
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));
            PlayButton.IsEnabled = false;
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }

    private async Task CheckServerConnectionAsync()
    {
        ServerVersionText.Text = "SERVER VERSION: CHECKING...";

        try
        {
            using var response = await Http.GetAsync("api/version");

            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync();

            using var document = await JsonDocument.ParseAsync(stream);

            var root = document.RootElement;
            var version = root.GetProperty("version").GetString();

            ServerVersionText.Text = $"SERVER VERSION: {version}";
        }
        catch (Exception)
        {
            ServerVersionText.Text = "SERVER VERSION: UNAVAILABLE";
        }
    }

    private string? _launcherUpdateUrl;
    private string? _latestLauncherTag;

    private async Task CheckForLauncherUpdateAsync()
    {
        try
        {
            using var gh = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            gh.DefaultRequestHeaders.UserAgent.ParseAdd("AvalonLauncher");

            var host = "api." + "github.com";
            var path = "/repos/Summers-Rain/Avalon-Launcher/releases/latest";
            var json = await gh.GetStringAsync("https://" + host + path);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
            var current = LauncherSettings.LauncherVersion.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latestVer) || !Version.TryParse(current, out var currentVer) || latestVer <= currentVer)
                return;

            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    _launcherUpdateUrl = asset.GetProperty("browser_download_url").GetString();
                    _latestLauncherTag = $"v{latestVer}";
                    break;
                }
            }

            if (_launcherUpdateUrl is not null)
            {
                UpdateLauncherButton.Content = $"UPDATE LAUNCHER ({_latestLauncherTag})";
                UpdateLauncherButton.Visibility = Visibility.Visible;
                UpdateButton.Visibility = Visibility.Collapsed;
                PlayButton.Visibility = Visibility.Collapsed;
                InstallationStatusText.Text = $"Launcher update {_latestLauncherTag} available";
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));
                DownloadStatusText.Text = "LAUNCHER UPDATE REQUIRED";
            }
        }
        catch { }
    }

    private async void UpdateLauncherButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_launcherUpdateUrl)) return;
        UpdateLauncherButton.IsEnabled = false;
        UpdateLauncherButton.Content = "DOWNLOADING...";
        DownloadStatusText.Text = $"DOWNLOADING LAUNCHER ({_latestLauncherTag})...";
        DownloadProgressBar.Value = 0;
        DownloadPercentText.Text = "0%";

        try
        {
            var currentExe = Environment.ProcessPath!;
            var tempExe = Path.Combine(Path.GetTempPath(), "AvalonLauncher_update.exe");
            var batPath = Path.Combine(Path.GetTempPath(), "avalon_self_update.bat");

            using var gh = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            gh.DefaultRequestHeaders.UserAgent.ParseAdd("AvalonLauncher");

            using var response = await gh.GetAsync(_launcherUpdateUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            await using var contentStream = await response.Content.ReadAsStreamAsync();
            await using (var fileStream = new FileStream(tempExe, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;

                while ((bytesRead = await contentStream.ReadAsync(buffer)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                    totalRead += bytesRead;

                    if (totalBytes > 0)
                    {
                        double pct = (totalRead * 100.0) / totalBytes;
                        DownloadProgressBar.Value = pct;
                        DownloadPercentText.Text = $"{pct:0}%";
                    }
                }
            }

            DownloadProgressBar.Value = 100;
            DownloadPercentText.Text = "100%";
            DownloadStatusText.Text = "RESTARTING LAUNCHER...";
            UpdateLauncherButton.Content = "RESTARTING...";

            var script = $"""
                @echo off
                :retry
                timeout /t 1 /nobreak >nul
                move /y "{tempExe}" "{currentExe}" >nul 2>&1
                if errorlevel 1 goto retry
                start "" "{currentExe}"
                del "%~f0"
                """;
            await File.WriteAllTextAsync(batPath, script);

            Process.Start(new ProcessStartInfo { FileName = batPath, CreateNoWindow = true, UseShellExecute = false });
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            DownloadStatusText.Text = "LAUNCHER UPDATE FAILED";
            MessageBox.Show($"Launcher update failed:\n{ex.Message}", "Avalon Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            UpdateLauncherButton.IsEnabled = true;
            UpdateLauncherButton.Content = $"UPDATE LAUNCHER ({_latestLauncherTag})";
        }
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        PlayButton.IsEnabled = false;
        DownloadProgressBar.Value = 0;
        DownloadPercentText.Text = "0%";

        try
        {
            Directory.CreateDirectory(LauncherSettings.InstallDirectory);

            DownloadStatusText.Text = "FETCHING MANIFEST...";
            var manifest = await _manifestService.GetManifestAsync();

            DownloadStatusText.Text = "VERIFYING LOCAL FILES...";
            var verifyProgress = new Progress<(int current, int total, string filePath)>(status =>
            {
                if (status.total > 0)
                {
                    double pct = (status.current * 100.0) / status.total;
                    DownloadProgressBar.Value = pct;
                    DownloadPercentText.Text = $"{pct:0}%";
                    DownloadStatusText.Text = $"VERIFYING ({status.current}/{status.total}): {status.filePath}";
                }
            });

            var filesToUpdate = await Task.Run(() =>
                _verificationService.GetFilesNeedingUpdateAsync(
                    manifest,
                    LauncherSettings.InstallDirectory,
                    verifyProgress));

            DownloadProgressBar.Value = 0;
            DownloadPercentText.Text = "0%";

            DownloadStatusText.Text = "CLEANING UP OBSOLETE FILES...";
            int removedFiles = await Task.Run(() =>
                _verificationService.RemoveStaleFiles(
                    manifest,
                    LauncherSettings.InstallDirectory));

            if (filesToUpdate.Count == 0)
            {
                DownloadStatusText.Text = removedFiles > 0
                    ? $"CLEANED {removedFiles} OBSOLETE FILE{(removedFiles == 1 ? "" : "S")} — UP TO DATE"
                    : "ALL FILES UP TO DATE";
                DownloadProgressBar.Value = 100;
                DownloadPercentText.Text = "100%";
                SaveVerifiedManifest(ComputeManifestFingerprint(manifest));
                LauncherSettings.SaveModpackVersion(manifest.Version);
                InstallationStatusText.Text = $"Up to date (v{LauncherSettings.ModpackVersion})";
                UpdateButton.Background = new SolidColorBrush(Color.FromRgb(35, 43, 58)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(61, 76, 102)); UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 228, 240));
                InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));
                PlayButton.IsEnabled = true;
            PlayButton.ToolTip = null;
                return;
            }

            for (int i = 0; i < filesToUpdate.Count; i++)
            {
                var file = filesToUpdate[i];
                int fileIndex = i;

                DownloadStatusText.Text = $"DOWNLOADING ({i + 1}/{filesToUpdate.Count}): {file.Path}";

                var progress = new Progress<double>(percent =>
                {
                    double overall = ((fileIndex + (percent / 100.0)) / filesToUpdate.Count) * 100.0;
                    DownloadProgressBar.Value = overall;
                    DownloadPercentText.Text = $"{overall:0}%";
                });

                await _downloadService.DownloadFileAsync(
                    file,
                    LauncherSettings.InstallDirectory,
                    progress);
            }

            SaveVerifiedManifest(ComputeManifestFingerprint(manifest));
            LauncherSettings.SaveModpackVersion(manifest.Version);
            DownloadStatusText.Text = "UPDATE COMPLETE";
            DownloadProgressBar.Value = 100;
            DownloadPercentText.Text = "100%";
            InstallationStatusText.Text = $"Installed (v{LauncherSettings.ModpackVersion})";
            UpdateButton.Background = new SolidColorBrush(Color.FromRgb(35, 43, 58)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(61, 76, 102)); UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 228, 240));
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));
            PlayButton.IsEnabled = true;
            PlayButton.ToolTip = null;
        }
        catch (Exception ex)
        {
            DownloadStatusText.Text = "UPDATE FAILED";
            InstallationStatusText.Text = $"Error: {ex.Message}";
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(224, 108, 117));
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private static void TapKey(byte vk)
    {
        keybd_event(vk, 0x1D, 1, UIntPtr.Zero); // 1 = KEYEVENTF_EXTENDEDKEY
        Thread.Sleep(40);
        keybd_event(vk, 0x1D, 3, UIntPtr.Zero); // 1 | 2 = KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP
    }

    private static async Task RunReadySignalServerAsync(string skyrimDir, CancellationToken ct)
    {
        var flagFile = Path.Combine(skyrimDir, "Data", "SkyrimTogetherReborn", "UI", "avalon_ready.js");
        try { File.WriteAllText(flagFile, "window._avalonReady = false;"); } catch { }
        await Task.Delay(Timeout.Infinite, ct);
    }

    private async void PlayButton_Click(object sender, RoutedEventArgs e)
    {
        PlayLaunchSoundEffect();
        UpdateButton.IsEnabled = false;
        PlayButton.IsEnabled = false;

        try
        {
            var skyrimDir = _gameLocator.FindSkyrimDirectory();

            if (skyrimDir is null)
            {
                var dialog = new OpenFolderDialog
                {
                    Title = "Select your Skyrim Special Edition folder (containing SkyrimSE.exe)"
                };

                if (dialog.ShowDialog() != true)
                    return;

                if (!GameLocatorService.IsValidSkyrimDirectory(dialog.FolderName))
                {
                    MessageBox.Show(
                        "SkyrimSE.exe was not found in the selected folder.",
                        "Avalon Launcher",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                skyrimDir = dialog.FolderName;
                _gameLocator.SaveSkyrimDirectory(skyrimDir);
            }

            DownloadStatusText.Text = "DEPLOYING MODPACK...";
            InstallationStatusText.Text = "Linking modpack files...";
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(240, 198, 116));

            var deployTask = Task.Run(() => _deploymentService.DeployAsync(skyrimDir));
            var prepTask = Task.Run(() => { ConfigureBorderlessFullscreen(skyrimDir); QuarantineCreationClubFiles(skyrimDir); });
            await Task.WhenAll(deployTask, prepTask);
            var deployedExePath = await deployTask;

            if (!File.Exists(deployedExePath))
            {
                await _deploymentService.CleanupAsync();
                MessageBox.Show(
                    "SkyrimTogether.exe was not found in the deployed modpack. Please click UPDATE first.",
                    "Avalon Launcher",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            DownloadStatusText.Text = "GAME RUNNING";
            InstallationStatusText.Text = "Playing Skyrim Together";
            InstallationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(112, 175, 255));

            var startInfo = new ProcessStartInfo
            {
                FileName = deployedExePath,
                WorkingDirectory = Path.GetDirectoryName(deployedExePath)!,
                UseShellExecute = true
            };

            using var gameProc = Process.Start(startInfo);
            if (gameProc is not null)
            {
                PauseLauncherMusic();
                WindowState = WindowState.Minimized;

                using var signalCts = new CancellationTokenSource();
                var signalTask = RunReadySignalServerAsync(skyrimDir, signalCts.Token);
                try
                {
                    await _deploymentService.WaitForGameExitAndCleanupAsync(gameProc);
                }
                finally
                {
                    signalCts.Cancel();
                    try { await signalTask; } catch { }
                }

                RestoreCreationClubFiles(skyrimDir);
            }
            else
            {
                await _deploymentService.CleanupAsync();
            }

            DownloadStatusText.Text = "READY";
            InstallationStatusText.Text = "Ready to play";
            PlayButton.IsEnabled = true;
            UpdateButton.IsEnabled = true;
            UpdateButton.Background = new SolidColorBrush(Color.FromRgb(35, 43, 58)); UpdateButton.BorderBrush = new SolidColorBrush(Color.FromRgb(61, 76, 102)); UpdateButton.Foreground = new SolidColorBrush(Color.FromRgb(220, 228, 240));
        }
        catch (Exception ex)
        {
            await _deploymentService.CleanupAsync();
            DownloadStatusText.Text = "LAUNCH FAILED";
            MessageBox.Show(
                $"Failed to launch Skyrim Together:\n{ex.Message}",
                "Avalon Launcher",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
                        if (!IsVisible)
                Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Topmost = false;
            IsHitTestVisible = true;
            ReleaseCapture();
            System.Windows.Input.Mouse.Capture(null);
            ResumeLauncherMusicIfUnmuted();
            Activate();
            UpdateButton.IsEnabled = true;
            PlayButton.IsEnabled = true;
            await CheckServerConnectionAsync();
        }
    }

    private void Header_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private readonly List<Uri> _bgSlides = new();
    private readonly Queue<Uri> _bgQueue = new();
    private Uri? _currentSlide;
    private bool _useLayerB = true;
    private System.Windows.Threading.DispatcherTimer? _bgTimer;

    private void RefillShuffledSlides()
    {
        var pool = new List<Uri>(_bgSlides);
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        // Prevent the first slide of the new deck from matching the last slide just shown
        if (pool.Count > 1 && _currentSlide is not null && pool[0] == _currentSlide)
        {
            (pool[0], pool[1]) = (pool[1], pool[0]);
        }

        foreach (var uri in pool)
            _bgQueue.Enqueue(uri);
    }

    private void StartBackgroundSlideshow()
    {
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        var resName = asm.GetName().Name + ".g.resources";
        using var stream = asm.GetManifestResourceStream(resName);
        if (stream is null) return;

        using var reader = new System.Resources.ResourceReader(stream);
        foreach (System.Collections.DictionaryEntry entry in reader)
        {
            var key = entry.Key.ToString() ?? "";
            if (key.StartsWith("assets/backgrounds/", StringComparison.OrdinalIgnoreCase) &&
                (key.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                 key.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                 key.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
            {
                _bgSlides.Add(new Uri($"pack://application:,,,/{key}", UriKind.Absolute));
            }
        }

        if (_bgSlides.Count == 0) return;

        RefillShuffledSlides();
        _currentSlide = _bgQueue.Dequeue();
        BgImageA.Source = new System.Windows.Media.Imaging.BitmapImage(_currentSlide);

        if (_bgSlides.Count <= 1) return;

        _bgTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _bgTimer.Tick += (_, _) => AdvanceBackgroundSlide();
        _bgTimer.Start();
    }

    private void AdvanceBackgroundSlide()
    {
        if (_bgSlides.Count <= 1) return;

        if (_bgQueue.Count == 0)
            RefillShuffledSlides();

        _currentSlide = _bgQueue.Dequeue();
        var nextImg = new System.Windows.Media.Imaging.BitmapImage(_currentSlide);
        var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.2));
        var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.2));

        if (_useLayerB)
        {
            BgImageB.Source = nextImg;
            BgImageB.BeginAnimation(OpacityProperty, fadeIn);
            BgImageA.BeginAnimation(OpacityProperty, fadeOut);
        }
        else
        {
            BgImageA.Source = nextImg;
            BgImageA.BeginAnimation(OpacityProperty, fadeIn);
            BgImageB.BeginAnimation(OpacityProperty, fadeOut);
        }
        _useLayerB = !_useLayerB;
    }

    private readonly MediaPlayer _musicPlayer = new();
    private bool _isMusicMuted = false;
    private bool _hasMusicTrack = false;

    private void StartLauncherMusic()
    {
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        var resName = asm.GetName().Name + ".g.resources";
        using var stream = asm.GetManifestResourceStream(resName);
        if (stream is null) return;

        using var reader = new System.Resources.ResourceReader(stream);
        foreach (System.Collections.DictionaryEntry entry in reader)
        {
            var key = entry.Key.ToString() ?? "";
            if (key.StartsWith("assets/audio/", StringComparison.OrdinalIgnoreCase) && !key.StartsWith("assets/audio/play.", StringComparison.OrdinalIgnoreCase) &&
                (key.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                 key.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)))
            {
                var uri = new Uri($"pack://application:,,,/{key}", UriKind.Absolute);
                var resInfo = Application.GetResourceStream(uri);
                if (resInfo is null) continue;

                var ext = Path.GetExtension(key);
                var tempAudio = Path.Combine(Path.GetTempPath(), "avalon_launcher_theme" + ext);
                using (var fs = File.Create(tempAudio))
                    resInfo.Stream.CopyTo(fs);

                _musicPlayer.Open(new Uri(tempAudio, UriKind.Absolute));
                _musicPlayer.Volume = 0.18;
                _musicPlayer.MediaEnded += (_, _) =>
                {
                    _musicPlayer.Position = TimeSpan.Zero;
                    _musicPlayer.Play();
                };
                _musicPlayer.Play();
                _hasMusicTrack = true;
                break;
            }
        }
    }

    private void MusicToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_hasMusicTrack) return;
        _isMusicMuted = !_isMusicMuted;
        _musicPlayer.IsMuted = _isMusicMuted;
        if (_isMusicMuted)
        {
            VolumeSlider.Value = 0;
        }
        else
        {
            double restore = _lastUnmutedVolume > 0.02 ? _lastUnmutedVolume : 0.18;
            _musicPlayer.Volume = restore;
            VolumeSlider.Value = restore * 100.0;
        }
        UpdateMusicIcon();
    }

    private void PauseLauncherMusic()
    {
        if (_hasMusicTrack) _musicPlayer.Pause();
    }

    private void ResumeLauncherMusicIfUnmuted()
    {
        if (_hasMusicTrack && !_isMusicMuted) _musicPlayer.Play();
    }

    private double _lastUnmutedVolume = 0.18;

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_hasMusicTrack || MusicIconPath is null) return;

        double vol = e.NewValue / 100.0;
        _musicPlayer.Volume = vol;

        if (vol <= 0.001)
        {
            _isMusicMuted = true;
            _musicPlayer.IsMuted = true;
        }
        else
        {
            _lastUnmutedVolume = vol;
            _isMusicMuted = false;
            _musicPlayer.IsMuted = false;
        }

        UpdateMusicIcon();
    }

    private void UpdateMusicIcon()
    {
        const string unmutedData = "M3,9V15H7L12,20V4L7,9H3M16.5,12C16.5,10.23 15.48,8.71 14,7.97V16.02C15.48,15.29 16.5,13.77 16.5,12M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.85 14,18.71V20.77C18.01,19.86 21,16.28 21,12C21,7.72 18.01,4.14 14,3.23Z";
        const string mutedData   = "M12,4L9.91,6.09L12,8.18M4.27,3L3,4.27L7.73,9H3V15H7L12,20V13.27L16.25,17.53C15.58,18.04 14.83,18.46 14,18.7V20.77C15.38,20.45 16.63,19.82 17.68,18.96L19.73,21L21,19.73L12,10.73M19,12C19,12.94 18.8,13.82 18.46,14.64L19.97,16.15C20.62,14.91 21,13.5 21,12C21,7.72 18,4.14 14,3.23V5.29C16.89,6.15 19,8.83 19,12M16.5,12C16.5,10.23 15.5,8.71 14,7.97V10.18L16.45,12.63C16.5,12.43 16.5,12.21 16.5,12Z";
        MusicIconPath.Data = System.Windows.Media.Geometry.Parse(_isMusicMuted ? mutedData : unmutedData);
    }

    private void MusicHoverPanel_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        VolumeSlider.Margin = new Thickness(6, 0, 4, 0);
        VolumeSlider.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(72, TimeSpan.FromMilliseconds(160)));
        VolumeSlider.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
    }

    private void MusicHoverPanel_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var hideWidth = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
        hideWidth.Completed += (_, _) => { if (!MusicHoverPanel.IsMouseOver) VolumeSlider.Margin = new Thickness(0); };
        VolumeSlider.BeginAnimation(WidthProperty, hideWidth);
        VolumeSlider.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.0, TimeSpan.FromMilliseconds(160)));
    }

    private readonly MediaPlayer _sfxPlayer = new();
    private bool _hasSfxTrack = false;

    private void InitLaunchSoundEffect()
    {
        var asm = System.Reflection.Assembly.GetExecutingAssembly();
        var resName = asm.GetName().Name + ".g.resources";
        using var stream = asm.GetManifestResourceStream(resName);
        if (stream is null) return;

        using var reader = new System.Resources.ResourceReader(stream);
        foreach (System.Collections.DictionaryEntry entry in reader)
        {
            var key = entry.Key.ToString() ?? "";
            if (key.StartsWith("assets/audio/play.", StringComparison.OrdinalIgnoreCase) &&
                (key.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                 key.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)))
            {
                var uri = new Uri($"pack://application:,,,/{key}", UriKind.Absolute);
                var resInfo = Application.GetResourceStream(uri);
                if (resInfo is null) continue;

                var ext = Path.GetExtension(key);
                var tempSfx = Path.Combine(Path.GetTempPath(), "avalon_play_sfx" + ext);
                using (var fs = File.Create(tempSfx))
                    resInfo.Stream.CopyTo(fs);

                _sfxPlayer.Open(new Uri(tempSfx, UriKind.Absolute));
                _sfxPlayer.Volume = 0.55;
                _hasSfxTrack = true;
                break;
            }
        }
    }

    private void PlayLaunchSoundEffect()
    {
        if (!_hasSfxTrack) return;
        _sfxPlayer.Position = TimeSpan.Zero;
        _sfxPlayer.Play();
    }

    private void DiscordButton_Click(object sender, RoutedEventArgs e) => Process.Start(new ProcessStartInfo("https://discord.gg/WQqep2eVRM") { UseShellExecute = true });

    private static string GetManifestStampPath() =>
        Path.Combine(LauncherSettings.InstallDirectory, ".avalon_manifest.sha256");

    private static string ComputeManifestFingerprint(object manifest)
    {
        var json = JsonSerializer.Serialize(manifest);
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }

    private static bool IsManifestAlreadyVerified(string serverFingerprint)
    {
        try
        {
            var stampPath = GetManifestStampPath();
            if (!File.Exists(stampPath)) return false;
            var saved = File.ReadAllText(stampPath).Trim();
            return string.Equals(saved, serverFingerprint, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void SaveVerifiedManifest(string serverFingerprint)
    {
        try
        {
            Directory.CreateDirectory(LauncherSettings.InstallDirectory);
            File.WriteAllText(GetManifestStampPath(), serverFingerprint);
        }
        catch { }
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    private static void ConfigureBorderlessFullscreen(string skyrimDir)
    {
        try
        {
            // GetSystemMetrics(0 = SM_CXSCREEN, 1 = SM_CYSCREEN) returns true physical monitor pixels even with Windows DPI scaling
            int width = GetSystemMetrics(0);
            int height = GetSystemMetrics(1);
            if (width <= 0 || height <= 0)
            {
                width = (int)Math.Round(SystemParameters.PrimaryScreenWidth);
                height = (int)Math.Round(SystemParameters.PrimaryScreenHeight);
            }
            if (width <= 0 || height <= 0) return;

            // 1. Set Borderless Fullscreen + true physical resolution in Documents\My Games\Skyrim Special Edition\SkyrimPrefs.ini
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

            var iniPaths = new List<string>
            {
                Path.Combine(skyrimDir, "Data", "SKSE", "Plugins", "SSEDisplayTweaks.ini")
            };
            var modsDir = Path.Combine(LauncherSettings.InstallDirectory, "Mods");
            if (Directory.Exists(modsDir))
            {
                iniPaths.AddRange(Directory.GetDirectories(modsDir, "*SSE Display Tweaks*")
                    .Select(d => Path.Combine(d, "SKSE", "Plugins", "SSEDisplayTweaks.ini")));
            }

            foreach (var p in iniPaths.Where(File.Exists))
            {
                var tweaks = File.ReadAllText(p);
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Fullscreen\s*=.*$", "Fullscreen=false");
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Borderless\s*=.*$", "Borderless=true");
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*BorderlessUpscale\s*=.*$", "BorderlessUpscale=true");
                tweaks = Regex.Replace(tweaks, @"(?im)^#?\s*Resolution\s*=.*$", $"Resolution={width}x{height}");
                File.WriteAllText(p, tweaks);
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

    private static void QuarantineCreationClubFiles(string skyrimDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(skyrimDir)) return;
            var dataDir = Path.Combine(skyrimDir, "Data");
            if (!Directory.Exists(dataDir)) return;

            var backupDir = Path.Combine(skyrimDir, "Data_CC_Backup");
            foreach (var file in Directory.GetFiles(dataDir, "cc*.*", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(file);
                if (!fileName.StartsWith("cc", StringComparison.OrdinalIgnoreCase)) continue;

                Directory.CreateDirectory(backupDir);
                var dest = Path.Combine(backupDir, fileName);
                File.Move(file, dest, overwrite: true);
            }
        }
        catch { }
    }

    private static void RestoreCreationClubFiles(string skyrimDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(skyrimDir)) return;
            var dataDir = Path.Combine(skyrimDir, "Data");
            var backupDir = Path.Combine(skyrimDir, "Data_CC_Backup");
            if (!Directory.Exists(backupDir)) return;

            Directory.CreateDirectory(dataDir);
            foreach (var file in Directory.GetFiles(backupDir, "cc*.*", SearchOption.TopDirectoryOnly))
            {
                var fileName = Path.GetFileName(file);
                var dest = Path.Combine(dataDir, fileName);
                File.Move(file, dest, overwrite: true);
            }

            if (Directory.GetFileSystemEntries(backupDir).Length == 0)
            {
                Directory.Delete(backupDir, recursive: false);
            }
        }
        catch { }
    }
}
