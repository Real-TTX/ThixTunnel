using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using ThixTunnel.Core.Business;
using ThixTunnel.Core.Infrastructure;
using ThixTunnel.Dialogs;
using ThixTunnel.Pages;
using static ThixTunnel.Tests.UiLoop;

namespace ThixTunnel.Tests;

/// <summary>
/// ThixTunnel in English (MatDesign docs/LANGUAGES.md, section 6): the connections with the sample states, every tab of the settings, a new and an existing connection
/// and SSH profile with all their tabs, About, Info and the SSH_ASKPASS dialog show no German text: no ä, ö, ü or ß and none of the German words of
/// <see cref="GermanWord"/>. The texts read are what a person reads or hears: the text of a text block, the content and header of a control, a watermark, a tooltip,
/// the name for a screen reader, the title, description, label and hint of MatDesktop's rows and fields, the facts of Info. The names, hosts, users and descriptions of
/// the profiles and connections are data (collected from the business layer, not typed); the prompt ssh sends is shown as ssh wrote it.
/// </summary>
[Collection(SharedStateCollection.Name)]
public sealed partial class LanguageTests : IDisposable
{
    /// <summary>Texts that are German on purpose: the name of a language in itself.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "Deutsch" };

    private readonly TestData _data;
    private readonly IDisposable _sandbox;

    public LanguageTests()
    {
        App.ApplyLanguage("en");
        _data = new TestData();
        _sandbox = SandboxScope.Begin();
        AppInfo.Pin("1.0.0", "release");
    }

    public void Dispose()
    {
        TunnelManager.ShowStatusesForTests(null);
        AppInfo.Pin(null);
        _sandbox.Dispose();
        _data.Dispose();
        App.ApplyLanguage("de");
    }

    [GeneratedRegex(@"[äöüÄÖÜß]|\b(?:und|oder|nicht|kein|keine|keinen|mit|ohne|für|bei|auf|von|vom|zum|zur|der|die|das|den|dem|des|ist|sind|wird|werden|alle|Verbindung|Verbindungen|Verbinden|Trennen|Getrennt|Verbunden|Wartet|Fehler|Profil|Sprungserver|Ziel|Schlüssel|Schlüsseldatei|Passwort|Benutzer|Anmelden|Anmeldung|Einstellungen|Allgemein|Erweitert|Speichern|Zurück|Abbrechen|Löschen|Datei|Ordner|Neu|Strg|Uhr|Automatik|pausieren|Datenordner|Protokoll|Jetzt|prüfen|Suchen|Sortieren|Beschreibung)\b")]
    private static partial Regex GermanWord();

