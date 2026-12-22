using Hearthpulse.Core.Data;
using Logix.Power;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Replay;

/// <summary>Saves a finished game's replay next to its history row (live games and log imports alike).</summary>
public static class ReplayCapture
{
    /// <summary>
    /// Writes the replay of <paramref name="game"/> and returns the history row with its file name; the row unchanged
    /// when there is nothing to save (Mercenaries, a game the recorder never saw) or the save failed.
    /// </summary>
    /// <param name="arenaGames">For an Arena game, the Arena games saved before it: the run's score goes into the summary.</param>
    public static GameRecord Attach(
        GameRecord record,
        GameState game,
        ReplayRecorder recorder,
        BattlegroundsTracker battlegrounds,
        ReplayStore store,
        string? localRank = null,
        string? opponentRank = null,
        bool overwrite = false,
        IEnumerable<GameRecord>? arenaGames = null)
    {
        string? text = null;
        if (game.IsBattlegrounds)
        {
            var events = recorder.IsBattlegrounds && recorder.HasGame;
            var summary = Summary(record, recorder.IsBattlegrounds ? recorder.Battlegrounds : null, battlegrounds, game);
            var header = new ReplayHeader { Summary = events ? summary with { DeitySigils = true, ClientFields = true } : summary };
            text = events
                ? recorder.Battlegrounds.Text(header, battlegrounds.ReplayData(game))
                : ReplayFile.WriteBattlegrounds(header, battlegrounds.ReplayData(game));
        }
        else if (recorder.HasGame)
        {
            // What the log revealed by the end is only for a game that ended: an abandoned one may still be going on.
            var summary = Summary(record, null, null) with { MinionSleep = true, LiveText = true, PlayDetails = true, ClientFields = true, Arena = ArenaScore(record, arenaGames) };
            text = recorder.Text(new ReplayHeader { LocalRank = localRank, OpponentRank = opponentRank, Summary = summary }, postGame: !record.IsAbandoned);
        }

        return text is not null && store.Save(record.Key, text, overwrite) is { } name ? record with { Replay = name } : record;
    }

    /// <summary>
    /// The game for the file's header, from its history row and, for Battlegrounds, the end of the recording: no names,
    /// no BattleTags, no deck name.
    /// </summary>
    internal static ReplaySummary Summary(GameRecord record, BattlegroundsReplayRecorder? steps, BattlegroundsTracker? battlegrounds, GameState? game = null)
    {
        var deity = game?.GameEntity?.GetInt(GameTag.BaconDeity) ?? 0;
        var bartender = game?.GameEntity?.GetInt(GameTag.BaconBartender) ?? 0;
        var boards = steps?.BoardSkins;
        var board = boards?.FirstOrDefault()?.Id ?? game?.GameEntity?.GetInt(GameTag.BaconBoardSkin) ?? 0;
        return new ReplaySummary
        {
            Mode = record.Mode,
            GameType = record.GameType,
            Format = record.Format,
            StartedAt = record.StartedAt.Kind == DateTimeKind.Utc ? record.StartedAt : record.StartedAt.ToUniversalTime(),
            Seconds = Math.Max(0, (int)record.Duration.TotalSeconds),
            HeroCardId = record.HeroCardId,
            PlayerClass = record.PlayerClass,
            OpponentHeroCardId = record.OpponentHeroCardId is { Length: > 0 } opponent ? opponent : null,
            OpponentClass = record.OpponentClass is { Length: > 0 } opponentClass ? opponentClass : null,
            Result = record.Result,
            Turns = record.Turns,
            WentFirst = record.WentFirst,
            DeckCode = record.DeckCode,
            OpponentArchetype = record.OpponentArchetype,
            Placement = record.Placement,
            RatingBefore = record.RatingBefore,
            RatingAfter = record.RatingAfter,
            TavernTier = record.TavernTier,
            AnomalyCardId = record.AnomalyCardId,
            BoardSkinId = board is > 0 and < 10_000_000 ? board : null,
            BoardSkins = boards is { Count: > 0 } ? boards.ToArray() : null,
            BartenderDbfId = bartender is > 0 and < 10_000_000 ? bartender : null,
            BartenderCardId = bartender > 0 ? battlegrounds?.Cards.Get(bartender)?.Id : null,
            DeityDbfId = deity > 0 ? deity : null,
            DeityCardId = deity > 0 ? battlegrounds?.Cards.Get(deity)?.Id : null,
            FinisherId = game?.LocalLobbyHero?.GetInt(BattlegroundsReplayRecorder.Finisher) is > 0 and < 10_000_000 and var finisher ? finisher : null,
            Finishers = steps?.Finishers is { Count: > 0 } finishers ? finishers.ToArray() : null,
            PartnerHeroCardId = game is not null ? steps?.PartnerHero(game) : null,
            Tribes = record.Races is { Length: > 0 } races ? races.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
            HeroPowers = steps?.HeroPowers ?? [],
            Trinkets = steps?.Trinkets ?? [],
            FinalBoard = battlegrounds?.LastOwnBoard.Select(m => new ReplayBgMinion(m.CardId, m.Attack, m.Health, m.Golden, m.Keywords)).ToList() ?? [],
            FinalHand = steps?.Hand ?? [],
        };
    }

    /// <summary>
    /// An Arena game's run score before and after it, runs split as My Stats splits them (<see cref="ArenaStats.Runs"/>);
    /// null for other games and without the earlier games.
    /// </summary>
    internal static ReplayArenaScore? ArenaScore(GameRecord record, IEnumerable<GameRecord>? arenaGames)
    {
        if (arenaGames is null || !StatsFilter.IsArena(record))
        {
            return null;
        }

        var run = ArenaStats.Runs(arenaGames.Where(g => g.Key != record.Key).Append(record))
            .FirstOrDefault(r => r.Games.Any(g => ReferenceEquals(g, record)));
        if (run is null)
        {
            return null;
        }

        var before = run.Games.TakeWhile(g => !ReferenceEquals(g, record)).ToList();
        var wins = before.Count(g => g.Result == "Win");
        var losses = before.Count(g => g.Result == "Loss");
        return new ReplayArenaScore(wins, losses, wins + (record.Result == "Win" ? 1 : 0), losses + (record.Result == "Loss" ? 1 : 0));
    }
}
