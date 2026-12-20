using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KiemTam.App.Infrastructure;
using KiemTam.App.ViewModels;
using KiemTam.App.Views.Controls;
using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Services;

namespace KiemTam.App.Views;

public partial class MainWindow : Window
{
    public const double CompactBreakpointDip = 960;

    private readonly ISessionCoordinator _coordinator;
    private readonly SqliteKiemTamRepository _repository;
    private readonly IClock _clock;
    private readonly TrayIconService _tray;
    private readonly AppDialogServices _dialogs;
    private readonly AppUpdateService _updateService;
    private readonly DispatcherTimer _tickTimer;
    private readonly MainViewModel _viewModel;
    private bool _hasSeenTrayCloseHint;
    private bool _isExplicitExit;
    private bool _isClosingForExit;
    private bool _isReloading;

    public MainViewModel ViewModel => _viewModel;

    public MainWindow(
        ISessionCoordinator coordinator,
        SqliteKiemTamRepository repository,
        KiemTamPaths paths,
        IClock clock,
        StatisticsService stats,
        BackupService backupService,
        TrayIconService tray,
        bool enableAutoUpdateCheck = true)
    {
        InitializeComponent();

        _coordinator = coordinator;
        _repository = repository;
        _clock = clock;
        _tray = tray;

        _dialogs = new AppDialogServices(() => this, _coordinator, _clock);
        _updateService = new AppUpdateService(paths);

        _viewModel = new MainViewModel(
            _coordinator,
            _clock,
            paths,
            stats,
            backupService,
            _dialogs,
            _dialogs,
            requestExit: () => _ = RequestExitAsync(),
            triggerStartEffect: TriggerStartEffect,
            triggerCompleteEffect: TriggerCompleteEffect,
            updateService: _updateService,
            requestExitForUpdate: ExitImmediatelyForUpdate);

        DataContext = _viewModel;

        // Wire QuickStatsPanel into TodayView right column (60% / 40%)
        var quickStats = new QuickStatsPanel { DataContext = _viewModel.Journal };
        TodayPage.SetSideStatsContent(quickStats);

        // Apply saved window bounds & tray hint flag
        var placement = _repository.LoadWindowPlacement();
        _hasSeenTrayCloseHint = placement.HasSeenTrayCloseHint;
        WindowPlacementService.ApplyToWindow(this, placement);

        // Subscribe to shared session state changes
        _coordinator.StateChanged += OnSessionStateChanged;

        // Refresh initial UI & tray state
        _viewModel.RefreshAll();
        _tray.UpdateFromSnapshot(_coordinator.CurrentSnapshot);
        ApplyResponsiveLayout();

        // 1-second timer only refreshes display from clock - never accumulates duration (FR-13)
        _tickTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _tickTimer.Tick += (_, _) => _viewModel.OnTick();
        _tickTimer.Start();

        if (enableAutoUpdateCheck)
        {
            _updateService.CleanupOldInstallers();
            Loaded += (_, _) => _ = ScheduleSilentUpdateCheckAsync();
        }
    }

    public void RestoreAndActivate()
    {
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();

        _ = ReloadStateSafeAsync("activate");
    }

    public Task RequestExitAsync()
    {
        if (_isClosingForExit)
            return Task.CompletedTask;

        var snap = _coordinator.CurrentSnapshot;
        if (snap.RunningSession != null && snap.RunningTask != null)
        {
            RestoreAndActivate();
            var canExit = _dialogs.ShowExitConfirm(snap.RunningTask.Title, snap.RunningSession.Id);
            if (!canExit)
                return Task.CompletedTask;
        }

        _isExplicitExit = true;
        _isClosingForExit = true;
        SaveCurrentPlacement();
        _tickTimer.Stop();
        _coordinator.StateChanged -= OnSessionStateChanged;
        _tray.Dispose();
        Close();
        Application.Current.Shutdown();
        return Task.CompletedTask;
    }

    public void PrepareForSystemShutdown()
    {
        _isExplicitExit = true;
        _isClosingForExit = true;
        SaveCurrentPlacement();
        _tickTimer.Stop();
        _coordinator.StateChanged -= OnSessionStateChanged;
        _tray.Dispose();
    }

    public void ExitImmediatelyForUpdate()
    {
        if (_isClosingForExit)
            return;

        PrepareForSystemShutdown();
        Close();
        Application.Current.Shutdown();
    }

    private async Task ScheduleSilentUpdateCheckAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (_isClosingForExit)
                return;
            await _viewModel.Settings.CheckForUpdatesSilentlyAsync();
        }
        catch
        {
            // Ignore background startup update failures.
        }
    }

    public void ApplyResponsiveLayoutForWidth(double widthDip)
    {
        var isCompact = widthDip < CompactBreakpointDip;
        TodayPage.ApplyResponsiveLayout(isCompact, Math.Max(320, widthDip - 48));

        // Tighten tab spacing gently on narrow windows
        double tabGap = isCompact ? 16 : 28;
        for (int i = 0; i < NavTabsPanel.Children.Count - 1; i++)
        {
            if (NavTabsPanel.Children[i] is FrameworkElement fe)
                fe.Margin = new Thickness(0, 0, tabGap, 0);
        }
    }

    private void ApplyResponsiveLayout()
    {
        var width = ActualWidth > 0 ? ActualWidth : Width;
        ApplyResponsiveLayoutForWidth(width);
    }

    private void TriggerStartEffect()
    {
        Dispatcher.BeginInvoke(() =>
        {
            TodayPage.PlayStartGlow(_viewModel.EffectiveReduceMotion);
        });
    }

    private void TriggerCompleteEffect()
    {
        Dispatcher.BeginInvoke(() =>
        {
            TodayPage.PlayCompleteSweep(_viewModel.EffectiveReduceMotion);
        });
    }

    private void OnSessionStateChanged(object? sender, SessionStateChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _viewModel.RefreshAll();
            _tray.UpdateFromSnapshot(e.Snapshot);
        });
    }

    private async Task ReloadStateSafeAsync(string reason)
    {
        if (_isReloading || _isClosingForExit)
            return;

        _isReloading = true;
        try
        {
            await _coordinator.ReloadFromStorageAsync(reason);
        }
        catch
        {
            // Keep displaying latest in-memory state if transient read error occurs.
        }
        finally
        {
            _isReloading = false;
        }
    }

    private void SaveCurrentPlacement()
    {
        try
        {
            var placement = WindowPlacementService.CaptureFromWindow(this, _hasSeenTrayCloseHint);
            _repository.SaveWindowPlacement(placement);
        }
        catch
        {
            // Do not crash on closing if placement write fails.
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout();
    }

    private void OnWindowActivated(object sender, EventArgs e)
    {
        if (!_isClosingForExit && IsLoaded)
            _ = ReloadStateSafeAsync("window_activated");
    }

    private void OnWindowClosing(object sender, CancelEventArgs e)
    {
        SaveCurrentPlacement();

        if (_isExplicitExit)
        {
            _tickTimer.Stop();
            return;
        }

        // FR-29: X / Alt+F4 hides to system tray (even while running), or minimizes if tray unavailable.
        if (HotkeyPolicy.ShouldHideToTrayOnClose(_isExplicitExit, _tray.IsTrayAvailable))
        {
            e.Cancel = true;
            Hide();

            if (!_hasSeenTrayCloseHint)
            {
                _hasSeenTrayCloseHint = true;
                SaveCurrentPlacement();
                _tray.ShowFirstHideBalloon();
            }
        }
        else
        {
            e.Cancel = true;
            WindowState = WindowState.Minimized;
        }
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // FR-30: Ctrl+N opens/focuses quick task input
        if (e.Key == Key.N && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (_dialogs.IsModalOpen)
                return;

            e.Handled = true;
            if (_viewModel.Today.IsRestMode)
                _viewModel.Today.ExitRestMode();
            _viewModel.ActivePage = AppPage.Today;
            await Dispatcher.BeginInvoke(() => TodayPage.FocusQuickAdd(), DispatcherPriority.Input);
            return;
        }

        // FR-30: F8 stops running session or starts primary task if available
        if (e.Key == Key.F8)
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            var allow = HotkeyPolicy.ShouldHandleF8(
                isRepeat: e.IsRepeat,
                isDialogOpen: _dialogs.IsModalOpen,
                isRestMode: _viewModel.Today.IsRestMode,
                focusedElement: focused);

            if (!allow)
                return;

            e.Handled = true;
            if (_viewModel.Today.IsRunning)
                await _viewModel.Today.StopRunningAsync();
            else if (_viewModel.Today.HasPrimaryTask)
                await _viewModel.Today.StartOrResumePrimaryAsync();
        }
    }
}
