using Avalonia.Controls;
using Hearthpulse.UI.Controls;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The app's own card tooltip over the board (<c>docs/replay-3d.md</c>, "What the page tells"), as WPF's: the card the
/// player says the pointer rests on (<c>hp-replay-card</c>), in the app's card preview size, at the board's left edge
/// (its right edge for the leaderboard, which stands on the left). A popup: nothing drawn in the window shows over the
/// web view.
/// </summary>
public partial class ReplayPlayerView
{
    private const double CardTipMargin = 16;

    private void SetUpCardTip()
    {
        CardTipImage.Width = CardPreviewLayout.CardWidth;
        CardTipImage.Height = CardPreviewLayout.CardHeight;
        CardTipBattlegroundsImage.Width = CardPreviewLayout.BattlegroundsCardWidth;
        CardTipBattlegroundsImage.Height = CardPreviewLayout.BattlegroundsCardHeight;
        // Hidden or moved (another tab detaches the view): the tooltip follows.
        PropertyChanged += (_, e) =>
        {
            if (ReferenceEquals(e.Property, IsVisibleProperty))
            {
                UpdateCardTip();
            }
        };
        WebHost.PropertyChanged += (_, e) =>
        {
            if (ReferenceEquals(e.Property, BoundsProperty) && CardTip.IsOpen)
            {
                UpdateCardTip();
            }
        };
        DetachedFromVisualTree += (_, _) => CardTip.IsOpen = false;
    }

    /// <summary>The tooltip open while the page shows and tells a card; placed again as the card or the board changes.</summary>
    private void UpdateCardTip()
    {
        var show = _model is { ShowCardTip: true } && _web is not null && IsEffectivelyVisible && WebHost.Bounds.Width > 0;
        if (!show)
        {
            CardTip.IsOpen = false;
            return;
        }

        var battlegrounds = _model!.CardTipBattlegrounds is not null;
        var width = battlegrounds ? CardPreviewLayout.BattlegroundsCardWidth : CardPreviewLayout.CardWidth;
        var height = battlegrounds ? CardPreviewLayout.BattlegroundsCardHeight : CardPreviewLayout.CardHeight;
        CardTip.HorizontalOffset = _model.CardTipOnRight ? Math.Max(0, WebHost.Bounds.Width - width - CardTipMargin) : CardTipMargin;
        CardTip.VerticalOffset = Math.Max(0, (WebHost.Bounds.Height - height) / 2);
        CardTip.IsOpen = true;
    }

    /// <summary>For the render check: the tooltip's content while it is open, else null.</summary>
    internal Control? CardTipShown => CardTip.IsOpen ? CardTip.Child : null;
}
