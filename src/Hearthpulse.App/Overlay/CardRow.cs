using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// One card of an overlay list drawn by one element: cost, name over the art, copies, rarity, in the look around it
/// (<see cref="CardList.LookProperty"/>, geometry in <see cref="CardRowLayout"/>). The name is always whole. A row whose
/// copies moved lights once when motion is on; at rest nothing runs. Same as the Avalonia CardRow.
/// </summary>
public sealed class CardRow : FrameworkElement
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(ICardRow), typeof(CardRow),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((CardRow)d).OnRow(e.NewValue as ICardRow)));

    /// <summary>The room of the sign before the name of a card made during the game.</summary>
    private const double CreatedMark = 14;

    private readonly TokenArt _art;
    private AnimationClock? _flash;

    public CardRow()
    {
        _art = new(this, cardId => Row?.CardId == cardId, ArtKind.Tile);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        OverlayHit.SetInteractive(this, true);
    }

    public ICardRow? Row { get => (ICardRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }

    /// <summary>The name as last drawn: its lines and size.</summary>
    internal (string First, string Second, double Size) DrawnName { get; private set; }

    private void OnRow(ICardRow? row)
    {
        CardPreview.SetCardId(this, row?.CardId);
        CardPreview.SetCaption(this, row?.Tip);
        _flash = null;
        if (row is { Changed: true } && Motion.On)
        {
            var clock = new DoubleAnimation(1, 0, CardRowLayout.Flash) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } }.CreateClock();
            clock.Completed += (_, _) => _flash = _flash == clock ? null : _flash;
            _flash = clock;
        }
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CardList.LookProperty || e.Property == CardList.LeftProperty || e.Property == MovablePanel.CompactProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() =>
        new MedalPainter.NamedPeer(this, () => Row is not { } row ? string.Empty : CardRowLayout.CountText(row, DeckStyle.List) is { Length: > 0 } count ? $"{row.Name}, {count}" : row.Name);

    protected override Size MeasureOverride(Size availableSize) => new(double.IsInfinity(availableSize.Width) ? CardRowLayout.Width : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? CardRowLayout.Height(CardList.GetLook(this), MovablePanel.GetCompact(this)) : availableSize.Height);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        if (Row is not { } row || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var look = CardList.GetLook(this);
        var left = CardList.GetLeft(this);
        var countText = CardRowLayout.CountText(row, look);
        var ink = MedalPainter.Brush(this, row.Gone ? "Faint" : row.Rarity == "LEGENDARY" ? "RarityLegendary" : "Text");
        var plan = CardRowLayout.Plan(look, left, ActualWidth, ActualHeight, TextWidth(countText, 15), TextWidth(row.Note, 12), CardRowLayout.HasGem(row, look));
        var bounds = new Rect(0, 0, ActualWidth, ActualHeight);

        dc.PushClip(new RectangleGeometry(bounds));
        var capsule = look == DeckStyle.Capsules;
        var shape = capsule ? Capsule(bounds, left) : bounds;
        var radius = capsule ? shape.Height / 2 : 0;
        if (capsule)
        {
            dc.PushClip(new RectangleGeometry(shape, radius, radius));
        }

        dc.DrawRectangle(MedalPainter.Brush(this, "Row"), null, bounds);
        DrawArt(dc, row, plan);
        if (_flash is not null)
        {
            dc.PushOpacity(0, _flash);
            dc.DrawRectangle(MedalPainter.Brush(this, "AccentLine"), null, bounds);
            dc.Pop();
        }

        if (look == DeckStyle.List)
        {
            dc.DrawRectangle(MedalPainter.Brush(this, "Surface3"), null, new Rect(plan.Count.X, plan.Count.Y, plan.Count.Width, plan.Count.Height));
        }

        if (capsule)
        {
            dc.Pop();
        }

        dc.PushOpacity(row.Gone ? 0.4 : 1);
        if (plan.Bar > 0)
        {
            dc.DrawRectangle(MedalPainter.Brush(this, RarityKey(row)), null, new Rect(0, 0, plan.Bar, ActualHeight));
        }

        ManaCost.Draw(dc, this, row.Cost.ToString(CultureInfo.CurrentCulture), plan.CostX, (ActualHeight - plan.CostSize) / 2, plan.CostSize);
        DrawGem(dc, row, plan);
        dc.Pop();

        DrawName(dc, row, plan, ink);
        if (countText.Length > 0)
        {
            var box = new Rect(plan.Count.X, plan.Count.Y, plan.Count.Width, plan.Count.Height);
            if (look != DeckStyle.List)
            {
                dc.DrawRoundedRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, box, 4, 4);
            }

            MedalPainter.DrawText(this, dc, countText, countText.Length > 2 ? plan.CountSize * 0.75 : plan.CountSize, ink, new Point(box.X + (box.Width / 2), ActualHeight / 2));
        }

        if (row.Note.Length > 0)
        {
            var note = MedalPainter.Text(this, row.Note, 12, MedalPainter.Brush(this, row.NoteKey));
            dc.DrawText(note, new Point(plan.NoteRight - note.Width, (ActualHeight - note.Height) / 2));
        }

        DrawEdge(dc, row, look, shape, radius);
        dc.Pop();
    }

    /// <summary>The capsule runs off the screen's edge: only its inner end is round.</summary>
    private static Rect Capsule(Rect bounds, bool left)
    {
        var edge = CardRowLayout.CapsuleEdge;
        return new Rect(left ? -bounds.Height : edge, edge, bounds.Width + bounds.Height - edge, Math.Max(0, bounds.Height - (2 * edge)));
    }

    private double TextWidth(string text, double size) =>
        text.Length == 0 ? 0 : MedalPainter.Text(this, text, size, Brushes.Transparent).WidthIncludingTrailingWhitespace;

    private static string RarityKey(ICardRow row) => row.Rarity switch
    {
        "RARE" => "RarityRare",
        "EPIC" => "RarityEpic",
        "LEGENDARY" => "RarityLegendary",
        _ => "RarityCommon",
    };

    private void DrawArt(DrawingContext dc, ICardRow row, in CardRowPlan plan)
    {
        if (MovablePanel.GetCompact(this) || plan.ArtWidth <= 0 || _art.Of(row.CardId) is not { } art)
        {
            return;
        }

        var box = new Rect(plan.ArtX, 0, plan.ArtWidth, ActualHeight);
        var fill = new ImageBrush(art) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
        fill.Freeze();
        dc.PushOpacity(row.Gone ? 0.22 : 1);
        dc.DrawRectangle(fill, null, box);
        dc.Pop();
        // A hair wider than the art, so no line of it shows at its left edge
        dc.DrawRectangle(MedalPainter.Brush(this, "TileArtFade"), null, new Rect(box.X - 1, 0, box.Width + 1, box.Height));
    }

    private void DrawGem(DrawingContext dc, ICardRow row, in CardRowPlan plan)
    {
        if (plan.Gem <= 0)
        {
            return;
        }

        var side = plan.Gem;
        dc.PushTransform(new RotateTransform(45, plan.GemX, ActualHeight / 2));
        dc.DrawRectangle(MedalPainter.Brush(this, MedalLayout.PlateKey), null, new Rect(plan.GemX - (side / 2) - 2, (ActualHeight - side) / 2 - 2, side + 4, side + 4));
        dc.DrawRectangle(MedalPainter.Brush(this, RarityKey(row)), null, new Rect(plan.GemX - (side / 2), (ActualHeight - side) / 2, side, side));
        dc.Pop();
    }

    private void DrawName(DrawingContext dc, ICardRow row, in CardRowPlan plan, Brush ink)
    {
        var size = plan.NameSize;
        var start = plan.NameX + (row.Created ? CreatedMark : 0);
        DrawnName = CardRowLayout.SetName(row.Name, plan.NameX + plan.NameWidth - start, ActualHeight, size, text => NameText(text, size, ink).WidthIncludingTrailingWhitespace);
        var (first, second, set) = DrawnName;
        var middle = ActualHeight / 2;
        var half = second.Length > 0 ? set * CardRowLayout.LineHeight / 2 : 0;
        Line(first, middle - half);
        if (second.Length > 0)
        {
            Line(second, middle + half);
        }

        if (row.Created)
        {
            var mark = new FormattedText("\U000F0674", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(TryFindResource("IconFont") as FontFamily ?? TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11,
                MedalPainter.Brush(this, "Accent"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(mark, new Point(plan.NameX, middle - (mark.Height / 2)));
        }

        void Line(string text, double centre)
        {
            var laid = NameText(text, set, ink);
            var at = new Point(start, centre - (laid.Height / 2));
            if (!row.Gone)
            {
                var shade = NameText(text, set, MedalPainter.Brush(this, "TileNameShadow"));
                foreach (var (x, y) in Around)
                {
                    dc.DrawText(shade, new Point(at.X + x, at.Y + y));
                }
            }

            dc.DrawText(laid, at);
        }
    }

    private static readonly (double X, double Y)[] Around = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

    private FormattedText NameText(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void DrawEdge(DrawingContext dc, ICardRow row, DeckStyle look, Rect shape, double radius)
    {
        if (look != DeckStyle.Capsules)
        {
            if (IsMouseOver)
            {
                dc.DrawRectangle(null, Line("Accent", 2), Rect.Inflate(shape, -1, -1));
            }

            return;
        }

        var key = IsMouseOver ? "Text" : !row.Gone && row.Rarity is ("RARE" or "EPIC" or "LEGENDARY") ? RarityKey(row) : MedalLayout.PlateKey;
        var around = Rect.Inflate(shape, CardRowLayout.CapsuleEdge / 2, CardRowLayout.CapsuleEdge / 2);
        dc.DrawRoundedRectangle(null, Line(key, CardRowLayout.CapsuleEdge), around, radius + 1, radius + 1);
    }

    private Pen Line(string key, double thickness)
    {
        var pen = new Pen(MedalPainter.Brush(this, key), thickness);
        pen.Freeze();
        return pen;
    }
}
