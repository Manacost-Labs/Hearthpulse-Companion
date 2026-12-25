using System.Windows;
using System.Windows.Media;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>Where a panel the player has not moved stands and how much room it takes: its default spot on any screen, clear of End Turn, the counts and the panels of its column.</summary>
public sealed partial class MovablePanel
{
    /// <summary>
    /// The XAML margin is a spot on the game's own screen (the mulligan strip under the offered cards), in units of a
    /// 1080-high screen: it must not grow or shrink with the player's overlay scale, only the panel's content does.
    /// </summary>
    public bool GameAnchored { get; set; }

    /// <summary>
    /// The XAML margin is a spot on the game's screen beside its board (the turn timers by the hero portraits), not on
    /// its cards: the margin keeps that spot at any overlay scale as <see cref="GameAnchored"/> does, but the panel still
    /// unlocks and moves like any other.
    /// </summary>
    public bool GameSpot { get; set; }

    /// <summary>
    /// The panel holds a long list (the deck, the Arena draft, the counters): its content is held to the room it has on
    /// the screen (<see cref="PanelLayout.Room"/>), so the list inside scrolls instead of running off the bottom (D1).
    /// </summary>
    public bool FitsHeight { get; set; }

    /// <summary>The panel is a card list End Turn may stand in: it narrows beside the button and its rows go round it (<see cref="CardRowLayout.HoleAt"/>).</summary>
    public bool AvoidsEndTurn { get; set; }

    /// <summary>The default spot moves toward the centre when the player's card list reaches it (a narrow screen, a large overlay).</summary>
    public bool BesideList { get; set; }

    /// <summary>
    /// The XAML left margin is a spot in the table's bottom left corner (the counters), given for a 16:9 screen:
    /// <see cref="PanelLayout.CornerLeft"/>. Used with <see cref="GameSpot"/>.
    /// </summary>
    public bool TableCorner { get; set; }

    /// <summary>
    /// The XAML left margin (the right one of a panel at the right) is a spot of the table on a 16:9 screen:
    /// <see cref="PanelLayout.TableLeft"/>. Used with <see cref="GameSpot"/>.
    /// </summary>
    public bool OnTable { get; set; }

    /// <summary>
    /// Id of the panel under this one in its column (the counters under the opponent's list): a fitted panel at its
    /// default spot at the top runs down to it, never over it.
    /// </summary>
    public string? EndsAbove { get; set; }

    /// <summary>The panel stands left of End Turn and ends above it (<see cref="PanelLayout.AboveEndTurn"/>). Used with <see cref="FitsHeight"/>.</summary>
    public bool EndsAboveTurn { get; set; }

    /// <summary>
    /// The panel stands left of the number of cards in the opponent's deck ("opponent-deck-count") while that shows, and
    /// narrows by as much (<see cref="PanelLayout.LeftOfCount"/>), and right of the opponent's Secrets where a list still
    /// fits there (<see cref="PanelLayout.RightOfSecrets"/>).
    /// </summary>
    public bool ClearsCount { get; set; }

    /// <summary>A <see cref="ClearsCount"/> panel with no room right of the Secrets hides while they show, instead of lying on them.</summary>
    public bool YieldsToSecrets { get; set; }

    private bool _yields;

    private RowScroll? _rows;
    private RowHole _hole;
    private double _overlayScale = 1;

    /// <summary>Holds a <see cref="FitsHeight"/> panel's content to its room; the overlay calls it after each layout pass.</summary>
    public void FitHeight(IEnumerable<MovablePanel> panels)
    {
        if (!FitsHeight || Content is not FrameworkElement content || Surface is not { ActualHeight: > 0 } surface || Visibility != Visibility.Visible || ActualHeight <= 0)
        {
            return;
        }

        var origin = TranslatePoint(new Point(0, 0), surface);
        (double, double, double)? below = null;
        if (EndsAbove is { } id && panels.FirstOrDefault(p => p.Id == id) is { IsVisible: true, ActualHeight: > 0 } other)
        {
            var corner = other.TranslatePoint(new Point(0, 0), surface);
            below = (corner.X, corner.X + (other.ActualWidth * other._scale.ScaleX), corner.Y);
        }

        var room = PanelLayout.Room(origin.Y, ActualHeight * _scale.ScaleY, origin.X, ActualWidth * _scale.ScaleX, surface.ActualHeight,
            _saved is not null, VerticalAlignment == VerticalAlignment.Bottom, below);
        if (EndsAboveTurn && _saved is null)
        {
            room = Math.Min(room, Math.Max(PanelLayout.FitFloor, PanelLayout.AboveEndTurn(_overlayScale) - origin.Y));
        }

        // The content's own height limit, in its units: the panel's scale sits outside it.
        var max = Math.Floor((room / _scale.ScaleY) - (ActualHeight - content.ActualHeight));
        if (Math.Abs((double.IsInfinity(content.MaxHeight) ? double.MaxValue : content.MaxHeight) - max) > 0.5)
        {
            content.MaxHeight = max;
        }

        if (AvoidsEndTurn && (_rows ??= content.FindName("Rows") as RowScroll) is { ActualHeight: > 0 } rows)
        {
            var top = rows.TranslatePoint(new Point(0, 0), content).Y;
            var hole = CardRowLayout.HoleAt(surface.ActualWidth, _overlayScale, origin.X, ActualWidth * _scale.ScaleX,
                origin.Y + (top * _scale.ScaleY), _scale.ScaleY, content.ActualHeight - top - rows.ActualHeight, panels.Any(p => p.Id == "turn-timer" && p.Shown && p._saved is null));
            GoRound(content, rows, top, hole);
        }
    }

