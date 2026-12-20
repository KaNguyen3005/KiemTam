using System.Runtime.InteropServices;
using System.Windows;
using KiemTam.App.Infrastructure;
using KiemTam.App.Views;
using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Services;

namespace KiemTam.App;

public partial class App : Application
{
    public const string AppUserModelId = "KiemTam.Desktop";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    private SingleInstanceManager? _singleInstance;
    private TrayIconService? _trayIcon;
    private SqliteKiemTamRepository? _repository;
    private SessionCoordinator? _coordinator;
    private MainWindow? _mainWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        TrySetAppUserModelId();

        var (dataDirOverride, instanceOverride, captureDir, capturePrefix, captureDpi) = ParseArgs(e.Args);

        if (!string.IsNullOrWhiteSpace(captureDir))
        {
            await RunScreenshotCaptureAsync(dataDirOverride, captureDir, capturePrefix, captureDpi);
            Shutdown(0);
            return;
        }

        _singleInstance = new SingleInstanceManager(instanceOverride);
        if (!_singleInstance.IsPrimaryInstance)
        {
            _singleInstance.NotifyExistingInstance();
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown(0);
            return;
        }

        _singleInstance.ActivationRequested += (_, _) =>
        {
            Dispatcher.BeginInvoke(() => _mainWindow?.RestoreAndActivate());
        };
        _singleInstance.StartListening();

        try
        {
            var clock = SystemClock.Instance;
            var paths = string.IsNullOrWhiteSpace(dataDirOverride)
                ? KiemTamPaths.ResolveDefault()
                : new KiemTamPaths(dataDirOverride);

            _repository = new SqliteKiemTamRepository(paths, clock);
            _coordinator = new SessionCoordinator(_repository, clock);
            await _coordinator.InitializeAsync();

            var stats = new StatisticsService();
            var backup = new BackupService();

            _trayIcon = new TrayIconService();
            _trayIcon.Initialize();

            _mainWindow = new MainWindow(_coordinator, _repository, paths, clock, stats, backup, _trayIcon, enableAutoUpdateCheck: true);
            _trayIcon.OpenRequested += (_, _) => Dispatcher.BeginInvoke(() => _mainWindow?.RestoreAndActivate());
            _trayIcon.StopRequested += (_, _) => Dispatcher.BeginInvoke(async () =>
            {
                if (_coordinator == null)
                    return;
                var expected = _coordinator.CurrentSnapshot.RunningSession?.Id;
                await _coordinator.StopAsync(expected);
            });
            _trayIcon.ExitRequested += (_, _) => Dispatcher.BeginInvoke(() => _ = _mainWindow?.RequestExitAsync());

            SessionEnding += (_, _) => _mainWindow?.PrepareForSystemShutdown();

            MainWindow = _mainWindow;
            _mainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Không thể khởi động Kiếm Tâm:\n\n{ex.Message}",
                "Kiếm Tâm — Lỗi khởi động",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Cleanup();
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Cleanup();
        base.OnExit(e);
    }

    private static void TrySetAppUserModelId()
    {
        try
        {
            _ = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        }
        catch
        {
            // Ignore shell API failures on unsupported environments.
        }
    }

