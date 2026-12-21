using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using AvaFight = Hearthpulse.UI.Main.Match.RoundFightViewModel;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;
using AvaMatch = Hearthpulse.UI.Main.Match.MatchViewModel;
using WpfFight = Hearthpulse.App.Main.Match.RoundFightViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfMatch = Hearthpulse.App.Main.Match.MatchViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Rounds and Replay tabs of a Battlegrounds game point at each other, in both hosts: "Show in replay" on a fight
/// opens the Replay tab at the first step of its combat (off, with the reason in its tooltip, when the replay has none);
/// during a combat the Replay tab shows the fight's badge (the forecast's win and the result, from the same fight as the
/// Rounds tab), and the badge opens that fight on the Rounds tab.
/// </summary>
public sealed class MatchFightLinkTests
{
    /// <summary>Game5th with a third round the step-by-step replay has no combat for (the game kept a fight for it).</summary>
    private static readonly string GameWithRoundThree = MatchTableInPlaceTests.Game5th.Replace(
        "],\"lobby\"",
        ",{\"turn\":3,\"tier\":2,\"health\":0,\"board\":[],\"opponentBoard\":[],\"shop\":[],\"damageTaken\":0,\"damageDealt\":0}],\"lobby\"",
        StringComparison.Ordinal);

    private static RoundFight Fight(int turn, string result) => new(new SavedFight
    {
        Turn = turn,
        Ours = new SimSide([SimMinion.Create("OURS", 5, 5) with { EntityId = 11 }]),
        Theirs = new SimSide([SimMinion.Create("THEIRS", 1, 1) with { EntityId = 21 }]),
        OursFirst = true,
        Result = result,
        DamageTaken = result == "Loss" ? 7 : 0,
        DamageDealt = result == "Win" ? 3 : 0,
        Odds = new CombatOdds(0.62, 0.08, 0.30, 0) { Runs = 1000 },
    });

    private static readonly RoundFight[] Fights = [Fight(1, "Win"), Fight(2, "Loss"), Fight(3, "Tie")];

