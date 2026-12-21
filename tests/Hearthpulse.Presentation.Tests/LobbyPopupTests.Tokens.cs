using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

public sealed partial class LobbyPopupTests
{
    /// <summary>What every token draws whatever its keywords (a golden one its gold frame instead).</summary>
    private static readonly string[] Always = ["Portrait", "Frame", "TierShield", "AttackGem", "HealthDrop"];

    /// <summary>
    /// The WPF popup as drawn (AC8): the header's numbers and plate, the fight dots 10 across, the tribe icon, and on the
    /// plate one token 88 x 120 per minion, 2 apart, each the game's minion: one MinionToken bound to the minion's face draws
    /// Taunt's shield, the portrait in the frame's slot, the frame, exactly the effects of its keywords, the tier shield and
    /// the stats, nothing under it.
    /// Both rows of the made-up board are drawn, so an effect bound to another keyword's flag fails. Then a late-game board:
    /// every token keeps one geometry with every effect and stats up to int.MaxValue.
    /// </summary>
    [Fact]
    public void Wpf_popup_draws_each_token_with_exactly_its_keyword_effects() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var seen = Bob with { LastBoard = KeywordBoard().Take(7).ToList(), Armor = 4 };
        var view = View([seen]) with { Combats = [new CombatRecord(5, 5, "HERO_BOB", "Loss", 4, 0), new CombatRecord(7, 5, "HERO_BOB", "Win", 0, 6)] };
        model.Update(Live(view), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);

        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        List<System.Windows.Controls.Grid> Lay()
        {
            // Twice: the second pass arranges the parentless panel at the size the first one found once every change was in.
            for (var pass = 0; pass < 2; pass++)
            {
                panel.Measure(new System.Windows.Size(1920, 1080));
                panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                panel.UpdateLayout();
            }

            return Descendants<System.Windows.Controls.Grid>(panel).Where(g => g.Name == "Token" && Shown(g, panel)).ToList();
        }

        var tokens = Lay();
        Assert.Equal(672, panel.ActualWidth, 6);
        Assert.Equal(7, tokens.Count);
        Assert.All(tokens, t => Assert.Equal((88.0, 120.0), (t.ActualWidth, t.ActualHeight)));
        T Part<T>(System.Windows.FrameworkElement token, string name) where T : System.Windows.FrameworkElement => Descendants<T>(token).Single(e => e.Name == name);
        Hearthpulse.App.Overlay.MinionToken Art(System.Windows.FrameworkElement token) => Part<Hearthpulse.App.Overlay.MinionToken>(token, "Art");
        string[] Effects(System.Windows.FrameworkElement token) => [.. Hearthpulse.App.Overlay.TokenGeometry.PartsOf(Art(token).Face!).Select(p => p.ToString()).Except(Always)];
        Assert.Equal([[], ["TauntShield"], ["ShieldBubble"], ["WindGusts"], ["MegaGusts"], ["MegaGusts"], ["RebornRing"]], tokens.Select(Effects));
        // Every token draws its frame, the tier shield and both stats; nothing under it names a keyword (the game draws no chips).
        Assert.All(tokens, t => Assert.Equal(Always, Hearthpulse.App.Overlay.TokenGeometry.PartsOf(Art(t).Face!).Select(p => p.ToString()).Intersect(Always)));
        Assert.All(tokens, t => Assert.DoesNotContain(Descendants<Hearthpulse.App.Overlay.BgIcon>(t), i => Shown(i, t)));
        Assert.All(tokens, t => Assert.Equal(1, Art(t).Face!.Tier));
        Assert.All(tokens, t => Assert.Same(((Hearthpulse.App.Overlay.LobbyMinion)t.DataContext).Face, Art(t).Face));

        // Seven tokens fill the plate's 628 with 2 between them.
        double Left(System.Windows.FrameworkElement e) => e.TranslatePoint(default, panel).X;
        Assert.All(tokens.Zip(tokens.Skip(1)), pair => Assert.Equal(90, Left(pair.Second) - Left(pair.First), 3));
        Assert.True(Left(tokens[0]) >= 0 && Left(tokens[^1]) + 88 <= panel.ActualWidth);

