using Avalonia.Controls;
using ThixTunnel.Controls;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Models;

namespace ThixTunnel.Pages;

/// <summary>
/// The connections of the main window: the toolbar (search, filter, sort) above, one card per connection with its state, and
/// Verbinden / Trennen at its right (also a double click or Enter). Creating, changing, deleting, import and export happen
/// in the settings only (owner's decision).
/// </summary>
public sealed class TunnelListPage : UserControl, IRefreshable, ISearchable
{
    public static ListOption[] Filters =>
    [
        new(RouteService.FilterAll, T("Alle", "All")),
        new(RouteService.FilterActive, T("Aktiv", "Active")),
        new(RouteService.FilterInactive, T("Getrennt", "Disconnected")),
        new(RouteService.FilterProblem, T("Mit Fehler", "With errors")),
        new(RouteService.FilterAutoConnect, T("Auto-Verbindung", "Auto-connect")),
    ];

    public static ListOption[] Sortings =>
    [
        new(RouteService.SortByName, T("Name", "Name")),
        new(RouteService.SortByLocalPort, T("Lokaler Port", "Local port")),
        new(RouteService.SortByStatus, T("Status", "Status")),
    ];

    private readonly MainWindow _window;
    private readonly ListLayout _layout;
    private readonly Button _manageButton;
    private bool _refreshPosted;

    public TunnelListPage(MainWindow window)
    {
        _window = window;
        var toolbar = new ListToolbar(T("Verbindungen durchsuchen", "Search connections"), Filters, Sortings);
        var list = new EntityList("", showOpenButton: false);
        _layout = new ListLayout(T("Verbindungen", "Connections"),
            T("Ein Klick auf Verbinden baut den Tunnel auf: ssh über die SSH-Hops der Verbindung, mit der lokalen Weiterleitung. Anlegen und ändern: Einstellungen › Verbindungen.", "A click on Connect opens the tunnel: ssh through the connection’s SSH hops, with the local forwarding. Create and change: Settings › Connections."),
            toolbar, list);
        _manageButton = _layout.AddAction("settings", T("Verbindungen anlegen …", "Create connections …"), () => _window.ShowSettings(SettingsPage.RoutesTab), "MatButton.Primary");
        toolbar.Changed += (_, _) => Refresh();
        list.Opened += (_, id) => Toggle(id);
        Content = Ui.Page(_layout);

        // State changes come from the ssh processes (any thread), often several at once: one redraw per burst.
        TunnelManager.StatusChanged += (_, _) => PostRefresh();
        AppEvents.DataChanged += (_, _) => Refresh();
        Refresh();
    }

    public EntityList List => _layout.List;

    public ListToolbar Toolbar => _layout.Toolbar;

    public InfoBar Message => _layout.Message;

    public void FocusSearch() => _layout.Toolbar.SearchBox.Focus();

    public void Select(Guid routeId) => _layout.List.Select(routeId);

    public void Refresh()
    {
        var total = RouteService.List().Count;
        var routes = RouteService.List(_layout.Toolbar.Query);
        _layout.List.EmptyText = total == 0
            ? T("Noch keine Verbindung. Verbindungen und SSH-Profile legst du in den Einstellungen an.", "No connections yet. You create connections and SSH profiles in the settings.")
            : T("Keine Verbindung passt zur Suche oder zum Filter.", "No connection matches the search or filter.");
        _manageButton.IsVisible = total == 0;
        _layout.List.Show(routes.Select(Row).ToList(), total);
    }

    private void PostRefresh()
    {
        if (_refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            Refresh();
        });
    }

    private EntityRow Row(TunnelRoute route)
    {
        var status = TunnelManager.GetStatus(route.Id);
        var hops = RouteService.GetHops(route);
        var chain = TunnelStates.Chain(hops);
        var detail = TunnelStates.Detail(route, status);
        return new EntityRow(route.Id, status.IsActive ? "link" : "route", route.Name, detail)
        {
            StateWord = TunnelStates.Word(status),
            Badges = route.ConnectOnStartup ? [T("Auto-Verbindung", "Auto-connect")] : [],
            StateToken = TunnelStates.Token(status),
            SubtitleToken = status.State == TunnelState.Failed ? "Mat.DangerText" : null,
            Detail = F("Über {0}", "Via {0}", chain),
            ToolTip = F("{0}\n{1} → {2}\nÜber: {3}\n{4}", "{0}\n{1} → {2}\nVia: {3}\n{4}", route.Name, route.LocalEndpoint, route.TargetEndpoint, chain, TunnelStates.Word(status)) +
                      (status.Message.Length > 0 && status.State != TunnelState.Connected ? $"\n{status.Message}" : ""),
            Trailing = () => status.IsActive
                ? Ui.Button("stop", T("Trennen", "Disconnect"), click: () => Toggle(route.Id))
                : Ui.Button("play", T("Verbinden", "Connect"), "MatButton.Primary", () => Toggle(route.Id)),
        };
    }

    /// <summary>Connects a disconnected tunnel and disconnects an active one (a manual connect may ask for a password).</summary>
    private void Toggle(Guid routeId)
    {
        _layout.List.Select(routeId);
        _layout.Run(() =>
        {
            if (TunnelManager.GetStatus(routeId).IsActive)
            {
                TunnelManager.Disconnect(routeId);
            }
            else
            {
                TunnelManager.Connect(routeId);
            }
        });
        Refresh();
    }
}
