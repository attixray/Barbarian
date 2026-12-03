using Barbarian.Core;

namespace Barbarian.Desktop;

public interface IDesktopIntegration
{
    string Version { get; }
    string UpdateStatus { get; }
    bool CanRestartToUpdate { get; }
    event Action? UpdateStateChanged;
    Task CheckForUpdatesAsync();
    void RestartToUpdate();
    void ApplyStartupPreference(bool enabled);
    void OpenSolution(LaunchTarget solution) => ExternalTools.OpenSolution(solution);
}

public static class DesktopText
{
    public static string Localize(UserSettings settings, string english, string hungarian)
        => settings.Language == AppLanguage.Hungarian ? hungarian : english;
}