    [AvaloniaFact]
    public void The_connections_the_settings_the_edit_pages_about_info_and_askpass_speak_english()
    {
        Assert.False(MatLanguage.IsGerman);
        SampleData.Create();
        TunnelManager.ShowStatusesForTests(SampleData.Statuses(DateTimeOffset.Now));
        // the profiles and connections are data of the person (names, hosts, users, descriptions, paths)
        var data = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Collect(ProfileService.List(), data, 0, seen);
        Collect(RouteService.List(), data, 0, seen);
        data.RemoveWhere(text => text.Length < 4);

        var found = new SortedSet<string>(StringComparer.Ordinal);

        void Look(TopLevel window, string where)
        {
            Settle(window);
            foreach (var text in TextsOf(window))
            {
                if (!Allowed.Contains(text) && GermanWord().IsMatch(data.OrderByDescending(name => name.Length).Aggregate(text, (rest, name) => rest.Replace(name, "", StringComparison.Ordinal))))
                {
                    found.Add($"{where}: {text}");
                }
            }
        }

        void LookAtTabs(TopLevel window, TabControl tabs, string where)
        {
            for (var index = 0; index < tabs.ItemCount; index++)
            {
                tabs.SelectedIndex = index;
                Look(window, $"{where}, tab {index + 1}");
            }
        }

        var window = new MainWindow { Width = 1100, Height = 720 };
        window.Show();
        window.ShowConnections(SampleData.PostgresRouteId);
        Look(window, "Connections");

        window.ShowSettings();
        LookAtTabs(window, window.SettingsPage.Tabs, "Settings");

        foreach (var (route, name) in new[] { ((Guid?)null, "New connection"), (SampleData.PostgresRouteId, "Connection") })
        {
            window.ShowSettings(SettingsPage.RoutesTab);
            var page = new TunnelEditPage(window, route);
            window.OpenPage(page);
            LookAtTabs(window, page.Layout.Tabs, name);
            window.GoBack();
        }

        foreach (var (profile, name) in new[] { ((Guid?)null, "New profile"), (SampleData.GatewayId, "Profile"), (SampleData.BuildServerId, "Password profile") })
        {
            window.ShowSettings(SettingsPage.ProfilesTab);
            var page = new ProfileEditPage(window, profile);
            window.OpenPage(page);
            LookAtTabs(window, page.Layout.Tabs, name);
            window.GoBack();
        }

        window.ShowAbout();
        Look(window, "About");
        window.IsExiting = true;
        window.Close();

        var info = new MatInfoWindow(App.Instance.CreateInfo());
        info.Show();
        Look(info, "Info");
        foreach (var fact in App.Instance.CreateInfo().Facts)
        {
            if (GermanWord().IsMatch(fact.Label) || (!fact.IsMono && GermanWord().IsMatch(data.Aggregate(fact.Value, (rest, name) => rest.Replace(name, "", StringComparison.Ordinal)))))
            {
                found.Add($"Info fact: {fact.Label} = {fact.Value}");
            }
        }

        info.Close();

        var askPass = new AskPassWindow("Jenkins", "anna@build.example.com's password:");
        askPass.Show();
        Look(askPass, "Askpass");
        askPass.Close();

        Assert.True(found.Count == 0, "German texts in the English program:\n" + string.Join("\n", found));
    }

    [AvaloniaFact]
    public void The_setting_row_offers_the_system_deutsch_and_english_in_english()
    {
        SampleData.Create();
        var window = new MainWindow { Width = 1100, Height = 720 };
        window.ShowSettings(SettingsPage.GeneralTab);
        var row = window.SettingsPage.LanguageRow;
        Assert.Equal(["Deutsch", "English"], row.Choice.Items.OfType<MatLanguageChoice>().Skip(1).Select(choice => choice.Label));
        Assert.StartsWith("Like the system", row.Choice.Items.OfType<MatLanguageChoice>().First().Label, StringComparison.Ordinal);
        window.IsExiting = true;
        window.Close();
    }

    private static void Collect(object? item, HashSet<string> texts, int depth, HashSet<object> seen)
    {
        if (item is null || depth > 6)
        {
            return;
        }

        if (item is string text)
        {
            texts.Add(text);
            return;
        }

        if (item.GetType().IsValueType || !seen.Add(item))
        {
            return;
        }

        if (item is System.Collections.IEnumerable list)
        {
            foreach (var each in list)
            {
                Collect(each, texts, depth + 1, seen);
            }

            return;
        }

        foreach (var property in item.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length == 0 && !property.PropertyType.IsValueType)
            {
                Collect(property.GetValue(item), texts, depth + 1, seen);
            }
        }
    }

    private static void Settle(TopLevel window)
    {
        for (var round = 0; round < 8; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            RunFor(TimeSpan.FromMilliseconds(10));
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    /// <summary>What a person reads or hears in a window, as it is drawn now.</summary>
    private static IEnumerable<string> TextsOf(TopLevel window)
    {
        var controls = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Concat(window.GetLogicalDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
            .Distinct();
        foreach (var control in controls)
        {
            foreach (var text in TextsOf(control))
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return text.Trim();
                }
            }
        }
    }

    private static IEnumerable<string?> TextsOf(Control control)
    {
        yield return AutomationProperties.GetName(control);
        yield return ToolTip.GetTip(control) as string;
        switch (control)
        {
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox box:
                yield return box.Watermark;
                break;
            case MatSettingRow row:
                yield return row.Title;
                yield return row.Description;
                break;
            case MatFormField field:
                yield return field.Label;
                yield return field.Hint;
                break;
            case Avalonia.Controls.Primitives.HeaderedContentControl headered:
                yield return headered.Header as string;
                yield return headered.Content as string;
                break;
            case ContentControl content:
                yield return content.Content as string;
                break;
        }
    }
}