    internal static MatchPage Page(bool duos = false)
    {
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "match-fight-link",
            StartedAt = new DateTime(2026, 12, 18, 10, 0, 0),
            EndedAt = new DateTime(2026, 12, 18, 10, 12, 0),
            Mode = duos ? "Duos" : "Battlegrounds", GameType = duos ? "GT_BATTLEGROUNDS_DUO" : "GT_BATTLEGROUNDS", Placement = duos ? 3 : 5, Turns = 3,
        };
        var text = GameWithRoundThree.ReplaceLineEndings("\n");
        if (duos)
        {
            text = text.Replace("HPR4", "HPR5", StringComparison.Ordinal)
                .Replace("\"truncated\"", "\"summary\":{\"mode\":\"Duos\"},\"truncated\"", StringComparison.Ordinal)
                .Replace("F 2 0\n", "F 2 0\nE 79 P PLAY 1 BG25_011 MINION ATK=4 HEALTH=4\n", StringComparison.Ordinal);
        }
        game = game with { Replay = store.Save(game.Key, text) };
        var page = MatchPage.Load(game, store, CardDb.Empty, null);
        Assert.True(page.HasBattlegroundsSteps);
        return page;
    }

    private static HistoryStore History() => TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));

    [Fact]
    public void Wpf_rounds_and_replay_point_at_each_other() => WpfThread.Run(() =>
    {
        var model = new WpfMatch(new WpfMain(History(), new AppSettings(), TestApp.Data));
        var duos = Page(duos: true);
        model.Show(duos);
        WithoutLocalForecast(model, duos);
        var page = Page();
        model.Show(page);
        WithoutLocalForecast(model, page);
        model.SetFights(Fights, CardDb.Empty, Hearthpulse.App.Infrastructure.BackgroundWork.Inline);
        Scenario(model, page);
    }, english: true);

    [Fact]
    public void Avalonia_rounds_and_replay_point_at_each_other() => AvaloniaSkia.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new AvaMatch(new AvaMain(History(), new AppSettings(), TestApp.Data));
        var duos = Page(duos: true);
        model.Show(duos);
        WithoutLocalForecast(model, duos);
        var page = Page();
        model.Show(page);
        WithoutLocalForecast(model, page);
        model.SetFights(Fights, CardDb.Empty, Hearthpulse.UI.Infrastructure.BackgroundWork.Inline);
        Scenario(model, page);
    });

    private static void WithoutLocalForecast(dynamic model, MatchPage page)
    {
        model.SetTab.Execute("Rounds");
        var rounds = ((IEnumerable<object>)model.Rounds).Cast<dynamic>().ToList();
        Assert.True((bool)rounds[1].ShowCombatLink);
        Assert.StartsWith(Loc.T("Match.Fight.ShowInReplay"), (string)rounds[1].CombatLinkName, StringComparison.Ordinal);
        Assert.Contains("2", (string)rounds[1].CombatLinkName, StringComparison.Ordinal);
        Assert.NotEqual((string)rounds[0].CombatLinkName, (string)rounds[1].CombatLinkName);
        Assert.False((bool)rounds[2].ShowCombatLink);
        rounds[1].ShowCombat.Execute(null);
        Assert.True((bool)model.ShowReplay);
        Assert.Equal(page.CombatFrame(2), (int)model.Frame);
        Assert.False((bool)model.ShowFightBadge);
        Assert.True((bool)model.ShowRoundLink);
        Assert.Equal(Loc.F("Match.Fight.BackToRound", 2), (string)model.RoundLinkText);
        model.OpenFightInRounds.Execute(null);
        Assert.Same((object)rounds[1], (object)model.RequestedRound);
        Assert.True((bool)model.ShowRounds);
        Assert.False((bool)model.ShowRoundLink);
    }

    private static void Scenario(dynamic model, MatchPage page)
    {
        var rounds = ((IEnumerable<object>)model.Rounds).Cast<dynamic>().ToList();
        Assert.Equal(3, rounds.Count);
        Assert.False((bool)rounds[0].ShowCombatLink);
        dynamic first = rounds[0].Fight;
        dynamic second = rounds[1].Fight;
        dynamic third = rounds[2].Fight;

        // Each fight is tied to the first step of its turn's combat.
        var start = page.CombatFrame(1);
        Assert.True(start > 0);
        Assert.Equal(start, (int)first.ReplayFrame);
        Assert.Equal((1, MatchPhase.Combat), (page.BattlegroundsStep(start)!.Turn, page.BattlegroundsStep(start)!.Phase));
        Assert.Equal(-1, page.CombatFrame(9));
        Assert.True((bool)first.CanShowInReplay);
        Assert.StartsWith(Loc.T("Match.Fight.ShowInReplay"), (string)first.CombatLinkName, StringComparison.Ordinal);
        Assert.NotEqual((string)first.CombatLinkName, (string)third.CombatLinkName);
        Assert.Equal(Loc.F("Match.Fight.ShowInReplayTip", 1), (string)first.ShowInReplayTip);
        // No combat on turn 3 in the replay: the button is off and says why.
        Assert.False((bool)third.CanShowInReplay);
        Assert.Equal(Loc.F("Match.Fight.NoReplayCombat", 3), (string)third.ShowInReplayTip);

        // On the Rounds tab no badge shows; "Show in replay" opens the Replay tab at the combat, and the badge is there.
        model.SetTab.Execute("Rounds");
        Assert.True((bool)model.ShowRounds);
        Assert.False((bool)model.ShowFightBadge);
        first.ShowInReplay.Execute(null);
        Assert.Equal("Replay", (string)model.Tab);
        Assert.Equal(start, (int)model.Frame);
        Assert.True((bool)model.ShowFightBadge);
        Assert.Same((object)first, (object)model.ReplayFight);
        Assert.Equal(Loc.F("Match.Fight.Badge.Forecast", AvaFight.Percent(0.62, 1000)), (string)model.ReplayFight.BadgeForecast);
        Assert.Equal(Loc.T("Match.Fight.Badge.Win"), (string)model.ReplayFight.BadgeResult);

        // Outside a combat (the tavern), no badge.
        model.Frame = 0;
        Assert.False((bool)model.ShowFightBadge);
        var tavern = Enumerable.Range(0, (int)model.FrameMax + 1).First(f => page.CombatTurnAt(f) < 0 && f > start);
        model.Frame = tavern;
        Assert.False((bool)model.ShowFightBadge);

        // The second fight's combat, step by step: the badge follows the step to its fight.
        second.ShowInReplay.Execute(null);
        Assert.Same((object)second, (object)model.ReplayFight);
        model.Frame = (int)model.Frame + 1;
        Assert.Equal(2, page.CombatTurnAt((int)model.Frame));
        Assert.Same((object)second, (object)model.ReplayFight);
        Assert.Equal("Loss", (string)model.ReplayFight.ResultKey);

        // The badge opens that fight on the Rounds tab: outlined, brought into view, the badge gone.
        model.OpenFightInRounds.Execute(null);
        Assert.Equal("Rounds", (string)model.Tab);
        Assert.True((bool)second.Focused);
        Assert.False((bool)first.Focused);
        Assert.Same((object)rounds[1], (object)model.RequestedRound);
        Assert.False((bool)model.ShowFightBadge);

        // The disabled button does nothing.
        third.ShowInReplay.Execute(null);
        Assert.Equal("Rounds", (string)model.Tab);
    }

    [Fact]
    public void A_fight_of_a_game_without_steps_cannot_be_shown_in_the_replay()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var shown = 0;
        var ava = new AvaFight(Fight(4, "Win"), CardDb.Empty, Hearthpulse.UI.Infrastructure.BackgroundWork.Inline);
        ava.LinkReplay(-1, hasSteps: false, _ => shown++);
        var wpf = new WpfFight(Fight(4, "Win"), CardDb.Empty, Hearthpulse.App.Infrastructure.BackgroundWork.Inline);
        wpf.LinkReplay(-1, hasSteps: false, _ => shown++);

        Assert.False(ava.CanShowInReplay);
        Assert.False(wpf.CanShowInReplay);
        Assert.Equal(Loc.T("Match.Fight.NoReplaySteps"), ava.ShowInReplayTip);
        Assert.Equal(ava.ShowInReplayTip, wpf.ShowInReplayTip);
        ava.ShowInReplay.Execute(null);
        wpf.ShowInReplay.Execute(null);
        Assert.Equal(0, shown);
    }
}
