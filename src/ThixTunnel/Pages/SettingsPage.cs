using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixTunnel.Controls;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Infrastructure;
using ThixTunnel.Core.Models;
using ThixTunnel.Dialogs;

namespace ThixTunnel.Pages;

/// <summary>
/// The settings in tabs: Allgemein | Verbindungen | SSH-Profile | Import / Export | Updates | Erweitert. The connections and
/// profiles are managed here only (owner's decision). A switch applies at once (like macOS); a setting a policy decides is
/// shown turned off with "Von deiner Organisation festgelegt" (DESK-10).
/// </summary>
public sealed class SettingsPage : UserControl, IRefreshable
{
    public static string GeneralTab => T("Allgemein", "General");
    public static string RoutesTab => T("Verbindungen", "Connections");
    public static string ProfilesTab => T("SSH-Profile", "SSH profiles");
    public static string TransferTab => T("Import / Export", "Import / Export");
    public static string UpdatesTab => T("Updates", "Updates");
    public static string AdvancedTab => T("Erweitert", "Advanced");

    private static FilePickerFileType TransferFileType => new(T("ThixTunnel-Export", "ThixTunnel export")) { Patterns = ["*.thixtunnel.json", "*.json"] };

    private readonly MainWindow _window;
    private readonly TabControl _tabs = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly InfoBar _pageMessage = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly ToggleSwitch _autostart;
    private readonly ToggleSwitch _tray;
    private readonly MatSettingRow _trayRow;
    private readonly ToggleSwitch _notify;
    private readonly ComboBox _appearance;
    private readonly MatLanguageRow _language = new() { ShowLine = false };
    private readonly ToggleSwitch _checkUpdates;
    private readonly ToggleSwitch _installAutomatically;
    private readonly ToggleSwitch _replaceOnImport;
    private readonly InfoBar _transferResult = new();
    private readonly InfoBar _updateStatus = new();
    private readonly ProgressBar _download = new() { Minimum = 0, Maximum = 1, IsVisible = false, Margin = new Thickness(0, 0, 0, 12) };
    private readonly Button _checkButton;
    private readonly Button _installButton;
    private readonly TextBox _sshPath = new();
    private readonly MatFormField _sshPathField;
    private bool _isLoading;
    private UpdateManifest? _availableUpdate;

    public SettingsPage(MainWindow window)
    {
        _window = window;
        Routes = new RouteListPage(window);
        Profiles = new ProfileListPage(window);
        var locked = AccessPolicy.IsConfigurationLocked;

        _autostart = Ui.Switch(T("Bei der Anmeldung starten", "Start at sign-in"), false, _ => SaveSwitches());
        _tray = Ui.Switch(TrayBehavior.Title, false, _ => SaveSwitches());
        // "Anwendung ins Tray minimieren" (TrayBehavior: its description says what it does on this system)
        _trayRow = Ui.Row(TrayBehavior.Title, TrayBehavior.Description, _tray);
        _notify = Ui.Switch(T("Bei Verbindungsfehlern benachrichtigen", "Notify on connection errors"), false, _ => SaveSwitches());
        _appearance = new ComboBox { MinWidth = 170, ItemsSource = new[] { T("Wie das System", "Like the system"), T("Hell", "Light"), T("Dunkel", "Dark") } };
        Avalonia.Automation.AutomationProperties.SetName(_appearance, T("Erscheinungsbild", "Appearance"));
        _appearance.SelectionChanged += (_, _) => SaveSwitches();
        // "Sprache" (DESK-08): kept at once, in force after a restart (the row offers "Jetzt neu starten")
        _language.LanguageChanged += (_, language) => SaveLanguage(language);
        _language.RestartRequested += (_, _) => App.Instance.Restart();
        _checkUpdates = Ui.Switch(T("Automatisch nach Updates suchen", "Check for updates automatically"), false, _ => SaveSwitches());
        _installAutomatically = Ui.Switch(T("Updates automatisch installieren", "Install updates automatically"), false, _ => SaveSwitches());
        _replaceOnImport = Ui.Switch(T("Vorhandene ersetzen", "Replace existing"), false);
        _checkButton = Ui.Button("refresh", T("Jetzt prüfen", "Check now"), click: CheckForUpdates);
        _installButton = Ui.Button("download", T("Update installieren", "Install update"), "MatButton.Primary", InstallUpdate);
        _sshPathField = Ui.Field(T("ssh-Programm (optional)", "ssh program (optional)"), SshPathInput(), nameof(AppSettings.SshExecutablePath));

        var page = new StackPanel();
        page.Children.Add(new TextBlock { Text = T("Einstellungen", "Settings") }.Themed("MatText.PageTitle"));
        if (locked)
        {
            page.Children.Add(Ui.Text(T("Von deiner Organisation festgelegt: die Konfiguration ist gesperrt, was eine Richtlinie bestimmt, ist hier ausgeschaltet.", "Set by your organization: the configuration is locked, and what a policy decides is turned off here."), "MatText.Muted"));
        }

        page.Children.Add(_pageMessage);
        page.Children.Add(_tabs);
        AddTab(GeneralTab, GeneralContent());
        AddTab(RoutesTab, Routes);
        AddTab(ProfilesTab, Profiles);
        AddTab(TransferTab, TransferContent(locked));
        AddTab(UpdatesTab, UpdatesContent());
        AddTab(AdvancedTab, AdvancedContent());
        _tabs.SelectionChanged += (_, e) =>
        {
            if (e.Source == _tabs)
            {
                _pageMessage.Hide();
            }
        };

        Content = Ui.Page(page);
        UpdateCoordinator.Checked += (_, result) => Ui.Post(() => ShowUpdateResult(result));
        Refresh();
    }

