using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Barbarian.Core;
using Microsoft.Win32;
using Velopack;
using Velopack.Sources;
using Forms = System.Windows.Forms;

namespace Barbarian.Desktop;

internal sealed class WindowsServices : IDesktopIntegration, IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string RepositoryUrl = "https://github.com/attixray/Barbarian";
    private readonly UserSettings _settings;
    private readonly SettingsStore _store;
    private readonly BuildRunner _runner;
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly UpdateManager _updates = new(new GithubSource(RepositoryUrl, null, false));
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<(BuildOutcome?, bool), Icon> _icons = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.NotifyIcon _tray = new();
    private MainWindow? _main;
    private BuildRun? _lastRun;
    private string _updateEnglish = "Ready";
    private string _updateHungarian = "Kész";
    private bool _checking;
    private bool _exiting;
    private bool _restarting;
    private bool _disposed;
    private DateTimeOffset _nextCheck = DateTimeOffset.UtcNow;

    public WindowsServices(UserSettings settings, SettingsStore store, BuildRunner runner, IClassicDesktopStyleApplicationLifetime desktop)
    {
        _settings = settings;
        _store = store;
        _runner = runner;
        _desktop = desktop;
    }

    private string T(string en, string hu) => _settings.Language == AppLanguage.Hungarian ? hu : en;

    public string Version => _updates.CurrentVersion?.ToString() ??
        typeof(WindowsServices).Assembly.GetName().Version?.ToString(3) ?? "—";
    public string UpdateStatus => T(_updateEnglish, _updateHungarian);
    public bool CanRestartToUpdate => _updates.IsInstalled && _updates.UpdatePendingRestart is not null &&
        _runner.ActiveRun is null && !_runner.MaintenanceActive && !_restarting;
    public event Action? UpdateStateChanged;

    public void Attach(MainWindow main)
    {
        _main = main;
        _runner.RunStarted += OnStarted;
        _runner.RunFinished += OnFinished;
        main.ExitRequested += RequestExit;
        main.PreferencesChanged += RefreshPreferences;
        _tray.ContextMenuStrip = _menu;
        _menu.Opening += (_, _) => RefreshMenu();
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ShowWindow();
        };
        _tray.BalloonTipClicked += (_, _) => ShowWindow();
        RefreshMenu();
        RefreshTray();
        _tray.Visible = true;
        _timer.Tick += (_, _) =>
        {
            RefreshTray();
            if (_updates.IsInstalled && DateTimeOffset.UtcNow >= _nextCheck)
            {
                _nextCheck = DateTimeOffset.UtcNow.AddHours(8);
                _ = CheckForUpdatesAsync();
            }
        };
        _timer.Start();
    }

    private void RefreshPreferences()
    {
        RefreshMenu();
        RefreshTray();
        UpdateStateChanged?.Invoke();
    }

    private void RefreshMenu()
    {
        while (_menu.Items.Count > 0) _menu.Items[0].Dispose();
        AddMenuItem(T("Open Barbarian", "Barbarian megnyitása"), ShowWindow);
        AddMenuItem(T("Stop build", "Build leállítása"), () => _runner.ActiveRun?.Stop()).Enabled = _runner.ActiveRun is not null;
        if (CanRestartToUpdate) AddMenuItem(T("Restart to update", "Újraindítás a frissítéshez"), RestartToUpdate);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        AddMenuItem(T("Exit", "Kilépés"), RequestExit);
    }

    private Forms.ToolStripItem AddMenuItem(string label, Action invoke) =>
        _menu.Items.Add(label, null, (_, _) => Dispatcher.UIThread.Post(invoke));

    private void ShowWindow()
    {
        var failure = _lastRun?.Outcome == BuildOutcome.Failed;
        _lastRun = null;
        _main?.RestoreFromTray(failure);
        RefreshTray();
    }

    private void OnStarted(BuildRun run) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed) return;
        if (ReferenceEquals(_runner.LatestRun, run)) _lastRun = run;
        RefreshTray();
        UpdateStateChanged?.Invoke();
    });

    private void OnFinished(BuildRun run) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed) return;
        if (ReferenceEquals(_runner.LatestRun, run)) _lastRun = run;
        RefreshTray();
        UpdateStateChanged?.Invoke();
        bool notify = _settings.Notifications == NotificationMode.AllCompletions ||
            (_settings.Notifications == NotificationMode.FailuresOnly && run.Outcome == BuildOutcome.Failed);
        if (notify)
        {
            var icon = run.Outcome == BuildOutcome.Failed ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Info;
            _tray.ShowBalloonTip(5000, "Barbarian", Describe(run), icon);
        }
    });

    private string Describe(BuildRun run)
    {
        var elapsed = run.Elapsed;
        string status = run.Outcome switch
        {
            BuildOutcome.Running => T("Building", "Build fut") + $" {elapsed:hh\\:mm\\:ss}",
            BuildOutcome.Succeeded => T("Succeeded", "Sikeres"),
            BuildOutcome.Failed => T("Failed", "Sikertelen"),
            _ => T("Canceled", "Megszakítva")
        };
        return $"{run.Context.ProfileName} · {status}";
    }

    private void RefreshTray()
    {
        var run = _runner.ActiveRun ?? _lastRun;
        bool alternate = run?.Outcome == BuildOutcome.Running && DateTime.Now.Second % 2 == 1;
        var key = (run?.Outcome, alternate);
        if (!_icons.TryGetValue(key, out var icon))
        {
            icon = TrayArtwork.Create(key.Item1, alternate);
            _icons[key] = icon;
        }
        if (_tray.Icon != icon) _tray.Icon = icon;
        string label = run is null ? "Barbarian" : "Barbarian · " + Describe(run);
        if (label.Length > 63) label = label[..62] + "…";
        if (_tray.Text != label) _tray.Text = label;
    }

    public void ApplyStartupPreference(bool enabled)
    {
        if (!enabled) { RemoveSignInEntry(); return; }
        // Velopack replaces the files in "current" in place on Windows.
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException(T("Executable path unavailable.", "A program útvonala nem érhető el."));
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        key.SetValue("Barbarian", $"\"{executable}\" --tray", RegistryValueKind.String);
    }

    internal static void RemoveSignInEntry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
        key?.DeleteValue("Barbarian", false);
    }

    public async Task CheckForUpdatesAsync()
    {
        if (_checking || _disposed || _restarting) return;
        if (!_updates.IsInstalled)
        {
            SetUpdate("Install Barbarian with Setup.exe to receive updates.", "A frissítés a Setup.exe-vel telepített példányban érhető el.");
            return;
        }
        _checking = true;
        try
        {
            if (_updates.UpdatePendingRestart is null)
            {
                SetUpdate("Checking for updates…", "Frissítések keresése…");
                var release = await _updates.CheckForUpdatesAsync();
                if (release is null)
                {
                    SetUpdate("You have the latest version.", "A legfrissebb verzió van telepítve.");
                    return;
                }
                SetUpdate("Downloading update…", "Frissítés letöltése…");
                await _updates.DownloadUpdatesAsync(release, null, _shutdown.Token);
            }
            if (_updates.UpdatePendingRestart?.Version.ToString() == _settings.LastAttemptedUpdateVersion &&
                _settings.LastAttemptedUpdateVersion is not null)
                ReportPendingRetry();
            else
                SetUpdate("Update ready. Restart when idle.", "Frissítés letöltve. A művelet befejezése után újraindítható.");
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { }
        catch (Exception ex)
        {
            SetUpdate("Update check failed. " + ex.Message, "A frissítés ellenőrzése sikertelen. " + ex.Message);
        }
        finally { _checking = false; }
    }

    private void SetUpdate(string english, string hungarian)
    {
        _updateEnglish = english;
        _updateHungarian = hungarian;
        if (!_disposed) UpdateStateChanged?.Invoke();
    }

    public void RestartToUpdate()
    {
        if (CanRestartToUpdate) ApplyUpdate(_main?.IsVisible == false);
    }

    public bool ApplyDeferredUpdate(bool startHidden)
    {
        if (!_updates.IsInstalled) return false;
        if (_settings.LastAttemptedUpdateVersion == Version)
        {
            _settings.LastAttemptedUpdateVersion = null;
            try { _store.Save(_settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetUpdate("Updated. Could not save preferences. " + ex.Message,
                    "Frissítve. A beállítások mentése sikertelen. " + ex.Message);
            }
        }
        if (!CanRestartToUpdate) return false;
        var pendingVersion = _updates.UpdatePendingRestart?.Version.ToString();
        if (pendingVersion == _settings.LastAttemptedUpdateVersion)
        {
            ReportPendingRetry();
            return false;
        }
        return ApplyUpdate(startHidden);
    }

    private void ReportPendingRetry() => SetUpdate("The last update did not finish. Choose Restart to update to retry.",
        "Az előző frissítés nem fejeződött be. Az újraindítással újra próbálhatja.");

    private bool ApplyUpdate(bool startHidden)
    {
        if (_updates.UpdatePendingRestart is not { } pending || _runner.ActiveRun is not null || _runner.MaintenanceActive) return false;
        _restarting = true;
        try
        {
            _settings.LastAttemptedUpdateVersion = pending.Version.ToString();
            _main?.SaveSession();
            _store.Save(_settings);
            _updates.ApplyUpdatesAndRestart(pending, startHidden ? ["--tray"] : []);
            return true;
        }
        catch (Exception ex)
        {
            _restarting = false;
            SetUpdate("Could not apply update. " + ex.Message, "A frissítés telepítése sikertelen. " + ex.Message);
            return false;
        }
    }

    private async void RequestExit()
    {
        if (_exiting || _main is null) return;
        _exiting = true;
        try
        {
            if (_runner.ActiveRun is { } run)
            {
                _main.RestoreFromTray();
                if (!await _main.ConfirmStopAndExitAsync()) return;
                run.Stop();
                await run.Completion;
            }
            _main.IsEnabled = false;
            await _runner.WaitForMaintenanceAsync();
            _main.SaveSession();
            _main.ForceClose();
            _desktop.Shutdown();
        }
        finally { _exiting = false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runner.RunStarted -= OnStarted;
        _runner.RunFinished -= OnFinished;
        _timer.Stop();
        _shutdown.Cancel();
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
        _shutdown.Dispose();
    }
}

internal static class TrayArtwork
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon Create(BuildOutcome? state, bool alternate)
    {
        using var stream = typeof(TrayArtwork).Assembly.GetManifestResourceStream("Barbarian.Icon")!;
        using var glyph = new Icon(stream, new Size(32, 32));
        if (state is null) return (Icon)glyph.Clone();
        using var bitmap = glyph.ToBitmap();
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var back = new SolidBrush(Color.FromArgb(36, 36, 36));
            g.FillEllipse(back, 14, 14, 18, 18);
            Color color = state switch
            {
                BuildOutcome.Failed => Color.Salmon,
                BuildOutcome.Succeeded => Color.PaleGreen,
                BuildOutcome.Running => Color.Orange,
                _ => Color.Silver
            };
            using var pen = new Pen(color, 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            switch (state)
            {
                case BuildOutcome.Running: g.DrawArc(pen, 17, 17, 12, 12, alternate ? 180 : 0, 245); break;
                case BuildOutcome.Succeeded: g.DrawLines(pen, new Point[] { new(17, 23), new(21, 27), new(28, 19) }); break;
                case BuildOutcome.Failed: g.DrawLine(pen, 23, 18, 23, 24); g.DrawLine(pen, 23, 28, 23, 28.5f); break;
                default: g.DrawRectangle(pen, 19, 19, 8, 8); break;
            }
        }
        var handle = bitmap.GetHicon();
        try { using var borrowed = Icon.FromHandle(handle); return (Icon)borrowed.Clone(); }
        finally { DestroyIcon(handle); }
    }
}
