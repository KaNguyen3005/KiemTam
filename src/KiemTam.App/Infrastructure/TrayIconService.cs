using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using KiemTam.Core.Models;
using KiemTam.Core.Services;

namespace KiemTam.App.Infrastructure;

public sealed class TrayIconService : IDisposable
{
    public const int MaxTooltipLength = 63;

    private NotifyIcon? _notifyIcon;
    private ToolStripMenuItem? _openItem;
    private ToolStripMenuItem? _stopItem;
    private ToolStripMenuItem? _exitItem;
    private Icon? _loadedIcon;

    public event EventHandler? OpenRequested;
    public event EventHandler? StopRequested;
    public event EventHandler? ExitRequested;

    public bool IsTrayAvailable { get; private set; }
    public string CurrentTooltip { get; private set; } = "Kiếm Tâm · Sẵn sàng";
    public bool IsStopMenuVisible => _stopItem?.Visible ?? false;

    public void Initialize()
    {
        try
        {
            _loadedIcon = LoadAppIcon();
            var menu = new ContextMenuStrip
            {
                BackColor = Color.FromArgb(16, 45, 56),
                ForeColor = Color.FromArgb(239, 248, 243),
                ShowImageMargin = false
            };

            _openItem = new ToolStripMenuItem("Mở Kiếm Tâm");
            _openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

            _stopItem = new ToolStripMenuItem("Dừng")
            {
                Visible = false,
                Enabled = false
            };
            _stopItem.Click += (_, _) => StopRequested?.Invoke(this, EventArgs.Empty);

            _exitItem = new ToolStripMenuItem("Thoát");
            _exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

            menu.Items.Add(_openItem);
            menu.Items.Add(_stopItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_exitItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = _loadedIcon,
                Text = CurrentTooltip,
                ContextMenuStrip = menu,
                Visible = true
            };

            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    OpenRequested?.Invoke(this, EventArgs.Empty);
            };
            _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

            IsTrayAvailable = true;
        }
        catch
        {
            IsTrayAvailable = false;
            Dispose();
        }
    }

    public void UpdateFromSnapshot(SessionServiceSnapshot snapshot)
    {
        var isRunning = snapshot.RunningSession != null && snapshot.RunningTask != null;
        var tooltip = BuildTooltipText(isRunning ? snapshot.RunningTask!.Title : null, isRunning);
        CurrentTooltip = tooltip;

        if (_notifyIcon != null)
            _notifyIcon.Text = tooltip;

        if (_stopItem != null)
        {
            _stopItem.Visible = isRunning;
            _stopItem.Enabled = isRunning;
            _stopItem.Text = isRunning ? "Dừng" : "Dừng";
        }
    }

    public void ShowFirstHideBalloon()
    {
        if (_notifyIcon == null || !IsTrayAvailable)
            return;

        try
        {
            _notifyIcon.BalloonTipTitle = "Kiếm Tâm đang ở khay hệ thống";
            _notifyIcon.BalloonTipText = "Bấm biểu tượng Kiếm Tâm cạnh đồng hồ Windows để mở lại. Bấm chuột phải và chọn Thoát để tắt hẳn.";
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(5000);
        }
        catch
        {
            // Ignore shell balloon failures.
        }
    }

    public ContextMenuStrip? GetContextMenuForInspection() => _notifyIcon?.ContextMenuStrip;

    public static string BuildTooltipText(string? taskTitle, bool isRunning)
    {
        var raw = isRunning && !string.IsNullOrWhiteSpace(taskTitle)
            ? $"Kiếm Tâm · Đang chạy: {taskTitle.Trim()}"
            : "Kiếm Tâm · Sẵn sàng";

        if (raw.Length <= MaxTooltipLength)
            return raw;

        return raw[..(MaxTooltipLength - 1)] + "…";
    }

    internal static Icon LoadAppIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/AppIcon.ico"));
            if (streamInfo != null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream, SystemInformation.SmallIconSize);
            }
        }
        catch
        {
            // Fallback below
        }

        try
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null)
                    return extracted;
            }
        }
        catch
        {
            // Fallback below
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
        _loadedIcon?.Dispose();
        _loadedIcon = null;
    }
}
