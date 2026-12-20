using System.Windows;
using KiemTam.App.ViewModels;
using KiemTam.App.Views.Dialogs;
using KiemTam.Core.Clock;
using KiemTam.Core.Models;
using KiemTam.Core.Services;
using Microsoft.Win32;

namespace KiemTam.App.Infrastructure;

public sealed class AppDialogServices : IAppDialogs, IFilePickerService
{
    private readonly Func<Window> _getOwner;
    private readonly ISessionCoordinator _coordinator;
    private readonly IClock _clock;

    public bool IsModalOpen { get; private set; }

    public AppDialogServices(Func<Window> getOwner, ISessionCoordinator coordinator, IClock clock)
    {
        _getOwner = getOwner;
        _coordinator = coordinator;
        _clock = clock;
    }

    public Task<bool> ShowEditRunningEndAsync(string taskTitle, long startMs, string sessionId)
    {
        var dialog = new EditSessionDialog(_coordinator, _clock, taskTitle, sessionId, startMs, null, isRunningMode: true)
        {
            Owner = _getOwner()
        };
        return Task.FromResult(ShowTrackedDialog(dialog) == true && dialog.DidSave);
    }

    public Task<bool> ShowEditClosedSessionAsync(string taskTitle, SessionRecord session)
    {
        var dialog = new EditSessionDialog(_coordinator, _clock, taskTitle, session.Id, session.StartMs, session.EndMs, isRunningMode: false)
        {
            Owner = _getOwner()
        };
        return Task.FromResult(ShowTrackedDialog(dialog) == true && dialog.DidSave);
    }

    public Task<bool> ShowDeleteSessionConfirmAsync(string taskTitle, SessionRecord session)
    {
        var dialog = new DeleteSessionDialog(taskTitle, session)
        {
            Owner = _getOwner()
        };
        return Task.FromResult(ShowTrackedDialog(dialog) == true && dialog.Confirmed);
    }

    public Task ShowMessageAsync(string title, string message)
    {
        IsModalOpen = true;
        try
        {
            MessageBox.Show(_getOwner(), message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            IsModalOpen = false;
        }
        return Task.CompletedTask;
    }

    public string? PickSaveJsonPath(string defaultFileName)
    {
        IsModalOpen = true;
        try
        {
            var dlg = new SaveFileDialog
            {
                Title = "Chọn nơi lưu bản sao Kiếm Tâm",
                Filter = "Tệp bản sao JSON (*.json)|*.json",
                DefaultExt = ".json",
                FileName = defaultFileName,
                AddExtension = true
            };
            return dlg.ShowDialog(_getOwner()) == true ? dlg.FileName : null;
        }
        finally
        {
            IsModalOpen = false;
        }
    }

    public string? PickOpenJsonPath()
    {
        IsModalOpen = true;
        try
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp bản sao Kiếm Tâm",
                Filter = "Tệp bản sao JSON (*.json)|*.json|Tất cả tệp (*.*)|*.*",
                CheckFileExists = true
            };
            return dlg.ShowDialog(_getOwner()) == true ? dlg.FileName : null;
        }
        finally
        {
            IsModalOpen = false;
        }
    }

    public Task<bool> ShowImportPreviewAsync(BackupPreview preview, Func<Task<bool>> saveCurrentFirst)
    {
        var dialog = new ImportPreviewDialog(preview, saveCurrentFirst)
        {
            Owner = _getOwner()
        };
        return Task.FromResult(ShowTrackedDialog(dialog) == true && dialog.Confirmed);
    }

    public bool ShowExitConfirm(string taskTitle, string sessionId)
    {
        var dialog = new ExitConfirmDialog(_coordinator, _clock, taskTitle, sessionId)
        {
            Owner = _getOwner()
        };
        return ShowTrackedDialog(dialog) == true && dialog.CanExitNow;
    }

    private bool? ShowTrackedDialog(Window dialog)
    {
        IsModalOpen = true;
        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            IsModalOpen = false;
        }
    }
}