    /// <summary>Keeps a <see cref="ClearsCount"/> panel between the opponent's Secrets and their count; the overlay calls it after each layout pass.</summary>
    public void ClearCount(IEnumerable<MovablePanel> panels)
    {
        if (!ClearsCount || !_defaultsCaptured || Surface is not { ActualWidth: > 0 } surface)
        {
            return;
        }

        if (_saved is not null)
        {
            Yield(false);
            return;
        }

        var (right, width) = PanelLayout.LeftOfCount(_defaultMargin.Right, surface.ActualWidth, Edges("opponent-deck-count"));
        var room = PanelLayout.RightOfSecrets(surface.ActualWidth - right, width, Edges("secrets"));
        width = room ?? width;
        Yield(YieldsToSecrets && room is null);
        if (Math.Abs(Margin.Right - right) > 0.5)
        {
            Margin = new Thickness(Margin.Left, Margin.Top, right, Margin.Bottom);
        }

        if (Math.Abs(CardList.GetAcross(this) - width) > 0.5)
        {
            CardList.SetAcross(this, width);
        }

        (double Left, double Right)? Edges(string id) =>
            panels.FirstOrDefault(p => p.Id == id) is { Visibility: Visibility.Visible, Shown: true, ActualWidth: > 0 } other && other.TranslatePoint(default, surface) is { X: var x }
                ? (x, x + (other.ActualWidth * other._scale.ScaleX))
                : null;
    }

    private void Yield(bool on)
    {
        if (_yields != on)
        {
            _yields = on;
            UpdateState();
        }
    }

    private void GoRound(FrameworkElement content, RowScroll rows, double top, RowHole hole)
    {
        if (hole == _hole)
        {
            return;
        }

        _hole = hole;
        rows.SetValue(CardList.HoleProperty, hole);
        content.Clip = hole.IsNone ? null : new GeometryGroup
        {
            Children =
            {
                new RectangleGeometry(new Rect(-100, -100, 2000, top + hole.Top + 100)),
                new RectangleGeometry(new Rect(-100, top + hole.Bottom, 2000, 4000)),
            },
        };
    }

    /// <summary>Places the panel from settings for the current surface size.</summary>
    /// <param name="overlayScale">The player's overlay scale, which a <see cref="GameAnchored"/> default margin undoes.</param>
    public void Apply(PanelPlacement? placement, Size surface, double overlayScale = 1)
    {
        CaptureDefaults();
        _overlayScale = overlayScale;
        var across = CardRowLayout.WidthAt(surface.Width, overlayScale);
        CardList.SetAcross(this, AvoidsEndTurn && placement is null ? across : CardRowLayout.Width);
        if (placement is null)
        {
            _saved = null;
            HorizontalAlignment = _defaultHorizontal;
            VerticalAlignment = _defaultVertical;
            var divisor = PanelLayout.DefaultMarginDivisor(GameAnchored || GameSpot, overlayScale);
            var left = _defaultMargin.Left / divisor;
            left = BesideList ? Math.Min(left, surface.Width - (2 * (across + 32)))
                : TableCorner ? PanelLayout.CornerLeft(_defaultMargin.Left, surface.Width, overlayScale)
                : OnTable ? PanelLayout.TableLeft(_defaultMargin.Left, surface.Width, overlayScale)
                : left;
            var right = OnTable && HorizontalAlignment == HorizontalAlignment.Right
                ? PanelLayout.TableLeft(_defaultMargin.Right, surface.Width, overlayScale)
                : _defaultMargin.Right / divisor;
            Margin = new Thickness(left, _defaultMargin.Top / divisor, right, _defaultMargin.Bottom / divisor);
            SetScale(1);
            return;
        }

        SetScale(PanelLayout.PlacedScale(placement));
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        var (x, y) = PanelLayout.PlacedSpot(placement, surface.Width, surface.Height);
        _saved = new Point(x, y);
        Margin = new Thickness(_saved.Value.X, _saved.Value.Y, 0, 0);
        KeepOnScreen();
    }
}