    public RouteListPage Routes { get; }

    public ProfileListPage Profiles { get; }

    public TabControl Tabs => _tabs;

    public ToggleSwitch AutostartSwitch => _autostart;

    /// <summary>"Anwendung ins Tray minimieren" (Allgemein, right after the autostart).</summary>
    public ToggleSwitch TraySwitch => _tray;

    public MatSettingRow TrayRow => _trayRow;

    public ComboBox AppearanceChoice => _appearance;

    /// <summary>"Sprache" (Allgemein, right under "Erscheinungsbild").</summary>
    public MatLanguageRow LanguageRow => _language;

    public TextBox SshPathBox => _sshPath;

    public MatFormField SshPathField => _sshPathField;

    public InfoBar PageMessage => _pageMessage;

    public void SelectTab(string header) =>
        _tabs.SelectedItem = _tabs.Items.OfType<TabItem>().FirstOrDefault(tab => Equals(tab.Header, header)) ?? _tabs.SelectedItem;

    /// <summary>Reads the settings again (shown, after an import); the lists of the tabs too.</summary>
    public void Refresh()
    {
        _isLoading = true;
        var settings = SettingsService.Get();
        var locked = AccessPolicy.IsConfigurationLocked;
        _autostart.IsChecked = settings.StartWithWindows;
        _tray.IsChecked = settings.MinimizeToTray;
        _notify.IsChecked = settings.NotifyOnErrors;
        _appearance.SelectedIndex = (int)settings.Appearance;
        _language.Show(settings.Language);
        _checkUpdates.IsChecked = settings.CheckForUpdates;
        _installAutomatically.IsChecked = settings.InstallUpdatesAutomatically;
        _sshPath.Text = settings.SshExecutablePath;
        foreach (var control in new Control[] { _autostart, _tray, _notify, _appearance, _language, _checkUpdates, _sshPath })
        {
            control.IsEnabled = !locked;
        }

        _installAutomatically.IsEnabled = !locked && settings.CheckForUpdates;
        _checkUpdates.IsEnabled = !locked && UpdateService.CanUpdate;
        _installAutomatically.IsEnabled &= UpdateService.CanUpdate;
        _checkButton.IsEnabled = UpdateService.CanUpdate;
        ShowUpdateResult(UpdateService.LastResult);
        _isLoading = false;
        Routes.Refresh();
        Profiles.Refresh();
    }

    /// <summary>Checks for an update now (tray, About).</summary>
    public void CheckForUpdatesNow() => CheckForUpdates();

    private void AddTab(string header, Control content)
    {
        var tab = new TabItem { Header = header, Content = new StackPanel { Margin = new Thickness(0, 14, 0, 0), Children = { content } } };
        Avalonia.Automation.AutomationProperties.SetName(tab, header);
        _tabs.Items.Add(tab);
    }

