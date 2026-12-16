using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixTunnel.Controls;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Models;
using ThixTunnel.Dialogs;

namespace ThixTunnel.Pages;

/// <summary>
/// Create or change an SSH profile, tabs "Allgemein" and "Anmeldung". The key file only shows for the key file method, the
/// key setup only for passwords (owner's rule: hide what does not apply). Speichern, Zurück … (gap) … Löschen.
/// </summary>
public sealed class ProfileEditPage : UserControl
{
    private readonly MainWindow _window;
    private readonly SshProfile _profile;
    private readonly bool _isNew;
    private readonly EditLayout _layout;
    private readonly TextBox _name = new();
    private readonly TextBox _host = new();
    private readonly TextBox _port = new() { MaxWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _user = new() { MaxWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _description = new();
    private readonly TextBox _keyFile = new();
    private readonly ListBox _methods;
    private readonly Control _keyFileField;
    private readonly Control _keySetupRow;
    private readonly ToggleSwitch _keySetup;

    public ProfileEditPage(MainWindow window, Guid? profileId)
    {
        _window = window;
        var existing = profileId is null ? null : ProfileService.Get(profileId.Value);
        _isNew = existing is null;
        _profile = existing ?? new SshProfile { UserName = Environment.UserName.ToLowerInvariant() };
        _layout = new EditLayout(_isNew ? T("Neues SSH-Profil", "New SSH profile") : _profile.Name);

        // ---- General ----
        _name.Text = _profile.Name;
        _host.Text = _profile.HostName;
        _port.Text = _profile.Port.ToString();
        _user.Text = _profile.UserName;
        _description.Text = _profile.Description;
        var general = new StackPanel { MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left };
        general.Children.Add(Ui.Field(T("Name", "Name"), _name, nameof(SshProfile.Name), T("So erscheint das Profil in den Verbindungen, z. B. „Gateway“ oder „Datenbankserver“.", "How the profile appears in the connections, e.g. “Gateway” or “Database server”.")));
        var server = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,160") };
        var portField = Ui.Field(T("SSH-Port", "SSH port"), _port, nameof(SshProfile.Port));
        Grid.SetColumn(portField, 2);
        server.Children.Add(Ui.Field(T("Server (Hostname oder IP-Adresse)", "Server (host name or IP address)"), _host, nameof(SshProfile.HostName)));
        server.Children.Add(portField);
        general.Children.Add(server);
        general.Children.Add(Ui.Field(T("Benutzer", "User"), _user, nameof(SshProfile.UserName)));
        general.Children.Add(Ui.Field(T("Beschreibung (optional)", "Description (optional)"), _description, nameof(SshProfile.Description)));
        var routes = _isNew ? [] : ProfileService.GetRouteNamesUsing(_profile.Id);
        if (routes.Count > 0)
        {
            general.Children.Add(Ui.Text(F("Verwendet in: {0}", "Used in: {0}", string.Join(", ", routes)), "MatText.Muted"));
        }

        _layout.AddTab(T("Allgemein", "General"), general);

        // ---- Sign-in: the method as choices (a tint with the accent line when chosen, COLOR-08) ----
        var agentText = OperatingSystem.IsWindows()
            ? T(@"Schlüssel aus dem Windows-OpenSSH-Agenten oder aus %USERPROFILE%\.ssh. Empfohlen – auch für automatische Verbindungen.", @"Keys from the Windows OpenSSH agent or from %USERPROFILE%\.ssh. Recommended – also for automatic connections.")
            : T("Schlüssel aus dem ssh-agent (macOS: auch aus dem Schlüsselbund) oder aus ~/.ssh. Empfohlen – auch für automatische Verbindungen.", "Keys from the ssh-agent (macOS: also from the keychain) or from ~/.ssh. Recommended – also for automatic connections.");
        _methods = new ListBox { SelectionMode = SelectionMode.Single | SelectionMode.AlwaysSelected }.Themed("MatList");
        _methods.Use(ItemsControl.ItemContainerThemeProperty, "MatChoiceRow");
        _methods.ItemsSource = new[]
        {
            Choice(SshAuthenticationMethod.Agent, "key", T("SSH-Agent / Standardschlüssel", "SSH agent / default keys"), agentText),
            Choice(SshAuthenticationMethod.KeyFile, "file", T("Bestimmte Schlüsseldatei", "Specific key file"), T("Nur dieser private Schlüssel wird verwendet. Eine Passphrase wird beim manuellen Verbinden abgefragt.", "Only this private key is used. A passphrase is asked for when you connect manually.")),
            Choice(SshAuthenticationMethod.Password, "lock", T("Passwort", "Password"), T("Wird bei jedem manuellen Verbinden abgefragt und nie gespeichert. Für automatische Verbindungen: unten einen Schlüssel anlegen lassen.", "Asked for at every manual connect and never saved. For automatic connections: have a key created below.")),
        };
        Avalonia.Automation.AutomationProperties.SetName(_methods, T("Anmeldeverfahren", "Authentication method"));
        _methods.SelectedIndex = _profile.AuthenticationMethod switch
        {
            SshAuthenticationMethod.KeyFile => 1,
            SshAuthenticationMethod.Password => 2,
            _ => 0,
        };

        _keyFile.Text = _profile.KeyFilePath;
        var browse = Ui.Button("folder-open", T("Durchsuchen …", "Browse …"), click: BrowseKeyFile);
        browse.Margin = new Thickness(8, 0, 0, 0);
        var keyFileInput = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        keyFileInput.Children.Add(browse);
        keyFileInput.Children.Add(_keyFile);
        Avalonia.Automation.AutomationProperties.SetName(_keyFile, T("Private Schlüsseldatei", "Private key file"));
        _keyFileField = Ui.Field(T("Private Schlüsseldatei", "Private key file"), keyFileInput, nameof(SshProfile.KeyFilePath));
        _keyFileField.Margin = new Thickness(0, 16, 0, 0);

        _keySetup = Ui.Switch(T("Beim ersten Anmelden einen Schlüssel anlegen und hinterlegen", "Create a key at first sign-in and install it on the server"), _profile.SetUpKeyOnFirstLogin);
        _keySetupRow = Ui.Row(T("Beim ersten Anmelden einen Schlüssel anlegen und hinterlegen", "Create a key at first sign-in and install it on the server"),
            T("Beim nächsten manuellen Verbinden fragt ThixTunnel einmal nach dem Passwort, erzeugt einen eigenen Schlüssel und trägt ihn auf dem Server in ~/.ssh/authorized_keys ein. Danach verbindet das Profil ohne Passwort – auch automatisch. Nur für Linux-/Unix-Server.", "At the next manual connect ThixTunnel asks for the password once, creates its own key and adds it to ~/.ssh/authorized_keys on the server. After that the profile connects without a password – automatically too. Linux/Unix servers only."),
            _keySetup, last: true);
        _keySetupRow.Margin = new Thickness(0, 12, 0, 0);

        var signIn = new StackPanel { MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        signIn.Children.Add(Ui.Text(T("Anmeldeverfahren", "Authentication method"), "MatText.SectionTitle"));
        signIn.Children.Add(_methods);
        signIn.Children.Add(_keyFileField);
        signIn.Children.Add(_keySetupRow);
        _layout.AddTab(T("Anmeldung", "Authentication"), signIn);
        _methods.SelectionChanged += (_, _) => RefreshMethod();
        RefreshMethod();

        // ---- Buttons ----
        var save = _layout.AddAction("save", T("Speichern", "Save"), Save, "MatButton.Primary");
        save.IsDefault = true;
        _layout.AddAction("back", T("Zurück", "Back"), _window.GoBack);
        Button? delete = null;
        if (!_isNew)
        {
            delete = _layout.AddAction("trash", T("Löschen", "Delete"), Delete, "MatButton.Danger", separated: true);
        }

        if (AccessPolicy.IsConfigurationLocked)
        {
            _layout.Message.Show(T("Von deiner Organisation festgelegt: die Konfiguration ist gesperrt und kann nicht geändert werden.", "Set by your organization: the configuration is locked and can’t be changed."), InfoSeverity.Warning);
            save.IsEnabled = false;
            if (delete is not null)
            {
                delete.IsEnabled = false;
            }
        }

        Content = Ui.Page(_layout, 860);
        AttachedToVisualTree += (_, _) => _name.Focus();
    }

    public EditLayout Layout => _layout;

    public TextBox NameBox => _name;

    public TextBox HostBox => _host;

    public ListBox Methods => _methods;

    /// <summary>The key file field is there only for the key file method (tests).</summary>
    public bool IsKeyFileShown => _keyFileField.IsVisible;

    public bool IsKeySetupShown => _keySetupRow.IsVisible;

    private SshAuthenticationMethod SelectedMethod => (_methods.SelectedItem as Control)?.Tag as SshAuthenticationMethod? ?? SshAuthenticationMethod.Agent;

    private static Control Choice(SshAuthenticationMethod method, string icon, string title, string text)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Tag = method };
        var glyph = new MatIcon { Icon = icon, Size = 18, Margin = new Thickness(2, 2, 14, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top }.Use(MatIcon.ForegroundProperty, "Mat.AccentText");
        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        texts.Children.Add(Ui.Text(text, "MatText.Muted"));
        Grid.SetColumn(texts, 1);
        grid.Children.Add(glyph);
        grid.Children.Add(texts);
        Avalonia.Automation.AutomationProperties.SetName(grid, title);
        return grid;
    }

    private void RefreshMethod()
    {
        _keyFileField.IsVisible = SelectedMethod == SshAuthenticationMethod.KeyFile;
        _keySetupRow.IsVisible = SelectedMethod == SshAuthenticationMethod.Password;
    }

    private async void BrowseKeyFile()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var sshDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Private Schlüsseldatei wählen", "Choose the private key file"),
            SuggestedStartLocation = Directory.Exists(sshDirectory) ? await storage.TryGetFolderFromPathAsync(sshDirectory) : null,
            FileTypeFilter = [FilePickerFileTypes.All],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            _keyFile.Text = path;
        }
    }

    private void Save()
    {
        var profile = _profile.Clone();
        profile.Name = _name.Text ?? "";
        profile.HostName = _host.Text ?? "";
        profile.Port = int.TryParse((_port.Text ?? "").Trim(), out var port) ? port : 0;
        profile.UserName = _user.Text ?? "";
        profile.Description = _description.Text ?? "";
        profile.AuthenticationMethod = SelectedMethod;
        profile.KeyFilePath = _keyFile.Text ?? "";
        profile.SetUpKeyOnFirstLogin = _keySetup.IsChecked == true;

        if (_layout.Run(() => ProfileService.Save(profile)))
        {
            AppEvents.NotifyDataChanged();
            _window.GoBack();
        }
    }

    private async void Delete()
    {
        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), F("„{0}“ löschen?", "Delete “{0}”?", _profile.Name), T("Das SSH-Profil wird gelöscht.", "The SSH profile is deleted."), T("Löschen", "Delete"), isDestructive: true))
        {
            return;
        }

        if (_layout.Run(() => ProfileService.Delete(_profile.Id)))
        {
            AppEvents.NotifyDataChanged();
            _window.GoBack();
        }
    }
}