        // Taunt's shield is the game's picture (Assets/BgKeywords, cut at 3 pixels a unit) filling the cell, decoded once and
        // shared by every token; the drawing paints the frame round the portrait (its slot Surface4 while the art is not in
        // memory), the attack gem and nothing past them.
        var picture = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(Hearthpulse.App.Overlay.TokenEffects.Taunt);
        Assert.Equal((264, 360), (picture.PixelWidth, picture.PixelHeight));
        var drawn = new System.Windows.Media.Imaging.RenderTargetBitmap(88, 120, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        drawn.Render(Art(tokens[0]));
        byte Alpha(int x, int y)
        {
            var pixel = new byte[4];
            drawn.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return pixel[3];
        }

        // The frame's ring left of the portrait, the attack gem; not the portrait it frames, not the cell's corner.
        Assert.True(Alpha(13, 62) >= 200);
        Assert.Equal(255, Alpha((int)Hearthpulse.App.Overlay.TokenGeometry.AttackNumber.X, (int)Hearthpulse.App.Overlay.TokenGeometry.AttackNumber.Y));
        Assert.Equal(255, Alpha(44, 62));
        Assert.Equal(0, Alpha(1, 1));
        Assert.Equal(0, Alpha(13, 20));
        Assert.Equal("MW, 3/5, Windfury, Mega-Windfury", System.Windows.Automation.AutomationProperties.GetName(tokens[5]));

        // The header: place 4 on the portrait, 32 health and 4 armor as numbers, the words kept for UI Automation.
        var texts = Descendants<System.Windows.Controls.TextBlock>(panel).Where(t => Shown(t, panel)).Select(t => t.Text).ToList();
        Assert.Contains("4", texts);
        Assert.Contains("32", texts);
        Assert.DoesNotContain(texts, t => t.Contains("HP", StringComparison.Ordinal));
        var health = Descendants<System.Windows.FrameworkElement>(panel).Single(e => e.Name == "Health");
        Assert.Equal("Place 4 · 32 HP + 4 armor", System.Windows.Automation.AutomationProperties.GetName(health));
        Assert.Contains(Loc.T("Overlay.LobbyPopup.Next"), texts);
        // The fights as dots 10 across, the main tribe as its icon beside its words.
        var dots = Descendants<System.Windows.Controls.Border>(panel).Where(b => b.Name == "Dot").ToList();
        Assert.Equal(2, dots.Count);
        Assert.All(dots, d => Assert.Equal((10.0, 10.0), (d.ActualWidth, d.ActualHeight)));
        Assert.Contains(Descendants<Hearthpulse.App.Overlay.BgIcon>(panel), i => i.Tribe == "ELEMENTAL" && Shown(i, panel));
        Assert.Contains("Elementals: 2 of 7", texts);

        // The rest of the board: Poisonous's vial, Venomous's, Poisonous's over both poisons, the mist, a golden minion
        // with three effects in its gold frame. The same seven token trees, rebound: a hover never builds them again.
        var built = tokens.ToList();
        model.Update(Live(View([Bob with { LastBoard = KeywordBoard().Skip(7).ToList() }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        tokens = Lay();
        Assert.Equal(built.Take(5), tokens);
        // Five tokens: the card hugs them (no empty plate round a short board), the header keeps its width.
        Assert.InRange(panel.ActualWidth, 360, 672 - (2 * 90) + 0.5);
        Assert.Equal([["PoisonVial"], ["VenomVial"], ["PoisonVial"], ["StealthMist"], ["TauntShield", "GoldenFrame", "ShieldBubble", "RebornRing"]], tokens.Select(Effects));

        // Late game, every effect on every token, stats to int.MaxValue: the portrait and the drawing keep their place in the
        // cell, the numbers ("2.1B") shrink to stay in their gems.
        model.Update(Live(View([Bob with { LastBoard = HugeBoard() }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        tokens = Lay();
        System.Windows.Rect Box(System.Windows.FrameworkElement token, string name)
        {
            var part = Part<System.Windows.FrameworkElement>(token, name);
            return part.TransformToAncestor(token).TransformBounds(new System.Windows.Rect(part.RenderSize));
        }

        Assert.Equal(7, tokens.Count);
        Assert.All(tokens, token =>
        {
            Assert.Equal((88.0, 120.0), (token.ActualWidth, token.ActualHeight));
            Assert.Equal(new System.Windows.Rect(0, 0, 88, 120), Box(token, "Art"));
            Assert.Equal(["TauntShield", "GoldenFrame", "StealthMist", "WindGusts", "ShieldBubble", "RebornRing", "PoisonVial"], Effects(token));
        });
        Assert.Equal((1_234_567, int.MaxValue, true), (Art(tokens[0]).Face!.Attack, Art(tokens[0]).Face!.Health, Art(tokens[0]).Face!.Golden));
        Assert.Equal("Golden Huge, 1234567/2147483647, Taunt, Divine Shield, Windfury, Reborn, Poisonous, Stealth", System.Windows.Automation.AutomationProperties.GetName(tokens[0]));
    });

    /// <summary>
    /// Speed (P5 of TASK-2026-12-03): the popups are built when the leaderboard changes, a hover only picks one, and the panel
    /// keeps the last one while hidden, so leaving and coming back or moving to the next tile rebinds the same tree.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Popups_are_built_with_the_leaderboard_and_kept_while_the_panel_is_hidden(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Live(View([Bob, Unseen])), Cards, new AppSettings(), null);
        // Before any hover the panel already holds the largest board's popup, its tree built while hidden.
        Assert.Null((object?)model.Lobby);
        var ahead = (object)model.LobbyContent;
        Assert.Equal("HERO_BOB", (string)model.LobbyContent.HeroCardId);

        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);
        model.HoverLeaderboard(6);
        var cid = (object)model.Lobby;
        model.HoverLeaderboard(0);
        Assert.Null((object?)model.Lobby);
        Assert.Same(cid, (object)model.LobbyContent);
        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);

        // Seven slots whatever the board: the minions, then empty ones that draw nothing.
        var slots = ((IEnumerable<dynamic>)model.Lobby.Slots).ToList();
        Assert.Equal(7, slots.Count);
        Assert.Equal([true, true, true, true, true, true, false], slots.Select(m => (bool)m.Shown));
        Assert.Equal(((IEnumerable<dynamic>)model.Lobby.Board).Select(m => (object)m), slots.Take(6).Select(m => (object)m));

        // A new leaderboard rebuilds only the popups whose content changed; the game's end lets the last one go.
        model.Update(Live(View([Bob, Unseen with { Health = 30 }])), Cards, new AppSettings(), null);
        model.HoverLeaderboard(4);
        Assert.Same(ahead, (object)model.Lobby);
        model.HoverLeaderboard(6);
        Assert.NotSame(cid, (object)model.Lobby);
        model.Update(LiveSnapshot.Empty, Cards, new AppSettings(), null);
        Assert.Null((object?)model.LobbyContent);
    }

    /// <summary>
    /// A player who is out: the place in words beside "Out" instead of a 0 health, the portrait faded under a skull, the last
    /// board faded more than an old one; the tavern tier beside the health of a player still in.
    /// </summary>
    [Fact]
    public void Wpf_popup_marks_a_player_who_is_out_and_shows_the_tier() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var dead = Bob with { Dead = true, Health = 0, Place = 7, IsNextOpponent = false, PlayerId = 8 };
        model.Update(Live(View([Bob, dead])), Cards, new AppSettings(), null);
        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        void Lay()
        {
            panel.Measure(new System.Windows.Size(1920, 1080));
            panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
            panel.UpdateLayout();
        }

        T Part<T>(string name) where T : System.Windows.FrameworkElement => Descendants<T>(panel).Single(e => e.Name == name);

        model.HoverLeaderboard(4);
        Lay();
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Health"), panel));
        var tier = Part<Hearthpulse.App.Overlay.BgIcon>("Tier");
        Assert.Equal(4, tier.Tier);
        Assert.True(Shown(tier, panel));
        Assert.False(Shown(Part<System.Windows.FrameworkElement>("Skull"), panel));
        Assert.Equal(1.0, Part<System.Windows.Controls.StackPanel>("Board").Opacity);

        model.HoverLeaderboard(7);
        Lay();
        Assert.Equal("Out · place 7", (string)model.Lobby!.OutText);
        Assert.False(Shown(Part<System.Windows.FrameworkElement>("Health"), panel));
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Skull"), panel));
        Assert.True(Shown(Part<System.Windows.FrameworkElement>("Out"), panel));
        Assert.Contains("Out · place 7", Descendants<System.Windows.Controls.TextBlock>(Part<System.Windows.FrameworkElement>("Out")).Select(t => t.Text));
        Assert.Equal(0.4, Part<System.Windows.Controls.Border>("Hero").Opacity);
        Assert.Equal(0.45, Part<System.Windows.Controls.StackPanel>("Board").Opacity);
    });

    /// <summary>
    /// The WPF board row stands in the middle of its plate for any number of minions, golden or not: as far from the left edge
    /// as from the right, and 2 below the plate's padding (a token keeps 14 under its frame for the vial and Taunt's point).
    /// </summary>
    [Fact]
    public void Wpf_popup_lines_the_board_up_in_the_middle_of_its_plate() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var panel = new Hearthpulse.App.Overlay.LobbyPopupPanel { DataContext = model };
        for (var count = 1; count <= 7; count++)
        {
            var board = Enumerable.Range(0, count).Select(i => M("BG_NEUTRAL", tier: 1 + (i % 7), golden: i % 2 == 1)).ToList();
            model.Update(Live(View([Bob with { LastBoard = board }])), Cards, new AppSettings(), null);
            model.HoverLeaderboard(4);
            panel.Measure(new System.Windows.Size(1920, 1080));
            panel.Arrange(new System.Windows.Rect(panel.DesiredSize));
            panel.UpdateLayout();

            var row = Descendants<System.Windows.Controls.StackPanel>(panel).Single(e => e.Name == "Board");
            var plate = (System.Windows.Controls.Border)System.Windows.Media.VisualTreeHelper.GetParent(System.Windows.Media.VisualTreeHelper.GetParent(row));
            var tokens = Descendants<System.Windows.Controls.Grid>(row).Where(g => g.Name == "Token" && Shown(g, row)).ToList();
            Assert.Equal(count, tokens.Count);
            var first = tokens[0].TranslatePoint(default, plate);
            var right = plate.ActualWidth - tokens[^1].TranslatePoint(new System.Windows.Point(88, 0), plate).X;
            Assert.Equal(first.X, right, 0.5);
            Assert.All(tokens, t => Assert.Equal(plate.BorderThickness.Top + plate.Padding.Top + 2, t.TranslatePoint(default, plate).Y, 0.5));
            Assert.Equal(plate.BorderThickness.Top + plate.Padding.Top + 120 + plate.Padding.Bottom + plate.BorderThickness.Bottom, plate.ActualHeight, 0.5);
        }
    });

    /// <summary>Seven golden minions with every effect, the busiest token, and the widest badges: "9999", "999K", "2.1B".</summary>
    private static List<BgMinion> HugeBoard() =>
        new (int Attack, int Health)[] { (1_234_567, int.MaxValue), (9_999, 9_999), (99_999, 999_999), (int.MaxValue, 1_000_000), (9_999, 999_999), (1, 1), (99, 99) }
            .Select(s => new BgMinion("BG_NEUTRAL", "Huge", s.Attack, s.Health, true, 6, ["TAUNT", "DIVINE_SHIELD", "WINDFURY", "REBORN", "POISONOUS", "STEALTH"]))
            .ToList();

    /// <summary>Shown in <paramref name="root"/> as laid out: neither the element nor a parent up to it is collapsed (IsVisible needs a window).</summary>
    private static bool Shown(System.Windows.DependencyObject element, System.Windows.DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = System.Windows.Media.VisualTreeHelper.GetParent(e))
        {
            if (e is System.Windows.UIElement { Visibility: not System.Windows.Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<T> Descendants<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
