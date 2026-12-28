using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Hearthpulse.UI.Main.Cards;
using Hearthpulse.UI.Main.Decks;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.UI.Main;

/// <summary>
/// The deck, card and match pages open from a row, never at start-up: each is built when it is first needed, with its view model.
/// </summary>
public partial class MainView
{
    private DeckDetailsView DeckDetails => field ??= Fill(PageDeck, new DeckDetailsView { Name = nameof(DeckDetails) }, model => model.DeckPage);

    private CardPageView CardDetails => field ??= Fill(PageCard, new CardPageView { Name = nameof(CardDetails) }, model => model.CardPage);

    private MatchView MatchDetails => field ??= Fill(PageMatch, new MatchView { Name = nameof(MatchDetails) }, model => model.MatchPage);

    /// <summary>How long after the window came the match page is built: past the start, before the first game is opened.</summary>
    private static readonly TimeSpan MatchAhead = TimeSpan.FromSeconds(4);

    /// <summary>The match page is the largest and opens from every list, so it is built ahead of its first visit, once the app is idle.</summary>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        DispatcherTimer.RunOnce(() =>
        {
            if (IsLoaded)
            {
                _ = MatchDetails;
            }
        }, MatchAhead, DispatcherPriority.SystemIdle);
    }

    /// <summary>Builds the details page <paramref name="page"/> scrolls, when it is one and has not been open yet.</summary>
    private void BuildDetails(Control page) =>
        _ = page == PageDeck ? DeckDetails : page == PageCard ? CardDetails : page == PageMatch ? MatchDetails : (Control?)null;

    private T Fill<T>(ScrollViewer host, T details, Func<MainViewModel, object> page) where T : Control
    {
        // Follows this view's own model, so a closed dashboard lets go of the page's as well
        details.Bind(DataContextProperty, this.GetObservable(DataContextProperty, context => context is MainViewModel model ? page(model) : null));
        foreach (var box in details.GetLogicalDescendantsOfType<CheckBox>())
        {
            Watch(box);
        }

        host.Content = details;
        return details;
    }

    private void Watch(CheckBox box) => box.IsCheckedChanged += (_, _) => OnSettingChanged(box);
}
