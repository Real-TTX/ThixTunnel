using Avalonia;
using Avalonia.Controls;
using MatDesktop;

namespace ThixTunnel;

internal static class Program
{
    /// <summary>
    /// One program for everything (App decides): the application, the SSH_ASKPASS dialog and - on Windows - the setup.
    /// The application ends through "Beenden" (tray / menu bar, DESK-06) – when its window closes only with "Anwendung ins Tray minimieren"
    /// off (TrayBehavior).
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        // "Jetzt neu starten" of the setting Sprache: the new process waits until the old one has ended (its single-instance claim is free).
        args = MatDesktop.MatRestart.WaitForPrevious(args);

        // The snapshots draw the windows headless, in a fresh data folder of their own (before anything reads the data
        // folder): no screen, no tray, no single-instance check, no ssh.
        if (args.Contains(Snapshot.Argument))
        {
            Environment.SetEnvironmentVariable(Core.Infrastructure.AppPaths.DataDirectoryVariable,
                Path.Combine(Path.GetTempPath(), "thixtunnel-snapshot", Guid.NewGuid().ToString("N")));
            return Snapshot.Run(args);
        }

        // A Mac opens no window while its display sleeps (Avalonia cannot start): the start waits until somebody wakes it.
        MatDesktop.MatDisplay.WaitUntilOn(args);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>Also used by the XAML previewer.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseMatFonts()
            // "Anwendung ins Tray minimieren" on: it starts in the menu bar only, the Dock shows it while its window is open (TrayBehavior);
            // off: an ordinary app in the Dock. The SSH_ASKPASS dialog stays in the Dock as before.
            // DisableDefaultApplicationMenuItems: the menu of the program in German, without "About Avalonia" (MatAppMenu) – set here and
            // not with UseMatAppMenu(): Avalonia keeps only the last MacOSPlatformOptions, the two would undo each other.
            .With(new MacOSPlatformOptions
            {
                ShowInDock = Core.Infrastructure.AskPassProtocol.IsAskPassInvocation(out _) || !Core.Business.SettingsService.Get().MinimizeToTray,
                DisableDefaultApplicationMenuItems = true,
            })
            .LogToTrace();
}
