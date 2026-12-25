using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking.Counters;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The overlay's counter chip as built from a counter view (shared presentation, <c>OverlayModels.cs</c>): the goal's
/// progress, the opened card's lists cut at eight, what it holds, and value equality over the lists, which keeps an
/// unchanged chip from being rebuilt on every snapshot.
/// </summary>
public sealed class CounterChipTests
{
    private static CounterView View(double? progress = null, int? goal = null, IReadOnlyList<string>? details = null) =>
        new("corpses", "Corpses", "3", progress, false, "RLK_123", "Corpses you have", details ?? [], true) { Goal = goal };

    private static List<CounterCard> Cards(int count, int copies = 1) =>
        Enumerable.Range(1, count).Select(i => new CounterCard($"CARD_{i}", $"Card {i}", copies)).ToList();

    [Fact]
    public void A_goal_gives_the_opened_card_its_progress_and_a_plain_count_has_none()
    {
        var goal = CounterChip.From(View(progress: 0.5, goal: 4), expanded: false);
        Assert.Equal((true, 0.5), (goal.HasProgress, goal.Progress));

        var plain = CounterChip.From(View(), expanded: false);
        Assert.Equal((false, 0.0), (plain.HasProgress, plain.Progress));
    }

    [Fact]
    public void The_opened_card_lists_stop_at_eight_cards_and_say_how_many_more()
    {
        var view = View() with { Counted = Cards(11, copies: 2), RelatedCards = Cards(9) };

        var chip = CounterChip.From(view, expanded: false);

        Assert.Equal(8, chip.Counted.Count);
        Assert.All(chip.Counted, c => Assert.Equal("×2", c.Count));
        Assert.Equal(Loc.F("Overlay.Counter.More", 3), chip.MoreCounted);
        Assert.Equal(8, chip.Related.Count);
        // A related card's copies only show when there are several.
        Assert.All(chip.Related, c => Assert.Equal(string.Empty, c.Count));
        Assert.Equal(Loc.F("Overlay.Counter.More", 1), chip.MoreRelated);
    }

    [Fact]
    public void Lists_of_eight_or_fewer_have_no_more_line_and_goal_parts_keep_their_state()
    {
        var view = View() with
        {
            Counted = Cards(8),
            Parts = [new("P1", "First", 0, true), new("P2", "Second", 0, false), new("P3", "Third", 0)],
        };

        var chip = CounterChip.From(view, expanded: false);

        Assert.Equal(string.Empty, chip.MoreCounted);
        Assert.Equal([true, false, false], chip.Parts.Select(p => p.Done));
        Assert.All(chip.Parts, p => Assert.True(p.IsPart));
    }

    [Fact]
    public void An_opened_counter_says_what_it_counts_even_with_nothing_counted()
    {
        var plain = CounterChip.From(View(), expanded: true);
        Assert.Equal((true, "Corpses you have"), (plain.Expanded, plain.Description));

        var detailed = CounterChip.From(View(details: ["Ghoul", "Abomination"]), expanded: true);
        Assert.True(detailed.Expanded);
        Assert.Equal("Corpses you have" + Environment.NewLine + "Ghoul" + Environment.NewLine + "Abomination", detailed.Tooltip);
        Assert.Equal("Corpses you have", detailed.Description);
        Assert.False(CounterChip.From(View(details: ["Ghoul"]), expanded: false).Expanded);
    }

    [Fact]
    public void A_row_names_only_the_counters_its_art_does_not_tell_apart()
    {
        CounterChip Chip(string id, string? icon) => CounterChip.From(View() with { Id = id, IconCardId = icon }, expanded: false);

        var row = CounterChip.WithTitles([Chip("a", "BG_A"), Chip("b", "BG_B"), Chip("c", "BG_B"), Chip("d", null)]);

        Assert.Equal([false, true, true, true], row.Select(c => c.ShowsTitle));
        Assert.True(Chip("e", "BG_E").ShowsTitle);
        Assert.NotEqual(Chip("e", "BG_E"), Chip("e", "BG_E") with { ShowsTitle = false });
    }

    [Fact]
    public void Chips_built_twice_from_equal_views_are_equal_and_a_changed_list_is_not()
    {
        var view = View(progress: 0.5, goal: 4, details: ["Ghoul"]) with { Counted = Cards(3), RelatedCards = Cards(2) };

        var first = CounterChip.From(view, expanded: true);
        var again = CounterChip.From(view with { Counted = Cards(3), RelatedCards = Cards(2) }, expanded: true);
        var changed = CounterChip.From(view with { Counted = Cards(4) }, expanded: true);

        Assert.NotSame(first.Counted, again.Counted);
        Assert.Equal(first, again);
        Assert.Equal(first.GetHashCode(), again.GetHashCode());
        Assert.NotEqual(first, changed);
        Assert.NotEqual(first, CounterChip.From(view, expanded: false));
    }
}
