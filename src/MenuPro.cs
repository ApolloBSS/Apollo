using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace BssOverlay;

/// <summary>Kontosiden: hvem man er logget ind som, Discord og Patreon, ens pc'er og hvilke opdateringer man vil have. Findes først, når der er en server.</summary>
public sealed partial class MenuWindow
{
    private StackPanel? _account; private CancellationTokenSource? _signing; private ProState _pro; private string _proSays = ""; private bool _asking;
    internal static string ProPage = "https://www.patreon.com/c/Apollo_bss/membership";

    private UIElement AccountPage()
    {
        if (Pro.Active) _pro = ProState.Yes;
        var page = new StackPanel(); page.Children.Add(_account = new StackPanel()); page.Children.Add(UpdatePart()); ShowPro(); ShowNews();
        return Page("Account", Scroll(page));
    }

    private long _proLooked = Environment.TickCount64; private UIElement? _channels;
    private static DockPanel Line(string text, params UIElement[] right)
    {
        var row = new DockPanel { MinHeight = 30 }; foreach (var r in right.Reverse()) { DockPanel.SetDock(r, Dock.Right); row.Children.Add(r); }
        var t = Label(text, 15, FontWeights.Bold); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; row.Children.Add(t); return row;
    }
    private static TextBlock Small(string text) { var t = Label(text, 14); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 2, 0, 0); return t; }
    private static Border Badge(string text) { var t = Label(text, 12, FontWeights.Black); t.Foreground = Theme.KeyInk; t.Margin = new Thickness(0, 2, 0, 0); return new Cut { Shape = CutShape.Ends, Depth = 7, Child = t, Background = Theme.Key, Padding = new Thickness(11, 1, 11, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; }
    private Button Small(string text, Action click, bool on = true) { var b = TextButton(text, click); b.VerticalAlignment = VerticalAlignment.Center; b.IsEnabled = on; return b; }

    internal static string Ago(TimeSpan t) => t.TotalMinutes < 2 ? "now" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min ago" : t.TotalDays < 1 ? $"{(int)t.TotalHours} h ago" : (int)t.TotalDays == 1 ? "yesterday" : $"{(int)t.TotalDays} days ago";

    internal void ShowPro()
    {
        if (_channels is { } c) c.Visibility = _signing is null && (_pro == ProState.Yes || Pro.Active) ? Visibility.Visible : Visibility.Collapsed;
        if (_pro == ProState.Yes && Pro.Again) _pro = ProState.SignedOut; ShowAgain(); // de 2 dage er gået, mens Apollo var åben
        if (_account is not { } all) return;
        all.Children.Clear(); all.Children.Add(Heading("Account"));
        if (_signing is not null)
        {
            all.Children.Add(CardOf(Line($"Your browser must show this number: {Pro.Code}", Small("Cancel", () => _signing?.Cancel())))); all.Children.Add(Hint("Sign in with Patreon first, then with Discord. Apollo never sees your passwords.")); return;
        }
        if (_pro == ProState.SignedOut && Pro.Again)
        {
            all.Children.Add(CardOf(Line(_proSays.Length > 0 ? _proSays : $"Hi {Pro.Me.Name}. Sign in again to keep Apollo Pro.", Small("Sign out", () => _ = SignOut()), Small("Sign in again", () => _ = SignIn()))));
            all.Children.Add(Hint("You sign in every 2 days, so Apollo knows you still have Pro. Your settings are still here.")); return;
        }
        if (_pro == ProState.SignedOut || !Pro.HasKey && !Settings.TestMode)
        {
            var get = Small("Get Pro", () => Pro.Browse(new Uri(ProPage))); if (ProPage.Length == 0) get.Visibility = Visibility.Collapsed;
            all.Children.Add(CardOf(Line(_proSays.Length > 0 ? _proSays : "Do you have Apollo Pro? Apollo opens Patreon and checks it.", get, Small("Check for Apollo Pro", () => _ = SignIn())))); return;
        }
        // Hvem er jeg?
        var me = Pro.Me; bool pro = _pro == ProState.Yes || _pro == ProState.Away && Pro.Active; string name = me.Name.Length > 0 ? me.Name : "Your account";
        var letter = new MenuText(name[..1].ToUpperInvariant(), 22, FontWeights.Black) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var face = new Cut { Shape = CutShape.Ends, Depth = 11, Width = 44, Height = 40, Background = Theme.Board, BorderBrush = Theme.Key, BorderThickness = new Thickness(1.5), Child = letter, Margin = new Thickness(0, 0, 12, 0) };
        var who = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var title = Label(name, 17, FontWeights.Bold); title.MaxWidth = 340; title.TextTrimming = TextTrimming.CharacterEllipsis; title.VerticalAlignment = VerticalAlignment.Center; title.Margin = new Thickness(0, 2, 0, 0); who.Children.Add(title); who.Children.Add(Badge(pro ? "PRO" : "FREE"));
        var top = new DockPanel(); var exit = Small("Sign out", () => _ = SignOut(), !_asking); DockPanel.SetDock(exit, Dock.Right); top.Children.Add(exit); DockPanel.SetDock(face, Dock.Left); top.Children.Add(face); top.Children.Add(who); all.Children.Add(CardOf(top));
        string? note = _proSays.Length > 0 ? _proSays : _pro switch { ProState.NotPaid => "Your Patreon membership does not have Apollo Pro right now. If you just paid, wait a minute and press Refresh.", ProState.Away => "Apollo Pro is not answering right now. Try again later.", ProState.Yes => !Pro.IsPro ? _newer is { Pro: true } ? "You have Apollo Pro. Press Update now to get it." : "You have Apollo Pro. The Pro version is not ready to download yet." : !_settings.EarlyAccess ? "You use Stable, the normal Apollo without the Pro extras. Choose Early access below to turn them on." : null, _ => null };
        if (note is not null) all.Children.Add(Hint(note));

        var left = new StackPanel(); left.Children.Add(CardOf(Line("Discord", Small("Linked"))));
        left.Children.Add(CardOf(Line("Patreon", Small("Linked"), Small(_asking ? "Wait ..." : "Refresh", () => _ = Refresh(), !_asking))));
        var list = new StackPanel(); list.Children.Add(Line("Your PCs", Small($"{me.Pcs.Length} / {me.Most}")));
        foreach (var pc in me.Pcs.OrderByDescending(p => p.Mine))
            list.Children.Add(Line(pc.Mine ? "This PC" : "Other PC", pc.Mine ? [Small("now")] : [Small(Ago(DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(pc.Seen))), Small("Remove", () => _ = RemovePc(pc.Id), !_asking)]));
        var both = Two(left, CardOf(list)); all.Children.Add(both);
        if (pro && Pro.Until is { } end) all.Children.Add(CardOf(Line($"You are signed in until {When(end, Pro.Now())}", Small("Sign in again", () => _ = SignIn(), !_asking))));
    }

    /// <summary>"18:30", "tomorrow 18:30" eller "Sunday 18:30", på pc'ens eget ur.</summary>
    internal static string When(DateTimeOffset end, DateTimeOffset now)
    {
        DateTime e = end.LocalDateTime, n = now.LocalDateTime; var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        string clock = e.ToString(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('h') ? "h:mm tt" : "HH:mm", en);
        return (e.Date == n.Date ? "" : e.Date == n.Date.AddDays(1) ? "tomorrow " : e.ToString("dddd", en) + " ") + clock;
    }

    private Border _again = null!; private TextBlock _againText = null!; private bool _againLater;
    /// <summary>Linjen på forsiden, når man skal logge ind igen. Den kommer i god tid, så Pro ikke forsvinder midt i spillet.</summary>
    private Border AgainBar()
    {
        _againText = Label("", 14, FontWeights.Bold); _againText.TextWrapping = TextWrapping.Wrap; _againText.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel(); foreach (var b in new[] { TextButton("Later", () => { _againLater = true; ShowAgain(); }), TextButton("Sign in again", () => { ShowPage("Account"); _ = SignIn(); }) }) { b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); }
        row.Children.Add(_againText);
        return new Cut { Child = row, Depth = 8, Background = Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), Padding = new Thickness(14, 6, 8, 6), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    }
    /// <summary>Kun i Pro og i Early access: uden Pro-tingene er der ikke noget at miste. "Later" gælder, til tiden er gået.</summary>
    internal void ShowAgain()
    {
        bool over = Pro.Again && _pro != ProState.NotPaid, soon = Pro.Soon; if (!over && !soon) _againLater = false;
        if (over && !_wasOver) _againLater = false; _wasOver = over;
        bool show = Pro.Offered && Pro.IsPro && _settings.EarlyAccess && _signing is null && !_againLater && (over || soon);
        if (show) _againText.Text = over ? "Sign in again to get your Apollo Pro extras back." : $"Apollo Pro: sign in again before {When(Pro.Until!.Value, Pro.Now())}.";
        _again.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
    private bool _wasOver;

    private RadioButton? _earlyBox;
    /// <summary>Pro-tingene til eller fra. Siger det samme i indstillingerne, i menuen og på siden.</summary>
    private void Choose(bool early)
    {
        if (_settings.EarlyAccess == early) return;
        _settings.EarlyAccess = early; if (early && _earlyBox is { } box) box.IsChecked = true;
        _updateSays = ""; Changed(); ShowPro(); ShowNews();
    }

    /// <summary>Stable er den almindelige Apollo uden Pro-ting. Early access har dem, får de nye udgaver først og er kun for Pro.</summary>
    private UIElement ChannelPicker()
    {
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 0, -2, 0) };
        foreach (var (text, early) in new[] { ("Stable", false), ("Early access (Pro)", true) })
        {
            var box = new RadioButton { Content = Label(text, 15, FontWeights.Bold), GroupName = "channel", IsChecked = _settings.EarlyAccess == early, Style = (Style)Resources["Choice"], Margin = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(box, text);
            if (early) _earlyBox = box;
            box.Checked += (_, _) => { if (_settings.EarlyAccess == early) return; Choose(early); if (_fetching is null) { _newer = null; _ = LookForUpdate(true); } };
            grid.Children.Add(box);
        }
        var all = new StackPanel(); all.Children.Add(grid); all.Children.Add(Hint("Stable is the normal Apollo. Early access has the Pro extras, gets new versions first and needs Apollo Pro.")); return all;
    }

    internal async Task SignIn()
    {
        if (_signing is not null) return;
        using var stop = _signing = new CancellationTokenSource(); _proSays = ""; bool yes = false;
        try { yes = await Pro.SignIn(_ => Dispatcher.Invoke(ShowPro), stop.Token); if (!yes) _proSays = Pro.Why.Length > 0 ? Pro.Why : "The sign-in took too long. Try again."; else Choose(true); }
        catch (OperationCanceledException) { }
        finally { _signing = null; _pro = yes || Pro.Active ? ProState.Yes : ProState.SignedOut; ShowPro(); }
        if (yes) await LookForUpdate(true);
    }

    /// <summary>Spørger Patreon igen med det samme, fx når man lige har betalt.</summary>
    internal async Task Refresh()
    {
        if (_asking) return; _asking = true; _proSays = ""; ShowPro();
        try { _pro = await Pro.Ask(true); } finally { _asking = false; ShowPro(); }
        await LookForUpdate(true);
    }

    private async Task RemovePc(string id)
    {
        if (_asking) return; _asking = true; ShowPro();
        try { if (await Pro.RemovePc(id)) _pro = await Pro.Ask(); else _proSays = "Could not reach Apollo Pro. Try again later."; } finally { _asking = false; ShowPro(); }
    }

    internal async Task SignOut() { await Pro.SignOut(); _pro = ProState.SignedOut; _proSays = ""; if (_newer is { Pro: true } && _fetching is null) _newer = null; ShowPro(); ShowNews(); }
}
