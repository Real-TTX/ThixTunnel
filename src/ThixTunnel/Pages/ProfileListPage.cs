using Avalonia.Controls;
using ThixTunnel.Controls;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Models;
using ThixTunnel.Dialogs;

namespace ThixTunnel.Pages;

/// <summary>
/// The SSH profiles (tab "SSH-Profile" of the settings): toolbar, list, and below it Neues SSH-Profil, Bearbeiten … (gap) …
/// Löschen. A profile is the sign-in at one server; connections use profiles as their hops.
/// </summary>
public sealed class ProfileListPage : UserControl, IRefreshable, ISearchable
{
    private static ListOption[] Filters =>
    [
        new(ProfileService.FilterAll, T("Alle", "All")),
        new(ProfileService.FilterAgent, T("SSH-Agent", "SSH agent")),
        new(ProfileService.FilterKeyFile, T("Schlüsseldatei", "Key file")),
        new(ProfileService.FilterPassword, T("Passwort", "Password")),
        new(ProfileService.FilterUnused, T("Unbenutzt", "Unused")),
    ];

    private static ListOption[] Sortings =>
    [
        new(ProfileService.SortByName, T("Name", "Name")),
        new(ProfileService.SortByHost, T("Server", "Server")),
        new(ProfileService.SortByUsage, T("Verwendung", "Usage")),
    ];

    private readonly MainWindow _window;
    private readonly ListLayout _layout;
    private readonly Button _newButton;
    private readonly Button _editButton;
    private readonly Button _deleteButton;

    public ProfileListPage(MainWindow window)
    {
        _window = window;
        var toolbar = new ListToolbar(T("Profile durchsuchen", "Search profiles"), Filters, Sortings);
        var list = new EntityList("", openName: T("bearbeiten", "edit"));
        _layout = new ListLayout(null, T("Ein SSH-Profil beschreibt die Anmeldung an einem Server: Adresse, Port, Benutzer und Schlüssel.", "An SSH profile describes the sign-in at a server: address, port, user and key."), toolbar, list);
        _newButton = _layout.AddAction("plus", T("Neues SSH-Profil", "New SSH profile"), () => Open(null), "MatButton.Primary");
        _editButton = _layout.AddAction("edit", T("Bearbeiten", "Edit"), () => Open(_layout.List.SelectedId));
        _deleteButton = _layout.AddAction("trash", T("Löschen", "Delete"), Delete, "MatButton.Danger", separated: true);
        toolbar.Changed += (_, _) => Refresh();
        list.Opened += (_, id) => Open(id);
        list.SelectionChanged += (_, _) => RefreshActions();
        Content = _layout;
        Refresh();
    }

    public EntityList List => _layout.List;

    public InfoBar Message => _layout.Message;

    public void FocusSearch() => _layout.Toolbar.SearchBox.Focus();

    public static string AuthenticationLabel(SshAuthenticationMethod method) => method switch
    {
        SshAuthenticationMethod.KeyFile => T("Schlüsseldatei", "Key file"),
        SshAuthenticationMethod.Password => T("Passwort", "Password"),
        _ => T("SSH-Agent", "SSH agent"),
    };

    public void Refresh()
    {
        var usage = ProfileService.GetUsage();
        var total = ProfileService.List().Count;
        _layout.List.EmptyText = total == 0
            ? T("Noch kein SSH-Profil. Mit „Neues SSH-Profil“ legst du den ersten Server an.", "No SSH profile yet. With “New SSH profile” you add the first server.")
            : T("Kein Profil passt zur Suche oder zum Filter.", "No profile matches the search or filter.");
        _layout.List.Show(ProfileService.List(_layout.Toolbar.Query).Select(profile =>
        {
            var used = usage.GetValueOrDefault(profile.Id);
            var badges = new List<string> { AuthenticationLabel(profile.AuthenticationMethod) };
            if (used == 0)
            {
                badges.Add(T("unbenutzt", "unused"));
            }

            return new EntityRow(profile.Id, profile.AuthenticationMethod == SshAuthenticationMethod.Password ? "lock" : "key", profile.Name, profile.DisplayAddress)
            {
                Badges = badges,
                Detail = used switch
                {
                    0 => profile.Description,
                    1 => T("In 1 Verbindung", "In 1 connection") + (profile.Description.Length > 0 ? $" · {profile.Description}" : ""),
                    _ => F("In {0} Verbindungen", "In {0} connections", used) + (profile.Description.Length > 0 ? $" · {profile.Description}" : ""),
                },
            };
        }).ToList(), total);
        RefreshActions();
    }

    private void RefreshActions()
    {
        var hasSelection = _layout.List.SelectedId is not null;
        var editable = !AccessPolicy.IsConfigurationLocked;
        _newButton.IsEnabled = editable;
        _editButton.IsEnabled = hasSelection;
        _deleteButton.IsEnabled = hasSelection && editable;
    }

    private void Open(Guid? profileId) => _window.OpenPage(new ProfileEditPage(_window, profileId));

    private async void Delete()
    {
        if (_layout.List.SelectedId is not { } id || ProfileService.Get(id) is not { } profile)
        {
            return;
        }

        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), F("„{0}“ löschen?", "Delete “{0}”?", profile.Name), T("Das SSH-Profil wird gelöscht. Ein Profil, das eine Verbindung noch verwendet, bleibt erhalten.", "The SSH profile is deleted. A profile that a connection still uses is kept."), T("Löschen", "Delete"), isDestructive: true))
        {
            return;
        }

        if (_layout.Run(() => ProfileService.Delete(id)))
        {
            AppEvents.NotifyDataChanged();
            Refresh();
            _layout.Message.Show(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", profile.Name), InfoSeverity.Success);
        }
    }
}