    private void Cleanup()
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
        _singleInstance?.Dispose();
        _singleInstance = null;
        _repository?.ConnectionFactory.CheckpointAndClosePools();
    }

    private async Task RunScreenshotCaptureAsync(string? dataDirOverride, string captureDir, string? capturePrefix, int captureDpi)
    {
        System.IO.Directory.CreateDirectory(captureDir);
        var clock = SystemClock.Instance;
        var paths = string.IsNullOrWhiteSpace(dataDirOverride)
            ? new KiemTamPaths(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "KiemTamScreenshots", Guid.NewGuid().ToString("N")))
            : new KiemTamPaths(dataDirOverride);

        _repository = new SqliteKiemTamRepository(paths, clock);
        _coordinator = new SessionCoordinator(_repository, clock);
        await _coordinator.InitializeAsync();

        var stats = new StatisticsService();
        var backup = new BackupService();
        _trayIcon = new TrayIconService();
        _trayIcon.Initialize();

        _mainWindow = new MainWindow(_coordinator, _repository, paths, clock, stats, backup, _trayIcon, enableAutoUpdateCheck: false)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            Width = 1280,
            Height = 800,
            ShowInTaskbar = false
        };

        var content = (FrameworkElement)_mainWindow.Content;
        _mainWindow.ViewModel.RefreshAll();
        _mainWindow.ApplyResponsiveLayoutForWidth(1280);
        _mainWindow.Show();
        await Task.Delay(350);

        if (!string.IsNullOrWhiteSpace(capturePrefix))
        {
            var dpiSuffix = captureDpi != 96 ? $"-dpi{Math.Round(captureDpi / 96.0 * 100)}" : string.Empty;
            SaveVisualPng(content, 1280, 800, System.IO.Path.Combine(captureDir, $"{capturePrefix}-1280x800{dpiSuffix}.png"), captureDpi);

            if (captureDpi == 96)
            {
                _mainWindow.Width = 800;
                _mainWindow.Height = 560;
                _mainWindow.ApplyResponsiveLayoutForWidth(800);
                _mainWindow.UpdateLayout();
                await Task.Delay(300);
                SaveVisualPng(content, 800, 560, System.IO.Path.Combine(captureDir, $"{capturePrefix}-800x560.png"), 96);
            }
        }
        else
        {
            SaveVisualPng(content, 1280, 800, System.IO.Path.Combine(captureDir, "window-1280x800.png"), 96);

            // Capture Journal heatmap screen
            _mainWindow.ViewModel.ActivePage = ViewModels.AppPage.Journal;
            _mainWindow.JournalPage.UpdateLayout();
            await Task.Delay(350);
            SaveVisualPng(content, 1280, 800, System.IO.Path.Combine(captureDir, "journal-heatmap.png"), 96);

            // Capture 800x560 narrow layout on Today page
            _mainWindow.ViewModel.ActivePage = ViewModels.AppPage.Today;
            _mainWindow.Width = 800;
            _mainWindow.Height = 560;
            _mainWindow.ApplyResponsiveLayoutForWidth(800);
            _mainWindow.UpdateLayout();
            await Task.Delay(300);
            SaveVisualPng(content, 800, 560, System.IO.Path.Combine(captureDir, "window-800x560.png"), 96);

            // Capture tray context menu rendered to bitmap
            var menu = _trayIcon.GetContextMenuForInspection();
            if (menu != null)
            {
                menu.CreateControl();
                menu.Font = new System.Drawing.Font("Segoe UI", 10f);
                menu.MinimumSize = new System.Drawing.Size(200, 100);
                var size = menu.GetPreferredSize(System.Drawing.Size.Empty);
                menu.Size = new System.Drawing.Size(Math.Max(200, size.Width + 16), Math.Max(92, size.Height + 6));
                menu.PerformLayout();
                menu.Show(new System.Drawing.Point(-30000, -30000));
                System.Windows.Forms.Application.DoEvents();
                await Task.Delay(120);
                using var bmp = new System.Drawing.Bitmap(menu.Width, menu.Height);
                menu.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, menu.Width, menu.Height));
                bmp.Save(System.IO.Path.Combine(captureDir, "tray-menu.png"), System.Drawing.Imaging.ImageFormat.Png);
                menu.Close();
            }
        }

        _mainWindow.PrepareForSystemShutdown();
        _mainWindow.Close();
    }

    private static void SaveVisualPng(FrameworkElement element, int dipWidth, int dipHeight, string filePath, int dpi = 96)
    {
        var scale = dpi / 96.0;
        var pxWidth = Math.Max(1, (int)Math.Round(dipWidth * scale));
        var pxHeight = Math.Max(1, (int)Math.Round(dipHeight * scale));

        element.Measure(new Size(dipWidth, dipHeight));
        element.Arrange(new Rect(0, 0, dipWidth, dipHeight));
        element.UpdateLayout();

        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 24, 35)),
                null,
                new Rect(0, 0, pxWidth, pxHeight));
            dc.PushTransform(new System.Windows.Media.ScaleTransform(scale, scale));
            var vb = new System.Windows.Media.VisualBrush(element)
            {
                Stretch = System.Windows.Media.Stretch.None,
                AlignmentX = System.Windows.Media.AlignmentX.Left,
                AlignmentY = System.Windows.Media.AlignmentY.Top
            };
            dc.DrawRectangle(vb, null, new Rect(0, 0, dipWidth, dipHeight));
            dc.Pop();
        }

        // Keep bitmap at 96 DPI metadata with scaled pixel dimensions so viewers show full 150% frame without cropping
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pxWidth, pxHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(dv);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = System.IO.File.Create(filePath);
        encoder.Save(fs);
    }

    private static (string? DataDir, string? InstanceId, string? CaptureDir, string? CapturePrefix, int CaptureDpi) ParseArgs(string[] args)
    {
        string? dataDir = null;
        string? instanceId = null;
        string? captureDir = null;
        string? capturePrefix = null;
        int captureDpi = 96;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--data-dir" && i + 1 < args.Length)
                dataDir = args[++i];
            else if (args[i] == "--instance-id" && i + 1 < args.Length)
                instanceId = args[++i];
            else if (args[i] == "--capture-screenshots" && i + 1 < args.Length)
                captureDir = args[++i];
            else if (args[i] == "--capture-prefix" && i + 1 < args.Length)
                capturePrefix = args[++i];
            else if (args[i] == "--capture-dpi" && i + 1 < args.Length && int.TryParse(args[++i], out var parsedDpi) && parsedDpi >= 72 && parsedDpi <= 288)
                captureDpi = parsedDpi;
        }

        return (dataDir, instanceId, captureDir, capturePrefix, captureDpi);
    }
}