    private Control GeneralContent()
    {
        var rows = new StackPanel();
        if (AutostartService.IsSupported)
        {
            rows.Children.Add(Ui.Row(T("Bei der Anmeldung starten", "Start at sign-in"),
                T("ThixTunnel startet unsichtbar im Infobereich / in der Menüleiste; Verbindungen mit Auto-Verbindung werden aufgebaut.", "ThixTunnel starts hidden in the notification area / menu bar; connections with auto-connect are established."), _autostart));
        }

        rows.Children.Add(_trayRow);
        rows.Children.Add(Ui.Row(T("Bei Verbindungsfehlern benachrichtigen", "Notify on connection errors"), T("Ein kurzer Hinweis am Bildschirmrand, wenn ein Tunnel nicht verbinden kann.", "A short notice at the edge of the screen when a tunnel can’t connect."), _notify));
        rows.Children.Add(Ui.Row(T("Erscheinungsbild", "Appearance"), T("Hell, dunkel oder wie das System – es wechselt mit ihm.", "Light, dark or like the system – it changes along with it."), _appearance));
        rows.Children.Add(_language);
        var hint = new InfoBar { Margin = new Thickness(0, 14, 0, 0) };
        hint.Show(T("Automatisches Verbinden legst du je Verbindung fest (Verbindungen › Bearbeiten › Automatisierung). Mit „Anwendung ins Tray minimieren“ schließt sich das Fenster nur: die Tunnel laufen weiter, „Beenden“ im Menü des Symbols trennt alle. Ohne die Option beendet Schließen ThixTunnel und trennt alle Tunnel.", "You set automatic connecting per connection (Connections › Edit › Automation). With “Minimize to tray” closing only hides the window: the tunnels keep running, and “Quit” in the icon’s menu disconnects them all. Without the option, closing quits ThixTunnel and disconnects all tunnels."), InfoSeverity.Info);
        return new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, Children = { rows, hint } };
    }

    private Control TransferContent(bool locked)
    {
        var export = new StackPanel();
        export.Children.Add(Ui.Text(T("Exportieren", "Export"), "MatText.SectionTitle"));
        export.Children.Add(Spaced(Ui.Text(T("Speichert alle SSH-Profile und Verbindungen in einer Datei – für den Umzug auf einen anderen Rechner, zum Teilen oder als Sicherung. Passwörter werden nie gespeichert, Schlüsseldateien nur als Pfad.", "Saves all SSH profiles and connections in one file – to move to another computer, to share or as a backup. Passwords are never saved, key files only as a path."), "MatText.Muted")));
        export.Children.Add(new ActionBar { Children = { Ui.Button("upload", T("Exportieren …", "Export …"), "MatButton.Primary", Export) } });

        var import = new StackPanel();
        import.Children.Add(Ui.Text(T("Importieren", "Import"), "MatText.SectionTitle"));
        import.Children.Add(Spaced(Ui.Text(T("Übernimmt SSH-Profile und Verbindungen aus einer Exportdatei. Vorhandene Einträge (gleiche ID oder gleicher Name) bleiben unverändert – außer du wählst „Vorhandene ersetzen“.", "Takes SSH profiles and connections from an export file. Existing entries (same ID or same name) stay unchanged – unless you choose “Replace existing”."), "MatText.Muted")));
        import.Children.Add(Ui.Row(T("Vorhandene ersetzen", "Replace existing"), T("Gleichnamige Profile und Verbindungen mit den Angaben aus der Datei überschreiben.", "Overwrite profiles and connections with the same name with the details from the file."), _replaceOnImport, last: true));
        var importButton = Ui.Button("download", T("Importieren …", "Import …"), click: Import);
        importButton.IsEnabled = !locked;
        import.Children.Add(new ActionBar { Margin = new Thickness(0, 10, 0, 0), Children = { importButton } });

        return new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, Children = { _transferResult, Ui.Card(export), Ui.Card(import) } };
    }

    private Control UpdatesContent()
    {
        var installed = new StackPanel();
        installed.Children.Add(Ui.Text(T("Installierte Version", "Installed version"), "MatText.SectionTitle"));
        installed.Children.Add(new SelectableTextBlock { Text = MatVersion.Format(AppInfo.Version, AppInfo.Channel), FontSize = MatTokens.Type.FsLg });
        var note = AppInfo.Channel switch
        {
            "release" => F("Kanal Release · Build {0}", "Release channel · build {0}", AppInfo.BuildNumber),
            "nightly" => F("Kanal Nightly (Entwicklungsstand) · Build {0}", "Nightly channel (development) · build {0}", AppInfo.BuildNumber),
            _ => MatVersion.LocalNote(AppInfo.Channel) ?? T("Lokaler Build", "Local build"),
        };
        if (AccessPolicy.AreUpdatesDisabled)
        {
            note += T(" · Updates von deiner Organisation abgeschaltet.", " · Updates turned off by your organization.");
        }

        var noteText = Ui.Text(note, "MatText.Muted");
        noteText.Margin = new Thickness(0, 4, 0, 14);
        installed.Children.Add(noteText);
        installed.Children.Add(_updateStatus);
        installed.Children.Add(_download);
        var releaseNotes = Ui.Button("external", T("Versionshinweise auf GitHub", "Release notes on GitHub"), "MatButton.Link", () => Ui.OpenExternal(UpdateService.ReleasePageUrl(AppInfo.Channel)));
        releaseNotes.IsVisible = !AppInfo.IsLocalBuild;
        installed.Children.Add(new ActionBar { Children = { _checkButton, _installButton, releaseNotes } });

        var options = new StackPanel();
        options.Children.Add(Ui.Row(T("Automatisch nach Updates suchen", "Check for updates automatically"), T("Beim Start und alle 6 Stunden.", "At start-up and every 6 hours."), _checkUpdates));
        options.Children.Add(Ui.Row(T("Updates automatisch installieren", "Install updates automatically"),
            T("Voll-automatisches Update: ThixTunnel installiert neue Versionen selbst und startet neu. Aktive Tunnel werden danach wieder verbunden.", "Fully automatic update: ThixTunnel installs new versions itself and restarts. Active tunnels are reconnected afterwards."), _installAutomatically, last: true));

        // an app MatLauncher installed: its updates come from there (MatLauncher docs/MANAGED-APPS.md, LauncherLink)
        var managed = new StackPanel();
        managed.Children.Add(Ui.Text(T("Updates kommen über den MatLauncher", "Updates come through MatLauncher"), "MatText.SectionTitle"));
        var managedText = Ui.Text(T("Der MatLauncher hat diese App installiert und hält sie aktuell. Er spielt ein Update ein, sobald die App geschlossen ist.",
            "MatLauncher installed this app and keeps it up to date. It installs an update as soon as the app is closed."), "MatText.Muted");
        managedText.Margin = new Thickness(0, 4, 0, 10);
        managed.Children.Add(managedText);
        managed.Children.Add(new ActionBar { Children = { Ui.Button("external", T("Im MatLauncher öffnen", "Open in MatLauncher"), click: () => LauncherLink.ShowInLauncher()) } });
        var managedCard = Ui.Card(managed);
        managedCard.IsVisible = LauncherLink.IsManaged;

        return new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, Children = { managedCard, Ui.Card(installed), options } };
    }

    private Control AdvancedContent()
    {
        var ssh = new StackPanel();
        var systemSsh = Ui.SystemSshPath;
        _sshPathField.Hint = OperatingSystem.IsWindows()
            ? T("Leer = Windows OpenSSH (", "Empty = Windows OpenSSH (") + (systemSsh ?? T("nicht gefunden – optionales Windows-Feature „OpenSSH-Client“ installieren", "not found – install the optional Windows feature “OpenSSH Client”")) + ")"
            : T("Leer = OpenSSH des Systems (", "Empty = the system’s OpenSSH (") + (systemSsh ?? T("nicht gefunden", "not found")) + ")";
        ssh.Children.Add(_sshPathField);
        ssh.Children.Add(new ActionBar
        {
            Children =
            {
                Ui.Button("folder-open", T("Datenordner öffnen", "Open data folder"), click: () => Ui.OpenFolder(AppPaths.DataDirectory)),
                Ui.Button("file-text", T("Protokolle öffnen", "Open logs"), click: () => Ui.OpenFolder(AppPaths.LogDirectory)),
            },
        });

        var policies = new StackPanel();
        policies.Children.Add(Ui.Text(T("Richtlinien", "Policies"), "MatText.SectionTitle"));
        var policyHint = OperatingSystem.IsMacOS()
            ? F("Administratoren setzen diese Werte (true) mit einem Konfigurationsprofil für die Domain {0}.", "Administrators set these values (true) with a configuration profile for the domain {0}.", AccessPolicy.MacPolicyDomain)
            : T(@"Administratoren setzen diese Werte als DWORD = 1 unter HKLM\SOFTWARE\Policies\ThixTunnel.", @"Administrators set these values as DWORD = 1 under HKLM\SOFTWARE\Policies\ThixTunnel.");
        policies.Children.Add(Spaced(Ui.Text(policyHint, "MatText.Muted")));
        policies.Children.Add(new MatFacts
        {
            Facts =
            [
                new MatFact("LockConfiguration", AccessPolicy.IsConfigurationLocked ? T("an – Konfiguration gesperrt", "on – configuration locked") : T("aus", "off")),
                new MatFact("DenyNetworkBinding", AccessPolicy.IsNetworkBindingDenied ? T("an – nur Loopback-Adressen", "on – loopback addresses only") : T("aus", "off")),
                new MatFact("DisableUpdates", AccessPolicy.AreUpdatesDisabled ? T("an – keine Updates", "on – no updates") : T("aus", "off")),
            ],
        });

        return new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, Children = { Ui.Card(ssh), Ui.Card(policies) } };
    }

    /// <summary>"1 profile" / "3 profiles" (for the English texts only).</summary>
    private static string EnglishCount(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static Control Spaced(Control control)
    {
        control.Margin = new Thickness(0, 2, 0, 12);
        return control;
    }

    /// <summary>The path of ssh: a text box, Durchsuchen …, Übernehmen; Enter or leaving the box applies it too.</summary>
    private Control SshPathInput()
    {
        var browse = Ui.Button("folder-open", T("Durchsuchen …", "Browse …"), click: BrowseSsh);
        var apply = Ui.Button("check", T("Übernehmen", "Apply"), click: SaveSshPath);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8, 0, 0, 0), Children = { browse, apply } };
        var input = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        input.Children.Add(buttons);
        input.Children.Add(_sshPath);
        _sshPath.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                SaveSshPath();
            }
        };
        return input;
    }

    /// <summary>Saves what the switches say; a business error shows on top and the switches show the saved state again.</summary>
    private void SaveSwitches()
    {
        if (_isLoading)
        {
            return;
        }

        var settings = SettingsService.Get();
        settings.StartWithWindows = _autostart.IsChecked == true;
        settings.MinimizeToTray = _tray.IsChecked == true;
        settings.NotifyOnErrors = _notify.IsChecked == true;
        settings.Appearance = (AppearanceChoice)Math.Max(0, _appearance.SelectedIndex);
        settings.CheckForUpdates = _checkUpdates.IsChecked == true;
        settings.InstallUpdatesAutomatically = _installAutomatically.IsChecked == true;
        Save(settings);
    }

    private void SaveLanguage(string? language)
    {
        if (_isLoading)
        {
            return;
        }

        var settings = SettingsService.Get();
        settings.Language = language;
        Save(settings);
    }

    private void SaveSshPath()
    {
        var settings = SettingsService.Get();
        settings.SshExecutablePath = _sshPath.Text ?? "";
        if (Save(settings))
        {
            _pageMessage.Show(T("ssh-Programm übernommen.", "ssh program applied."), InfoSeverity.Success);
        }
    }

    private bool Save(AppSettings settings)
    {
        _pageMessage.Hide();
        _sshPathField.Error = null;
        try
        {
            SettingsService.Save(settings, App.ExecutablePath);
            App.ApplyAppearance(settings.Appearance);
            Refresh();
            return true;
        }
        catch (BusinessException exception)
        {
            if (exception.Field == nameof(AppSettings.SshExecutablePath))
            {
                _sshPathField.Error = exception.Message;
                SelectTab(AdvancedTab);
            }
            else
            {
                _pageMessage.Show(exception.Message, InfoSeverity.Error);
                Refresh();
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Saving the settings failed", exception);
            _pageMessage.Show(F("Speichern nicht möglich: {0}", "Couldn’t save: {0}", exception.Message), InfoSeverity.Error);
            Refresh();
            return false;
        }
    }

    private void ShowUpdateResult(UpdateCheckResult? result)
    {
        _availableUpdate = result?.Manifest;
        _installButton.IsVisible = result?.IsUpdateAvailable == true;
        if (result is null)
        {
            _updateStatus.Hide();
            return;
        }

        var checkedAt = UpdateService.LastCheck is { } at ? F(" (geprüft um {0:HH:mm})", " (checked at {0:t})", at.ToLocalTime()) : "";
        _updateStatus.Show(result.Message + checkedAt, result.IsUpdateAvailable ? InfoSeverity.Warning : InfoSeverity.Success);
    }

    private async void CheckForUpdates()
    {
        _checkButton.IsEnabled = false;
        _updateStatus.Show(T("Suche nach Updates …", "Checking for updates …"), InfoSeverity.Info);
        try
        {
            ShowUpdateResult(await UpdateCoordinator.CheckAsync());
        }
        catch (Exception exception) when (exception is BusinessException or HttpRequestException or IOException or TaskCanceledException)
        {
            _updateStatus.Show(exception.Message, InfoSeverity.Error);
        }
        finally
        {
            _checkButton.IsEnabled = UpdateService.CanUpdate;
        }
    }

    private async void InstallUpdate()
    {
        if (_availableUpdate is null)
        {
            return;
        }

        _installButton.IsEnabled = _checkButton.IsEnabled = false;
        _download.IsVisible = true;
        _updateStatus.Show(F("Lade Version {0} …", "Downloading version {0} …", _availableUpdate.Version), InfoSeverity.Info);
        try
        {
            await UpdateCoordinator.InstallAsync(_availableUpdate, new Progress<double>(value => _download.Value = value), showWindow: true);
        }
        catch (Exception exception) when (exception is BusinessException or HttpRequestException or IOException)
        {
            _updateStatus.Show(F("Update fehlgeschlagen: {0}", "Update failed: {0}", exception.Message), InfoSeverity.Error);
            _installButton.IsEnabled = _checkButton.IsEnabled = true;
            _download.IsVisible = false;
        }
    }

    private async void BrowseSsh()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("ssh-Programm wählen", "Choose the ssh program"),
            FileTypeFilter = OperatingSystem.IsWindows()
                ? [new FilePickerFileType("ssh.exe") { Patterns = ["ssh.exe"] }, new FilePickerFileType(T("Programme", "Programs")) { Patterns = ["*.exe"] }]
                : [FilePickerFileTypes.All],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            _sshPath.Text = path;
            SaveSshPath();
        }
    }

    private async void Export()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("SSH-Profile und Verbindungen exportieren", "Export SSH profiles and connections"),
            SuggestedFileName = TransferService.DefaultFileName,
            FileTypeChoices = [TransferFileType],
            DefaultExtension = "json",
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var (profiles, routes) = TransferService.Export(path);
            _transferResult.Show(IsGerman ? $"{profiles} Profile und {routes} Verbindungen exportiert nach {path}." : $"Exported {EnglishCount(profiles, "profile")} and {EnglishCount(routes, "connection")} to {path}.", InfoSeverity.Success);
        }
        catch (Exception exception) when (exception is BusinessException or IOException or UnauthorizedAccessException)
        {
            _transferResult.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private async void Import()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("SSH-Profile und Verbindungen importieren", "Import SSH profiles and connections"),
            FileTypeFilter = [TransferFileType],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var file = TransferService.Read(path);
            var replace = _replaceOnImport.IsChecked == true;
            var question = (IsGerman ? $"Die Datei enthält {file.Profiles.Count} Profile und {file.Routes.Count} Verbindungen " +
                           $"(exportiert am {file.ExportedAt.LocalDateTime:dd.MM.yyyy HH:mm}). "
                           : $"The file contains {EnglishCount(file.Profiles.Count, "profile")} and {EnglishCount(file.Routes.Count, "connection")} (exported {file.ExportedAt.LocalDateTime:g}). ") +
                           (replace ? T("Vorhandene Einträge mit gleichem Namen werden ersetzt.", "Existing entries with the same name will be replaced.") : T("Vorhandene Einträge mit gleichem Namen bleiben unverändert.", "Existing entries with the same name stay unchanged."));
            if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), T("Importieren?", "Import?"), question, T("Importieren", "Import")))
            {
                return;
            }

            var result = TransferService.Import(path, replace);
            AppEvents.NotifyDataChanged();
            Refresh();
            var problems = result.Problems.Count == 0 ? "" : "\n\n" + string.Join("\n", result.Problems.Select(problem => "• " + problem));
            _transferResult.Show(result.Summary + problems, result.Problems.Count == 0 ? InfoSeverity.Success : InfoSeverity.Warning);
        }
        catch (Exception exception) when (exception is BusinessException or IOException or UnauthorizedAccessException)
        {
            _transferResult.Show(exception.Message, InfoSeverity.Error);
        }
    }
}
