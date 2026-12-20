using System.Windows;
using KiemTam.App.Infrastructure;
using KiemTam.Core.Clock;
using KiemTam.Core.Data;
using KiemTam.Core.Services;
using KiemTam.Core.Time;

namespace KiemTam.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;

    private AppPage _activePage = AppPage.Today;
    private string _announcementText = string.Empty;
    private bool _isRunning;
    private string _miniBarTaskTitle = string.Empty;
    private string _miniBarClockText = "00:00:00";

    public MainViewModel(
        ISessionCoordinator coordinator,
        IClock clock,
        KiemTamPaths paths,
        StatisticsService stats,
        BackupService backupService,
        IAppDialogs dialogs,
        IFilePickerService filePicker,
        Action requestExit,
        Action triggerStartEffect,
        Action triggerCompleteEffect,
        IAppUpdateService? updateService = null,
        Action? requestExitForUpdate = null)
    {
        _coordinator = coordinator;
        _clock = clock;

        Today = new TodayViewModel(coordinator, clock, dialogs, Announce, triggerStartEffect, triggerCompleteEffect);
        TaskBank = new TaskBankViewModel(coordinator, clock, dialogs, Announce, triggerStartEffect, triggerCompleteEffect);
        Journal = new JournalViewModel(coordinator, clock, stats, dialogs);
        Settings = new SettingsViewModel(coordinator, clock, paths, backupService, filePicker, requestExit, updateService, requestExitForUpdate);

        NavigateCommand = new RelayCommand(p =>
        {
            if (p is string s && Enum.TryParse<AppPage>(s, out var page))
                ActivePage = page;
            else if (p is AppPage pg)
                ActivePage = pg;
        });

        StopFromMiniBarCommand = new AsyncRelayCommand(Today.StopRunningAsync, () => IsRunning);
        UpdateFromBannerCommand = new AsyncRelayCommand(async () =>
        {
            ActivePage = AppPage.Settings;
            await Settings.InstallUpdateAsync();
        });
    }

    public TodayViewModel Today { get; }
    public TaskBankViewModel TaskBank { get; }
    public JournalViewModel Journal { get; }
    public SettingsViewModel Settings { get; }

    public RelayCommand NavigateCommand { get; }
    public AsyncRelayCommand StopFromMiniBarCommand { get; }
    public AsyncRelayCommand UpdateFromBannerCommand { get; }

    public AppPage ActivePage
    {
        get => _activePage;
        set
        {
            if (SetProperty(ref _activePage, value))
            {
                OnPropertyChanged(nameof(IsTodayPage));
                OnPropertyChanged(nameof(IsTaskBankPage));
                OnPropertyChanged(nameof(IsJournalPage));
                OnPropertyChanged(nameof(IsSettingsPage));
                OnPropertyChanged(nameof(ShowMiniRunningBar));
            }
        }
    }

    public bool IsTodayPage => _activePage == AppPage.Today;
    public bool IsTaskBankPage => _activePage == AppPage.TaskBank;
    public bool IsJournalPage => _activePage == AppPage.Journal;
    public bool IsSettingsPage => _activePage == AppPage.Settings;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(ShowMiniRunningBar));
                StopFromMiniBarCommand.RaiseCanExecuteChanged();
            }
        }
    }

    // SRS §04: other screens keep a small running bar showing task title, elapsed clock, and Stop button
    public bool ShowMiniRunningBar => _isRunning && _activePage != AppPage.Today;

    public string MiniBarTaskTitle
    {
        get => _miniBarTaskTitle;
        private set => SetProperty(ref _miniBarTaskTitle, value);
    }

    public string MiniBarClockText
    {
        get => _miniBarClockText;
        private set => SetProperty(ref _miniBarClockText, value);
    }

    // NFR-03: Polite live region ONLY announces state transitions, never ticking seconds.
    public string AnnouncementText
    {
        get => _announcementText;
        private set => SetProperty(ref _announcementText, value);
    }

    public bool EffectiveReduceMotion =>
        _coordinator.CurrentSnapshot.Settings.ReduceMotion || !SystemParameters.ClientAreaAnimation;

    public void RefreshAll()
    {
        var snap = _coordinator.CurrentSnapshot;
        IsRunning = snap.RunningSession != null;
        MiniBarTaskTitle = snap.RunningTask?.Title ?? string.Empty;
        UpdateMiniClock(snap);

        Today.RefreshFromSnapshot(snap);
        TaskBank.RefreshFromSnapshot(snap);
        Journal.RefreshFromSnapshot(snap, checkDayRollover: true);
        Settings.RefreshFromSnapshot();
    }

    public void OnTick()
    {
        Today.UpdateClockTick();
        Journal.UpdateLiveTick();
        UpdateMiniClock(_coordinator.CurrentSnapshot);
    }

    public void Announce(string message)
    {
        AnnouncementText = string.Empty;
        AnnouncementText = message;
    }

    private void UpdateMiniClock(Core.Models.SessionServiceSnapshot snap)
    {
        if (snap.RunningSession == null)
        {
            MiniBarClockText = "00:00:00";
            return;
        }
        var elapsed = _clock.UtcNowMs - snap.RunningSession.StartMs;
        MiniBarClockText = DurationFormatter.FormatClock(elapsed);
    }
}
