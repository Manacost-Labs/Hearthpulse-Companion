using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The card lists of the WPF overlay window laid out for real, in every look: no row under End Turn, whole names, a long
/// deck name whole in its tip, no panel behind the tiles and the capsules. The Avalonia twin: LocBindingTests.DeckLooks.
/// </summary>
public sealed class OverlayDeckLooksTests
{
    private const string LongDeck = "Жрец тьмы на воскрешениях и очень длинных комбинациях";

    [Theory]
    [InlineData(DeckStyle.List, 1920, 1.0)]
    [InlineData(DeckStyle.List, 1440, 1.0)]
    [InlineData(DeckStyle.Tiles, 1440, 1.0)]
    [InlineData(DeckStyle.Capsules, 1440, 1.0)]
    [InlineData(DeckStyle.List, 1440, 1.4)]
    [InlineData(DeckStyle.Tiles, 1440, 1.4)]
    [InlineData(DeckStyle.Capsules, 1440, 1.4)]
    [InlineData(DeckStyle.List, 1920, 1.6)]
    public void No_row_of_a_long_deck_lies_under_end_turn(DeckStyle look, int width, double scale) => WpfThread.RunThemed(() =>
    {
        var root = Overlay(look, width, scale);
        var button = new Rect((width / 2) + 545, 448, 120, 97);
        var rows = Descendants<CardRow>(Panel(root, "deck")).ToList();
        Assert.Equal(32, rows.Count);
        AssertClear();

        // The list too long for both sides scrolls, and its last row comes into sight
        var scroll = Descendants<RowScroll>(Panel(root, "deck")).Single();
        if (scroll.ScrollableHeight > 0 && width == 1440)
        {
            scroll.ScrollToEnd();
            Settle(root, width);
            AssertClear();
            Assert.True(rows[^1].ActualHeight > 0);
        }

        void AssertClear()
        {
            foreach (var row in rows.Where(r => r.ActualHeight > 0))
            {
                var at = row.TransformToAncestor(root).TransformBounds(new Rect(row.RenderSize));
                at.Inflate(-0.5, -0.5);
                Assert.False(at.IntersectsWith(button), $"{row.Row?.Name}: {at}");
            }
        }
    });

    [Theory]
    [InlineData(DeckStyle.List)]
    [InlineData(DeckStyle.Tiles)]
    [InlineData(DeckStyle.Capsules)]
    public void Only_the_list_has_a_panel_behind_it_and_every_name_is_whole(DeckStyle look) => WpfThread.RunThemed(() =>
    {
        var root = Overlay(look, 1920, 1);
        foreach (var id in new[] { "deck", "opponent" })
        {
            var content = ((UserControl)Panel(root, id).Content).Content;
            var plate = content as Border ?? ((Grid)content).Children.OfType<Border>().Single();
            Assert.Equal(look == DeckStyle.List, plate.Background is not null);
            Assert.Equal(look == DeckStyle.List, plate.BorderThickness.Left > 0);
        }

        foreach (var row in Descendants<CardRow>(Panel(root, "deck")))
        {
            // The names are taken when a row is drawn; off the screen that takes a picture of it
            new System.Windows.Media.Imaging.RenderTargetBitmap(260, 40, 96, 96, PixelFormats.Pbgra32).Render(row);
            Assert.Equal(row.Row!.Name, $"{row.DrawnName.First} {row.DrawnName.Second}".Trim());
        }
    });

    /// <summary>On a narrow screen End Turn stands in the list: each part is a whole plate, and its rows keep clear of its edge.</summary>
    [Theory]
    [InlineData(DeckStyle.List, 1440, true)]
    [InlineData(DeckStyle.List, 1920, false)]
    [InlineData(DeckStyle.Tiles, 1440, false)]
    public void End_turn_breaks_the_list_into_two_whole_plates(DeckStyle look, int width, bool broken) => WpfThread.RunThemed(() =>
    {
        var deck = Panel(Overlay(look, width, 1), "deck");
        var content = (UserControl)deck.Content;
        var at = (RowHole)content.GetValue(CardList.BreakProperty);
        Assert.Equal(broken, !at.IsNone);
        Assert.Single(Descendants<PlateBreak>(deck));
        if (!broken)
        {
            return;
        }

        var plates = PlateBreak.Plates(content.RenderSize, at);
        Assert.NotNull(content.Clip);
        foreach (var row in Descendants<CardRow>(deck).Where(r => r.ActualHeight > 0))
        {
            var box = row.TransformToAncestor(content).TransformBounds(new Rect(row.RenderSize));
            Assert.Contains(plates, p => box.Top >= p.Top + 6 && box.Bottom <= p.Bottom - 6);
        }
    });

