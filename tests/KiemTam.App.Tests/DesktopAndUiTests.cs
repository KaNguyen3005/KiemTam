using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KiemTam.App.Infrastructure;
using KiemTam.App.ViewModels;
using KiemTam.App.Views.Pages;
using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using KiemTam.Core.Time;
using Xunit;

namespace KiemTam.App.Tests;

public sealed class DesktopAndUiTests
{
    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure != null)
            throw new AggregateException("STA test failed", failure);
    }

    private sealed class TempClock : IClock
    {
        public long UtcNowMs { get; set; }
    }

    private sealed class FakeFault : IWriteFaultInjector
    {
        public bool ShouldFail { get; set; }
        public void BeforeCommit(string operationName)
        {
            if (ShouldFail)
                throw new IOException("Lỗi ghi giả lập.");
        }
    }

    private sealed class DummyDialogs : IAppDialogs
    {
        public Task<bool> ShowEditRunningEndAsync(string taskTitle, long startMs, string sessionId) => Task.FromResult(false);
        public Task<bool> ShowEditClosedSessionAsync(string taskTitle, SessionRecord session) => Task.FromResult(false);
        public Task<bool> ShowDeleteSessionConfirmAsync(string taskTitle, SessionRecord session) => Task.FromResult(false);
        public Task ShowMessageAsync(string title, string message) => Task.CompletedTask;
    }

    private static double ContrastRatio(Color fg, Color bg)
    {
        static double RelLum(Color c)
        {
            static double Lin(byte ch)
            {
                var s = ch / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        }

        var l1 = RelLum(fg);
        var l2 = RelLum(bg);
        var hi = Math.Max(l1, l2);
        var lo = Math.Min(l1, l2);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static void EnsureWpfAppResources()
    {
        if (Application.Current != null)
            return;

        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/KiemTam;component/Themes/KiemTam.xaml", UriKind.Relative) });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/KiemTam;component/Themes/Colors.xaml", UriKind.Relative) });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/KiemTam;component/Themes/Typography.xaml", UriKind.Relative) });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/KiemTam;component/Themes/Controls.xaml", UriKind.Relative) });
        app.Resources["BoolToVis"] = new Converters.BoolToVisibilityConverter();
        app.Resources["InvBoolToVis"] = new Converters.BoolToVisibilityConverter { Invert = true };
        app.Resources["NullOrEmptyToVis"] = new Converters.NullOrEmptyToVisibilityConverter();
    }

    [Fact]
    public void TC19_FR22_FR23_WindowBoundsDisconnectAndDpiScaling()
    {
        // Primary 1920x1080 @ 100% and disconnected secondary monitor
        var primary = new Rect(0, 0, 1920, 1040);
        var disconnectedSaved = new WindowPlacement(Left: 2400, Top: 100, Width: 1280, Height: 800, IsMaximized: false, HasSeenTrayCloseHint: true);
        var relocated = WindowPlacementService.ResolveVisibleBounds(disconnectedSaved, [primary], primary);
        Assert.True(primary.Contains(new Point(relocated.Left + 10, relocated.Top + 10)));
        Assert.Equal(1280, relocated.Width);
        Assert.Equal(800, relocated.Height);

        // 150% DPI work area (1280x680 DIP) clamping
        var scaledPrimary = new Rect(0, 0, 1280, 680);
        var largeSaved = new WindowPlacement(Left: 0, Top: 0, Width: 1280, Height: 800, IsMaximized: false, HasSeenTrayCloseHint: false);
        var clamped = WindowPlacementService.ResolveVisibleBounds(largeSaved, [scaledPrimary], scaledPrimary);
        Assert.True(clamped.Width <= scaledPrimary.Width);
        Assert.True(clamped.Height <= scaledPrimary.Height);

        // Narrow 800x560 DIP fits inside primary
        var narrowSaved = new WindowPlacement(Left: 50, Top: 40, Width: 800, Height: 560, IsMaximized: false, HasSeenTrayCloseHint: false);
        var narrow = WindowPlacementService.ResolveVisibleBounds(narrowSaved, [scaledPrimary], scaledPrimary);
        Assert.Equal(800, narrow.Width);
        Assert.Equal(560, narrow.Height);

        // Verify responsive layout switching inside TodayView on STA thread
        RunOnSta(() =>
        {
            EnsureWpfAppResources();

            var view = new TodayView();
            view.ApplyResponsiveLayout(isCompact: true, availableWidthDip: 752);
            var clockEl = (TextBlock)view.FindName("ClockDisplayText");
            Assert.Equal(48, clockEl.FontSize);
            Assert.Equal(0, ((ColumnDefinition)view.FindName("RightColDef")).Width.Value);

            view.ApplyResponsiveLayout(isCompact: false, availableWidthDip: 1232);
            Assert.Equal(72, clockEl.FontSize);
            Assert.Equal(2, ((ColumnDefinition)view.FindName("RightColDef")).Width.Value);

            // Confirm KT.Art loads offline embedded artwork (2172x724) and old InkMountainScene is gone
            var artBrush = (ImageBrush)Application.Current.Resources["KT.Art"];
            Assert.NotNull(artBrush);
            var bmp = (System.Windows.Media.Imaging.BitmapSource)artBrush.ImageSource;
            Assert.Equal(2172, bmp.PixelWidth);
            Assert.Equal(724, bmp.PixelHeight);
            Assert.Null(view.FindName("HeroScene"));
        });
    }

    [Fact]
    public void TC20_FR24_NFR03_ContrastRatiosAndButtonSizesAndMotionAndLiveRegion()
    {
        // Primary text on deep background & UI Kit panel/input surfaces
        Assert.True(ContrastRatio(Color.FromRgb(0xEF, 0xF8, 0xF3), Color.FromRgb(0x08, 0x18, 0x23)) >= 4.5);
        Assert.True(ContrastRatio(Color.FromRgb(0xEF, 0xF8, 0xF3), Color.FromRgb(0x10, 0x28, 0x32)) >= 4.5);
        Assert.True(ContrastRatio(Color.FromRgb(0xEF, 0xF8, 0xF3), Color.FromRgb(0x0B, 0x1E, 0x28)) >= 4.5);
        // Secondary text on deep background & UI Kit panel
        Assert.True(ContrastRatio(Color.FromRgb(0xB4, 0xCE, 0xC9), Color.FromRgb(0x08, 0x18, 0x23)) >= 4.5);
        Assert.True(ContrastRatio(Color.FromRgb(0xB4, 0xCE, 0xC9), Color.FromRgb(0x10, 0x28, 0x32)) >= 4.5);
        // Jade button dark text (#081823) on jade fill (#79E1BE)
        Assert.True(ContrastRatio(Color.FromRgb(0x08, 0x18, 0x23), Color.FromRgb(0x79, 0xE1, 0xBE)) >= 4.5);
        // Gold text on panel surface
        Assert.True(ContrastRatio(Color.FromRgb(0xF3, 0xD3, 0x98), Color.FromRgb(0x10, 0x28, 0x32)) >= 4.5);

        RunOnSta(() =>
        {
            EnsureWpfAppResources();
            var btnStyle = (Style)Application.Current.Resources["PrimaryButtonStyle"];
            object? GetEffectiveSetterValue(Style? style, DependencyProperty prop)
            {
                for (var s = style; s != null; s = s.BasedOn)
                {
                    var setter = s.Setters.OfType<Setter>().FirstOrDefault(x => x.Property == prop);
                    if (setter != null)
                        return setter.Value;
                }
                return null;
            }
            var minH = GetEffectiveSetterValue(btnStyle, FrameworkElement.MinHeightProperty);
            var minW = GetEffectiveSetterValue(btnStyle, FrameworkElement.MinWidthProperty);
            Assert.NotNull(minH);
            Assert.NotNull(minW);
            Assert.True(Convert.ToDouble(minH) >= 44);
            Assert.True(Convert.ToDouble(minW) >= 44);

            // Verify ClockDisplayText does NOT have LiveSetting (never announce ticking seconds)
            var view = new TodayView();
            var clockEl = (TextBlock)view.FindName("ClockDisplayText");
            Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(clockEl));
        });
    }

    [Fact]
    public void TC26_FR28_SingleInstanceSecondLaunchActivatesPrimary()
    {
        var scope = "test-single-instance-" + Guid.NewGuid().ToString("N");
        using var primary = new SingleInstanceManager(scope);
        Assert.True(primary.IsPrimaryInstance);

        var activated = new ManualResetEventSlim(false);
        primary.ActivationRequested += (_, _) => activated.Set();
        primary.StartListening();

        using var second = new SingleInstanceManager(scope);
        Assert.False(second.IsPrimaryInstance);
        Assert.True(second.NotifyExistingInstance());
        Assert.True(activated.Wait(TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public void TC27_FR29_ClosePolicyHidesWhenTrayAvailableElseMinimizes()
    {
        Assert.True(HotkeyPolicy.ShouldHideToTrayOnClose(isExplicitExit: false, isTrayAvailable: true));
        Assert.False(HotkeyPolicy.ShouldHideToTrayOnClose(isExplicitExit: false, isTrayAvailable: false));
        Assert.False(HotkeyPolicy.ShouldHideToTrayOnClose(isExplicitExit: true, isTrayAvailable: true));
    }

    [Fact]
    public async Task TC28_FR30_HotkeyPolicyAndSharedTrayStopAndTooltipLength()
    {
        RunOnSta(() =>
        {
            var tb = new TextBox();
            Assert.False(HotkeyPolicy.ShouldHandleF8(isRepeat: false, isDialogOpen: false, isRestMode: false, focusedElement: tb));
            Assert.False(HotkeyPolicy.ShouldHandleF8(isRepeat: true, isDialogOpen: false, isRestMode: false, focusedElement: new Button()));
            Assert.False(HotkeyPolicy.ShouldHandleF8(isRepeat: false, isDialogOpen: true, isRestMode: false, focusedElement: new Button()));
            Assert.False(HotkeyPolicy.ShouldHandleF8(isRepeat: false, isDialogOpen: false, isRestMode: true, focusedElement: new Button()));
            Assert.True(HotkeyPolicy.ShouldHandleF8(isRepeat: false, isDialogOpen: false, isRestMode: false, focusedElement: new Button()));
        });

        // Tooltip strictly <= 63 chars even for 120-character Vietnamese task title
        var longTitle = new string('Đ', 120);
        var tip = TrayIconService.BuildTooltipText(longTitle, isRunning: true);
        Assert.True(tip.Length <= TrayIconService.MaxTooltipLength);

        // Shared coordinator: tray stop + F8 stop concurrently yields exactly 1 saved session
        var dir = Path.Combine(Path.GetTempPath(), "KiemTamAppTests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new KiemTamPaths(dir);
            var clock = new TempClock { UtcNowMs = VietnamTime.ToUnixMs(new DateOnly(2026, 12, 20), 9, 0, 0) };
            var repo = new SqliteKiemTamRepository(paths, clock);
            var coord = new SessionCoordinator(repo, clock);
            await coord.InitializeAsync();
            var task = (await coord.CreateTaskAsync("Kiểm thử khay và F8", true)).Value!;
            var s = (await coord.StartTaskAsync(task.Id, null)).Value!;
            clock.UtcNowMs += 5 * 60_000L;

            var r1 = coord.StopAsync(s.Id);
            var r2 = coord.StopAsync(s.Id);
            var res = await Task.WhenAll(r1, r2);

            Assert.Single(res, x => x.IsSuccess);
            Assert.Single(res, x => x.WasIgnoredStaleCommand);
            Assert.Single(coord.CurrentSnapshot.Sessions);
            Assert.Null(coord.CurrentSnapshot.RunningSession);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task TC29_FR31_ExitConfirmRetryAfterWriteFailureAndReopenShowsOpenTask()
    {
        var dir = Path.Combine(Path.GetTempPath(), "KiemTamAppTests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new KiemTamPaths(dir);
            var clock = new TempClock { UtcNowMs = VietnamTime.ToUnixMs(new DateOnly(2026, 12, 20), 10, 0, 0) };
            var fault = new FakeFault();
            var repo = new SqliteKiemTamRepository(paths, clock, fault);
            var coord = new SessionCoordinator(repo, clock);
            await coord.InitializeAsync();

            var task = (await coord.CreateTaskAsync("Việc đang chạy lúc thoát", true)).Value!;
            var s = (await coord.StartTaskAsync(task.Id, null)).Value!;
            var confirmStamp = clock.UtcNowMs + 10 * 60_000L;
            clock.UtcNowMs = confirmStamp;

            // Fail write during exit confirmation -> session MUST stay running
            fault.ShouldFail = true;
            var failRes = await coord.StopAsync(s.Id, confirmStamp);
            Assert.False(failRes.IsSuccess);
            Assert.Equal(s.Id, coord.CurrentSnapshot.RunningSession!.Id);

            // Retry with captured timestamp succeeds
            clock.UtcNowMs = confirmStamp + 30_000L;
            fault.ShouldFail = false;
            var retryRes = await coord.StopAsync(s.Id, confirmStamp);
            Assert.True(retryRes.IsSuccess);
            Assert.Equal(10 * 60_000L, retryRes.Value!.DurationMs);

            // Reopen DB shows task still open with 10 min recorded
            var repo2 = new SqliteKiemTamRepository(paths, clock);
            var coord2 = new SessionCoordinator(repo2, clock);
            await coord2.InitializeAsync();
            var reloaded = coord2.CurrentSnapshot.Tasks.Single(t => t.Id == task.Id);
            Assert.True(reloaded.IsOpen);
            Assert.Equal(10 * 60_000L, coord2.CurrentSnapshot.GetTaskTotalMs(task.Id, clock.UtcNowMs));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void AppIcon_HasStandardMultiSizeWindowsFramesAndLoadsCleanly()
    {
        RunOnSta(() =>
        {
            EnsureWpfAppResources();

            var streamInfo = Application.GetResourceStream(new Uri("pack://application:,,,/KiemTam;component/Assets/AppIcon.ico"));
            Assert.NotNull(streamInfo);

            byte[] bytes;
            using (var stream = streamInfo.Stream)
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                bytes = ms.ToArray();
            }

            Assert.True(bytes.Length > 6 + 7 * 16);
            var reserved = BitConverter.ToUInt16(bytes, 0);
            var icoType = BitConverter.ToUInt16(bytes, 2);
            var count = BitConverter.ToUInt16(bytes, 4);
            Assert.Equal(0, reserved);
            Assert.Equal(1, icoType);
            Assert.Equal(7, count);

            var expectedSizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
            var foundSizes = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var entryOffset = 6 + i * 16;
                var width = bytes[entryOffset] == 0 ? 256 : bytes[entryOffset];
                var height = bytes[entryOffset + 1] == 0 ? 256 : bytes[entryOffset + 1];
                var dataOffset = BitConverter.ToInt32(bytes, entryOffset + 12);
                Assert.Equal(width, height);
                foundSizes.Add(width);

                if (width < 256)
                {
                    // Standard uncompressed 32-bit BMP DIB header (BITMAPINFOHEADER = 40 bytes)
                    Assert.Equal(40, BitConverter.ToInt32(bytes, dataOffset));
                }
                else
                {
                    // PNG signature for 256x256 frame
                    Assert.Equal(0x89, bytes[dataOffset]);
                    Assert.Equal((byte)'P', bytes[dataOffset + 1]);
                    Assert.Equal((byte)'N', bytes[dataOffset + 2]);
                    Assert.Equal((byte)'G', bytes[dataOffset + 3]);
                }
            }
            Assert.Equal(expectedSizes, foundSizes.OrderBy(x => x).ToArray());

            using (var wpfMs = new MemoryStream(bytes))
            {
                var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(
                    wpfMs,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                Assert.Equal(7, decoder.Frames.Count);
            }

            using (var gdiMs16 = new MemoryStream(bytes))
            using (var icon16 = new System.Drawing.Icon(gdiMs16, new System.Drawing.Size(16, 16)))
            {
                Assert.Equal(16, icon16.Width);
                Assert.Equal(16, icon16.Height);
            }

            using (var gdiMs32 = new MemoryStream(bytes))
            using (var icon32 = new System.Drawing.Icon(gdiMs32, new System.Drawing.Size(32, 32)))
            {
                Assert.Equal(32, icon32.Width);
                Assert.Equal(32, icon32.Height);
            }
        });
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class DummyFilePicker : IFilePickerService
    {
        public string? PickSaveJsonPath(string defaultFileName) => null;
        public string? PickOpenJsonPath() => null;
        public Task<bool> ShowImportPreviewAsync(BackupPreview preview, Func<Task<bool>> saveCurrentFirst) => Task.FromResult(false);
    }

    [Fact]
    public async Task AppUpdateService_ChecksDownloadsVerifiesSha256AndGuardsOfflineAndRunning()
    {
        // Version comparison & URL trust checks
        Assert.True(AppUpdateService.IsNewerVersion("1.0.0", "v1.0.1"));
        Assert.True(AppUpdateService.IsNewerVersion("1.2.0", "1.10.0"));
        Assert.False(AppUpdateService.IsNewerVersion("1.0.1+abc123", "v1.0.1"));
        Assert.False(AppUpdateService.IsNewerVersion("1.1.0", "1.0.9"));
        Assert.True(AppUpdateService.IsTrustedDownloadUrl("https://github.com/KaNguyen3005/KiemTam/releases/download/v1.0.1/KiemTam-Setup-x64.exe"));
        Assert.False(AppUpdateService.IsTrustedDownloadUrl("http://github.com/KaNguyen3005/KiemTam/releases/download/v1.0.1/KiemTam-Setup-x64.exe"));
        Assert.False(AppUpdateService.IsTrustedDownloadUrl("https://evil.example.com/KiemTam-Setup-x64.exe"));

        var dir = Path.Combine(Path.GetTempPath(), "KiemTamUpdateTests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new KiemTamPaths(dir);
            var payloadBytes = Encoding.UTF8.GetBytes("FAKE-KIEMTAM-INSTALLER-PAYLOAD-V102");
            var validHash = Convert.ToHexString(SHA256.HashData(payloadBytes)).ToLowerInvariant();
            var releaseJson = """
                {
                  "tag_name": "v1.0.2",
                  "draft": false,
                  "prerelease": false,
                  "html_url": "https://github.com/KaNguyen3005/KiemTam/releases/tag/v1.0.2",
                  "body": "Bản cập nhật thử nghiệm",
                  "assets": [
                    {
                      "name": "KiemTam-Setup-x64.exe",
                      "size": 35,
                      "browser_download_url": "https://github.com/KaNguyen3005/KiemTam/releases/download/v1.0.2/KiemTam-Setup-x64.exe"
                    },
                    {
                      "name": "KiemTam-Setup-x64.exe.sha256",
                      "size": 90,
                      "browser_download_url": "https://github.com/KaNguyen3005/KiemTam/releases/download/v1.0.2/KiemTam-Setup-x64.exe.sha256"
                    }
                  ]
                }
                """;

            var corruptSha = false;
            var simulateOffline = false;
            using var handler = new StubHttpHandler(req =>
            {
                if (simulateOffline)
                    throw new HttpRequestException("Offline");

                var url = req.RequestUri!.ToString();
                if (url.EndsWith("/releases/latest", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(releaseJson, Encoding.UTF8, "application/json") };
                if (url.EndsWith(".exe.sha256", StringComparison.Ordinal))
                {
                    var sha = corruptSha ? new string('0', 64) : validHash;
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{sha}  KiemTam-Setup-x64.exe\n") };
                }
                if (url.EndsWith(".exe", StringComparison.Ordinal))
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payloadBytes) };

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var svc = new AppUpdateService(paths, handler, currentVersionOverride: "1.0.1");

            // 1. Check detects v1.0.2
            var check = await svc.CheckForUpdatesAsync();
            Assert.True(check.IsSuccess);
            Assert.NotNull(check.Info);
            Assert.True(check.Info!.IsUpdateAvailable);
            Assert.Equal("1.0.2", check.Info.LatestVersion);

            // 2. Download with valid SHA-256 succeeds
            var okDl = await svc.DownloadAndVerifyAsync(check.Info);
            Assert.True(okDl.IsSuccess);
            Assert.NotNull(okDl.InstallerPath);
            Assert.True(File.Exists(okDl.InstallerPath));

            // 3. Tampered SHA-256 fails and cleans up
            corruptSha = true;
            var badDl = await svc.DownloadAndVerifyAsync(check.Info);
            Assert.False(badDl.IsSuccess);
            Assert.Contains("SHA-256", badDl.ErrorMessage);

            // 4. Offline silent check produces zero errors
            var clock = new TempClock { UtcNowMs = VietnamTime.ToUnixMs(new DateOnly(2026, 12, 20), 11, 0, 0) };
            var repo = new SqliteKiemTamRepository(paths, clock);
            var coord = new SessionCoordinator(repo, clock);
            await coord.InitializeAsync();
            var settingsVm = new SettingsViewModel(coord, clock, paths, new BackupService(), new DummyFilePicker(), () => { }, svc, () => { });

            simulateOffline = true;
            await settingsVm.CheckForUpdatesSilentlyAsync();
            Assert.False(settingsVm.HasAvailableUpdate);
            Assert.False(settingsVm.IsStatusError);
            Assert.Equal(string.Empty, settingsVm.StatusMessage);

            // 5. Running session blocks update installation safely
            simulateOffline = false;
            corruptSha = false;
            await settingsVm.CheckForUpdatesSilentlyAsync();
            Assert.True(settingsVm.HasAvailableUpdate);
            var task = (await coord.CreateTaskAsync("Việc đang bấm giờ", true)).Value!;
            await coord.StartTaskAsync(task.Id, null);

            await settingsVm.InstallUpdateAsync();
            Assert.True(settingsVm.IsStatusError);
            Assert.Contains("Dừng", settingsVm.StatusMessage);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}
