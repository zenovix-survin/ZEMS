using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent;

/// <summary>
/// An invisible WinForms form that owns the system-tray icon.
/// No visible window is shown to the employee; only the tray icon exists.
/// The icon informs the employee that monitoring is active (privacy transparency).
/// </summary>
internal sealed class TrayForm : Form
{
    private readonly ClientAgentConfig _config;
    private readonly CancellationTokenSource _cts;
    private readonly ILogger _logger;
    private NotifyIcon? _notifyIcon;
    private ContextMenuStrip? _menu;
    private ToolStripMenuItem? _liveStatusItem;

    public TrayForm(
        ClientAgentConfig config,
        CancellationTokenSource cts,
        ILogger logger)
    {
        _config = config;
        _cts = cts;
        _logger = logger;

        // Hide this form entirely — it only exists to own the message loop.
        ShowInTaskbar = false;
        WindowState = FormWindowState.Minimized;
        Opacity = 0;
        FormBorderStyle = FormBorderStyle.None;
        Size = new System.Drawing.Size(1, 1);

        if (config.ShowTrayIcon)
        {
            InitializeTrayIcon();
        }
    }

    public void SetLiveScreenStatus(string statusText)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)(() => SetLiveScreenStatus(statusText))); } catch (InvalidOperationException) { }
            return;
        }

        if (_menu == null)
            InitializeTrayIcon();

        if (_liveStatusItem == null)
        {
            _liveStatusItem = new ToolStripMenuItem(statusText) { Enabled = false };
            _menu!.Items.Insert(0, _liveStatusItem);
        }
        else
        {
            _liveStatusItem.Text = statusText;
        }

        if (_notifyIcon != null)
        {
            var tooltip = $"ZEMS — {statusText}";
            _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
        }
    }

    private void InitializeTrayIcon()
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Biometric Monitoring — Active").Enabled = false;
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("About", null, OnAboutClick);
        _menu.Items.Add("Exit", null, OnExitClick);

        _notifyIcon = new NotifyIcon
        {
            Text = "Biometric Employee Monitoring",
            // Use a system icon as placeholder; replace with custom .ico in production.
            Icon = SystemIcons.Shield,
            ContextMenuStrip = _menu,
            Visible = true
        };
    }

    public void ShowStartupNotification()
    {
        _notifyIcon?.ShowBalloonTip(
            timeout: 5000,
            tipTitle: "Biometric Monitoring Active",
            tipText: "Your work session is being monitored per company policy.",
            tipIcon: ToolTipIcon.Info);
    }

    private void OnAboutClick(object? sender, EventArgs e)
    {
        MessageBox.Show(
            "Biometric ClientAgent v1.0\n" +
            "This application monitors application usage and captures screenshots\n" +
            "as part of your company's employee monitoring policy.",
            "About Biometric Agent",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void OnExitClick(object? sender, EventArgs e)
    {
        _logger.LogInformation("Employee requested agent exit via tray icon.");
        _notifyIcon?.Dispose();
        _cts.Cancel();
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _notifyIcon?.Dispose();
            _menu?.Dispose();
        }
        base.Dispose(disposing);
    }
}
