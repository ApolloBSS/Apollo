using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace BssOverlay;

/// <summary>Opdateringen i menuen: en linje på forsiden, når der er en ny udgave, og fanen Updates under Settings.</summary>
public sealed partial class MenuWindow
{
    private Border _news = null!; private TextBlock _newsText = null!; private Button _newsGo = null!, _newsInfo = null!, _newsLater = null!;
    private TextBlock? _updateText; private Button? _updateGo;
    private NewVersion? _newer; private CancellationTokenSource? _fetching; private bool _looking, _later; private string _updateSays = "", _updateWrong = ""; private int _percent;

    private Border NewsBar()
    {
        _newsText = Label("", 14, FontWeights.Bold); _newsText.TextWrapping = TextWrapping.Wrap; _newsText.VerticalAlignment = VerticalAlignment.Center;
        _newsGo = TextButton("Update now", () => _ = UpdateNow()); _newsInfo = TextButton("What's new", () => { if (_newer is { Pro: true } && ProPage.Length > 0) Pro.Browse(new Uri(ProPage)); else OpenDownloads(); });
        _newsLater = TextButton("Later", () => { if (_fetching is { } f) f.Cancel(); else { _later = true; ShowNews(); } });
        var row = new DockPanel(); foreach (var b in new[] { _newsLater, _newsInfo, _newsGo }) { b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); }
        row.Children.Add(_newsText);
        return new Cut { Child = row, Depth = 8, Background = Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), Padding = new Thickness(14, 6, 8, 6), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    }

    private UIElement UpdatePart()
    {
        _updateText = Label("", 14); _updateText.TextWrapping = TextWrapping.Wrap; _updateText.VerticalAlignment = VerticalAlignment.Center;
        _updateGo = TextButton("", () => { if (_fetching is { } f) f.Cancel(); else if (_newer is not null) _ = UpdateNow(); else _ = LookForUpdate(true); });
        var row = new DockPanel(); DockPanel.SetDock(_updateGo, Dock.Right); row.Children.Add(_updateGo); row.Children.Add(_updateText);
        var all = new StackPanel(); all.Children.Add(Heading("Updates")); if (Pro.Offered) all.Children.Add(_channels = ChannelPicker()); all.Children.Add(CardOf(row));
        all.Children.Add(Switch("Look for a new version when Apollo opens", _settings.LookForUpdates, v => _settings.LookForUpdates = v));
        return all;
    }

    /// <summary>Fanen Updates under Settings.</summary>
    private UIElement UpdatesPage()
    {
        var page = new StackPanel(); page.Children.Add(UpdatePart());
        var row = new DockPanel(); var open = TextButton("Open GitHub", OpenDownloads); DockPanel.SetDock(open, Dock.Right); row.Children.Add(open);
        var text = Label("See what is new in each version", 15); text.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(text); page.Children.Add(CardOf(row));
        ShowNews(); return Page("Updates", Scroll(page));
    }

    /// <summary>I Stable er det bare Apollo, også når filen er den fra Pro.</summary>
    private bool Normal => !Pro.IsPro || !_settings.EarlyAccess;
    private string Called(NewVersion n) => Pro.IsPro && Normal ? "Apollo " + n.Name : n.Full;

    internal void ShowNews()
    {
        bool busy = _fetching is not null; string? ready = _newer is { } n ? $"{Called(n)} is ready" : null;
        string text = busy ? $"Downloading {Called(_newer!)}: {_percent}%" : _updateWrong.Length > 0 && ready is not null ? _updateWrong : ready is not null ? ready + (Pro.IsPro && _newer is { Pro: false } ? _pro == ProState.SignedOut ? ". This is the free version. If you have Pro, sign in first." : ". This is the free version." : ".") + " Apollo closes and opens again." : "";
        _newsText.Text = text; _newsGo.Visibility = busy ? Visibility.Collapsed : Visibility.Visible; _newsGo.Content = _updateWrong.Length > 0 ? "Try again" : "Update now";
        _newsInfo.Content = _updateWrong.Length > 0 ? "Download page" : "What's new"; _newsInfo.Visibility = busy ? Visibility.Collapsed : Visibility.Visible; _newsLater.Content = busy ? "Cancel" : "Later";
        _news.Visibility = text.Length > 0 && (busy || !_later) ? Visibility.Visible : Visibility.Collapsed;
        if (_updateText is null || _updateGo is null) return;
        _updateText.Text = text.Length > 0 ? text : _looking ? "Looking for a new version ..." : _updateSays.Length > 0 ? _updateSays : $"You have {(Normal ? "Apollo" : "Apollo Pro")} {Version}.";
        _updateGo.Content = busy ? "Cancel" : _newer is not null ? "Update now" : "Check now"; _updateGo.IsEnabled = !_looking;
    }

    /// <param name="asked">Har brugeren selv spurgt? Ellers siges der ikke noget, hvis det går galt.</param>
    internal async Task LookForUpdate(bool asked)
    {
        if (_looking || _fetching is not null) return;
        _looking = true; ShowNews();
        try
        {
            (_newer, _pro) = await Updater.LookAll(_settings.EarlyAccess, asked); _proSays = ""; _updateWrong = ""; if (asked) _later = false;
            _updateSays = _newer is not null ? "" : _pro == ProState.Away ? "Could not reach Apollo Pro. Try again later." : _pro == ProState.SignedOut && Pro.IsPro ? (Pro.Again && !asked ? "Sign in again for Pro updates, or press Check now to look for a free one." : "There is no newer free version. Sign in to get Pro updates.") : _pro == ProState.Yes && !Pro.IsPro ? $"Apollo Pro {Version} is not ready yet." : $"You have the newest version, {(Normal ? "Apollo" : "Apollo Pro")} {Version}.";
        }
        catch (UpdateException e) { _updateSays = asked ? e.Message : ""; }
        finally { _looking = false; ShowNews(); ShowPro(); }
    }

    internal async Task UpdateNow()
    {
        if (_newer is not { } v || _fetching is not null || Environment.ProcessPath is not { } exe) return;
        using var stop = _fetching = new CancellationTokenSource(); _percent = 0; _updateWrong = ""; ShowNews();
        try
        {
            await Updater.Fetch(v, exe, part => Dispatcher.BeginInvoke(() => { int p = (int)(part * 100); if (p != _percent && _fetching is not null) { _percent = p; ShowNews(); } }), stop.Token);
            if (stop.IsCancellationRequested) return;
            Updater.Restart = true; Close();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (UpdateException e) { _updateWrong = e.Message; _later = false; }
        finally { _fetching = null; ShowNews(); }
    }

    private static void OpenDownloads() { try { using var _ = Process.Start(new ProcessStartInfo(Updater.Page) { UseShellExecute = true }); } catch (Win32Exception) { } }
}
