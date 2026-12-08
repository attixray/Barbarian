using System.Security.Principal;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Barbarian.Core;
using Velopack;

namespace Barbarian.Desktop;

internal static class Program
{
    internal static EventWaitHandle? Activation { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [ProfileTerminal.HelperSwitch, "cmd" or "powershell"])
            return ProfileTerminal.StartShell(args[1] == "cmd");

        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => WindowsServices.RemoveSignInEntry())
            .Run();

        string instanceName = @"Local\Barbarian." + WindowsIdentity.GetCurrent().User!.Value;
        var profile = Environment.GetEnvironmentVariable("BARBARIAN_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(profile))
        {
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile)).ToUpperInvariant();
            instanceName += "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)))[..16];
        }
        using var activation = new EventWaitHandle(false, EventResetMode.AutoReset, instanceName + ".Activate");
        using var mutex = new Mutex(false, instanceName);
        bool ownsMutex;
        try { ownsMutex = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { ownsMutex = true; }
        if (!ownsMutex)
        {
            if (!args.Contains("--tray", StringComparer.OrdinalIgnoreCase))
                activation.Set();
            return 0;
        }

        Activation = activation;
        try
        {
            return AppBuilder.Configure<BarbarianApp>().UsePlatformDetect()
                .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        finally { mutex.ReleaseMutex(); }
    }
}

public sealed class BarbarianApp : Application
{
    private WindowsServices? _services;
    private RegisteredWaitHandle? _activationListener;

    public override void Initialize()
    {
        var theme = new FluentTheme();
        theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = Avalonia.Media.Color.Parse("#FF994F") };
        theme.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = Avalonia.Media.Color.Parse("#A54512") };
        Styles.Add(theme);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var dataDirectory = Environment.GetEnvironmentVariable("BARBARIAN_DATA_DIR");
            var store = string.IsNullOrWhiteSpace(dataDirectory) ? new SettingsStore() : new SettingsStore(dataDirectory);
            var settings = store.Load();
            RequestedThemeVariant = settings.Theme switch
            {
                AppTheme.Dark => ThemeVariant.Dark,
                AppTheme.Light => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };

            var runner = new BuildRunner();
            _services = new WindowsServices(settings, store, runner, desktop);
            bool startHidden = desktop.Args?.Contains("--tray", StringComparer.OrdinalIgnoreCase) == true;
            if (_services.ApplyDeferredUpdate(startHidden))
                return;

            var main = new MainWindow(settings, store, runner, _services);
            using (var icon = typeof(BarbarianApp).Assembly.GetManifestResourceStream("Barbarian.Icon"))
                if (icon is not null) main.Icon = new WindowIcon(icon);
            _services.Attach(main);
            if (!startHidden) desktop.MainWindow = main;

            if (Program.Activation is { } signal)
                _activationListener = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
                    Dispatcher.UIThread.Post(() => main.RestoreFromTray()), null, Timeout.Infinite, false);
            desktop.Exit += (_, _) =>
            {
                _activationListener?.Unregister(null);
                _services.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
