using ThixTunnel.Core.Infrastructure;
using ThixTunnel.Core.Models;

namespace ThixTunnel.Core.Business;

/// <summary>Global settings. "Bei der Anmeldung starten" is read from and written to the system (<see cref="AutostartService"/>).</summary>
public static class SettingsService
{
    public static event EventHandler? SettingsChanged;

    public static AppSettings Get()
    {
        var settings = DataStore.Read().Settings;
        settings.StartWithWindows = AutostartService.IsEnabled();
        return settings;
    }

    /// <param name="executablePath">The program that the autostart entry starts.</param>
    public static AppSettings Save(AppSettings input, string executablePath)
    {
        AccessPolicy.EnsureConfigurationEditable();

        var settings = input.Clone();
        settings.SshExecutablePath = (settings.SshExecutablePath ?? "").Trim();
        if (settings.SshExecutablePath.Length > 0 && !File.Exists(settings.SshExecutablePath))
        {
            throw new BusinessException(T("Das angegebene ssh-Programm wurde nicht gefunden.", "The specified ssh program was not found."), nameof(AppSettings.SshExecutablePath));
        }

        if (!Enum.IsDefined(settings.Appearance))
        {
            throw new BusinessException(T("Unbekanntes Erscheinungsbild.", "Unknown appearance."), nameof(AppSettings.Appearance));
        }

        if (!settings.CheckForUpdates)
        {
            settings.InstallUpdatesAutomatically = false;
        }

        if (settings.StartWithWindows)
        {
            AutostartService.Enable(executablePath);
        }
        else
        {
            AutostartService.Disable();
        }

        DataStore.Update(data => data.Settings = settings);
        SettingsChanged?.Invoke(null, EventArgs.Empty);
        return settings;
    }

    /// <summary>The modes of the main window that are remembered (MatDesktop's MatWindowMode): never minimised.</summary>
    private static readonly HashSet<string> WindowModes = new(StringComparer.Ordinal) { "Normal", "Maximized", "FullScreen" };

    /// <summary>
    /// Remembers where the window is (place, normal size, mode: MatDesktop's MatWindowPlacement). That is no configuration: a locked
    /// configuration (LockConfiguration) does not stop it, and nothing else of the settings changes. A mode it does not know is "Normal".
    /// </summary>
    public static void RememberWindow(int? x, int? y, double width, double height, string mode)
    {
        if (width < 100 || height < 100 || double.IsNaN(width) || double.IsNaN(height))
        {
            return;
        }

        DataStore.Update(data =>
        {
            data.Settings.WindowX = x;
            data.Settings.WindowY = y;
            data.Settings.WindowWidth = Math.Round(width);
            data.Settings.WindowHeight = Math.Round(height);
            data.Settings.WindowMode = WindowModes.Contains(mode) ? mode : "Normal";
        });
    }

    /// <summary>Remembers the folded menu of the window; like <see cref="RememberWindow"/> no configuration.</summary>
    public static void RememberMenu(bool isMenuFolded) => DataStore.Update(data => data.Settings.IsMenuFolded = isMenuFolded);
}