    /// <summary>A long game under a large overlay: the opponent's rows get lower and stay on the screen, all in sight.</summary>
    [Theory]
    [InlineData(DeckStyle.List)]
    [InlineData(DeckStyle.Tiles)]
    [InlineData(DeckStyle.Capsules)]
    public void The_opponents_long_list_stays_on_the_screen(DeckStyle look) => WpfThread.RunThemed(() =>
    {
        var root = Overlay(look, 1440, 1.4);
        var panel = Panel(root, "opponent");
        Assert.InRange(panel.TransformToAncestor(root).TransformBounds(new Rect(panel.RenderSize)).Bottom, 900, 1080);
        Assert.Equal(0, Descendants<RowScroll>(panel).Single().ScrollableHeight);
        Assert.All(Descendants<CardRow>(panel), row => Assert.True(row.ActualHeight >= CardRowLayout.MinHeight));
    });

    [Fact]
    public void A_long_deck_name_is_cut_in_the_header_and_whole_in_its_tip() => WpfThread.RunThemed(() =>
    {
        var deck = Panel(Overlay(DeckStyle.List, 1920, 1), "deck");
        var title = Descendants<TextBlock>(deck).Single(t => t.Name == "DeckTitle");
        Assert.Equal((LongDeck, LongDeck, TextTrimming.CharacterEllipsis), (title.Text, CardPreview.GetCaption(title), title.TextTrimming));
        Assert.True(title.ActualWidth <= 260);

        deck = Panel(Overlay(DeckStyle.Tiles, 1920, 1), "deck");
        var tile = Descendants<OutlinedText>(deck).Single(t => t.Name == "DeckTileTitle");
        Assert.Equal((LongDeck, 2), (tile.Text, tile.Lines));
        Assert.InRange(tile.ActualHeight, tile.Size * 2, tile.Size * 3);
        Assert.Contains(LongDeck, CardPreview.GetCaption((DependencyObject)tile.Parent)!, StringComparison.Ordinal);
    });

    [Fact]
    public void A_row_under_the_mouse_is_lit_until_the_mouse_leaves() => WpfThread.RunThemed(() =>
    {
        var row = new CardRow();
        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
        Assert.True(row.Lit);
        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
        Assert.False(row.Lit);
    });

    private static FrameworkElement Overlay(DeckStyle look, int width, double scale)
    {
        var settings = new AppSettings { OverlayScale = scale, DeckStyle = look };
        var model = new OverlayViewModel();
        var window = new OverlayWindow(model, settings);
        var root = (FrameworkElement)window.Content;
        // The window is never put on screen: it learns its panels when loaded, so it is told it was.
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var cards = Enumerable.Range(0, 32).Select(i => new DeckCardRow($"X_{i}", $"Исследовательница Света и Тьмы {i}", i / 3, i % 3, 2, "RARE", 0.1, false)).ToList();
        var view = new ConstructedView(5, LongDeck, true, "HERO_09", "PRIEST", "HERO_08", "MAGE", null, cards, 18, 4,
            [.. Enumerable.Range(0, 21).Select(i => new PlayedCard($"P_{i}", $"Ледяная стрела {i}", i / 3, 1, 1 + i, false))], [], 14, 3, 0, null, null);
        model.Update(LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = view }, CardDb.Empty, settings, null);
        window.LayOutFor(width, 1080);
        Settle(root, width);
        return root;
    }

    /// <summary>The panels take their height and go round the button after a layout pass, so there are a few.</summary>
    private static void Settle(FrameworkElement root, int width)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            root.Measure(new Size(width, 1080));
            root.Arrange(new Rect(0, 0, width, 1080));
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            root.UpdateLayout();
        }
    }

    private static MovablePanel Panel(DependencyObject root, string id) => Descendants<MovablePanel>(root).Single(p => p.Id == id);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
