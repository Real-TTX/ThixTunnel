using Avalonia.Controls;
using ThixTunnel.Controls;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Models;
using ThixTunnel.Dialogs;

namespace ThixTunnel.Pages;

/// <summary>
/// Managing the connections (tab "Verbindungen" of the settings): toolbar, list, and below it Neue Verbindung, Bearbeiten,
/// ssh-Befehl kopieren … (gap) … Löschen. Opening a connection edits it on its own page.
/// </summary>
public sealed class RouteListPage : UserControl, IRefreshable, ISearchable
{
    private readonly MainWindow _window;
    private readonly ListLayout _layout;
    private readonly Button _newButton;
    private readonly Button _editButton;
    private readonly Button _copyButton;
    private readonly Button _deleteButton;

    public RouteListPage(MainWindow window)
    {
        _window = window;
        var toolbar = new ListToolbar(T("Verbindungen durchsuchen", "Search connections"), TunnelListPage.Filters, TunnelListPage.Sortings);
        var list = new EntityList("", openName: T("bearbeiten", "edit"));
        _layout = new ListLayout(null, T("Eine Verbindung leitet einen lokalen Port über einen oder mehrere SSH-Server (Hops) zu einem Ziel weiter.", "A connection forwards a local port through one or more SSH servers (hops) to a target."), toolbar, list);
        _newButton = _layout.AddAction("plus", T("Neue Verbindung", "New connection"), () => Open(null), "MatButton.Primary");
        _editButton = _layout.AddAction("edit", T("Bearbeiten", "Edit"), () => Open(_layout.List.SelectedId));
        _copyButton = _layout.AddAction("copy", T("ssh-Befehl kopieren", "Copy ssh command"), CopyCommand);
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

    public void Refresh()
    {
        var total = RouteService.List().Count;
        _layout.List.EmptyText = total > 0
            ? T("Keine Verbindung passt zur Suche oder zum Filter.", "No connection matches the search or filter.")
            : ProfileService.List().Count == 0
                ? T("Noch keine Verbindung. Lege zuerst im Reiter „SSH-Profile“ deine Server an, dann hier die erste Verbindung.", "No connections yet. First add your servers in the “SSH profiles” tab, then the first connection here.")
                : T("Noch keine Verbindung. Mit „Neue Verbindung“ legst du die erste an.", "No connections yet. With “New connection” you create the first one.");
        _layout.List.Show(RouteService.List(_layout.Toolbar.Query).Select(route =>
        {
            var status = TunnelManager.GetStatus(route.Id);
            return new EntityRow(route.Id, "route", route.Name, $"{route.LocalEndpoint} → {route.TargetEndpoint}")
            {
                StateWord = TunnelStates.Word(status),
                Badges = route.ConnectOnStartup ? [T("Auto-Verbindung", "Auto-connect")] : [],
                StateToken = TunnelStates.Token(status),
                Detail = F("Über {0}", "Via {0}", TunnelStates.Chain(RouteService.GetHops(route))),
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
        _copyButton.IsEnabled = hasSelection;
        _deleteButton.IsEnabled = hasSelection && editable;
    }

    private void Open(Guid? routeId) => _window.OpenPage(new TunnelEditPage(_window, routeId));

    private async void CopyCommand()
    {
        if (_layout.List.SelectedId is not { } id || RouteService.Get(id) is not { } route || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(RouteService.DescribeCommand(route));
        _layout.Message.Show(T("ssh-Befehl in die Zwischenablage kopiert.", "ssh command copied to the clipboard."), InfoSeverity.Success);
    }

    private async void Delete()
    {
        if (_layout.List.SelectedId is not { } id || RouteService.Get(id) is not { } route)
        {
            return;
        }

        if (!await ConfirmDialog.AskAsync(Ui.WindowOf(this), F("„{0}“ löschen?", "Delete “{0}”?", route.Name), T("Die Verbindung wird getrennt und gelöscht. Die SSH-Profile bleiben erhalten.", "The connection is disconnected and deleted. The SSH profiles are kept."), T("Löschen", "Delete"), isDestructive: true))
        {
            return;
        }

        if (_layout.Run(() => RouteService.Delete(id)))
        {
            AppEvents.NotifyDataChanged();
            Refresh();
            _layout.Message.Show(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", route.Name), InfoSeverity.Success);
        }
    }
}
