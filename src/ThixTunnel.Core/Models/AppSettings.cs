namespace ThixTunnel.Core.Models;

/// <summary>The setting "Erscheinungsbild" (DESK-02): like the system, light or dark.</summary>
public enum AppearanceChoice
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>Global settings of the application (per user).</summary>
public sealed class AppSettings
{
    /// <summary>Start ThixTunnel when the user signs in (Windows: HKCU Run, macOS: LaunchAgent), mirrored here.</summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Show a notification when a tunnel fails.</summary>
    public bool NotifyOnErrors { get; set; } = true;

    /// <summary>Look for updates on start and every few hours.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Install found updates without asking (full auto update).</summary>
    public bool InstallUpdatesAutomatically { get; set; }

    /// <summary>
    /// "Anwendung ins Tray minimieren" (installer.json, Einstellungen › Allgemein): on, the icon in the tray (macOS: the menu bar, in the Dock
    /// only while the window is open) and closing the window only hides it – the tunnels keep running; off, no tray icon, closing the window
    /// ends ThixTunnel (like "Beenden": every tunnel is disconnected) and a start in the background shows the window. On by default: the
    /// tunnels of ThixTunnel run in the background.
    /// </summary>
    public bool MinimizeToTray { get; set; } = true;

    /// <summary>Optional path of ssh; empty = the system OpenSSH (Windows OpenSSH, /usr/bin/ssh).</summary>
    public string SshExecutablePath { get; set; } = "";

    /// <summary>Light, dark or like the system.</summary>
    public AppearanceChoice Appearance { get; set; } = AppearanceChoice.System;

    /// <summary>The setting "Sprache" (DESK-08): "de", "en" or null for the language of the system; it takes effect at the next start.</summary>
    public string? Language { get; set; }

    /// <summary>The normal size of the main window (remembered, DESK-03; also while it is maximised: the size it goes back to).</summary>
    public double WindowWidth { get; set; } = 1100;

    public double WindowHeight { get; set; } = 720;

    /// <summary>
    /// Where the main window was: its top left corner in the units of the desktop (MatDesktop's MatWindowPlacement), null when it was never
    /// placed (it starts centred). At the start MatDesktop checks it against the screens connected now.
    /// </summary>
    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    /// <summary>How the main window was shown: Normal, Maximized or FullScreen (MatWindowMode; it starts so again).</summary>
    public string WindowMode { get; set; } = "Normal";

    /// <summary>The menu of the main window folded to its rail (remembered, DESK-04).</summary>
    public bool IsMenuFolded { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}
