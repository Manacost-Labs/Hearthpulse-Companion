using System.Globalization;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Tracking;

/// <summary>Combats: when they start and end, the boards captured for the simulator, its odds and the damage taken.</summary>
public sealed partial class BattlegroundsTracker
{
    // The total stays positive through intermediate hits. A spent shield can be granted afresh before DAMAGE resets.
    private static int RemainingShieldHits(Entity entity)
    {
        var total = Math.Max(0, entity.GetInt(GameTag.DivineShield));
        var spent = entity.GetInt("DIVINE_SHIELD_DAMAGE");
        return spent > 0 && spent < total ? total - spent : total;
    }

    // 15.12 12:24 #5/13, #20921: six Magnetizations (3670), three Accord-o-Trons, one Annoy-o-Module
    // and one +4/+4 Auto Assembler enchantment that triggers twice. Titus multiplies each module separately.
    private static void ExpandAutoAssemblers(Entity host, List<Entity> attached, List<string> ids)
    {
        var count = host.GetInt("3670");
        if (count is < 2 or > byte.MaxValue || !host.Has("DEATHRATTLE"))
        {
            return;
        }

        Entity? assembler = null;
        foreach (var module in attached)
        {
            if (!module.Has("MAGNETIC"))
            {
                continue;
            }

            if (module.CardId is "BG32_172e" or "BG32_172_Ge")
            {
                if (assembler is not null) return;
                assembler = module;
                continue;
            }

            // Accord-o-Tron and Enchanted Sentinel show how many +1 effects are stacked (gold or spell stats).
            count -= module.CardId is "BG26_147e" or "BG35_341e" ? Math.Max(1, module.GetInt(GameTag.ScriptData1)) : 1;
            if (count < 2) return;
        }

        if (assembler is null) return;
        var expected = count * (assembler.CardId == "BG32_172_Ge" ? 4 : 2);
        if (assembler.GetInt(GameTag.ScriptData1) == expected && assembler.GetInt(GameTag.ScriptData2) == expected)
        {
            ids.InsertRange(ids.IndexOf(assembler.CardId), Enumerable.Repeat(assembler.CardId, count - 1));
        }
    }

    /// <summary>The printed card for Nellie's crew and Kangor's plain copies, including both halves of a Creation.</summary>
    private SimMinion FreshCard(string id, int part = 0)
    {
        var card = Cards.Get(id);
        var extra = part > 0 && card is not null ? Cards.Get(part) : null;
        var (cardId, golden) = CombatRelevance.Normalize(id, Cards);
        return SimMinion.Create(cardId, (card?.Attack ?? 0) + (extra?.Attack ?? 0),
            Math.Max(1, (card?.Health ?? 0) + (extra?.Health ?? 0)),
            Traits.ParseTribes(card?.Races) | Traits.ParseTribes(extra?.Races),
            Traits.KeywordsFromMechanics(card?.Mechanics) | Traits.KeywordsFromMechanics(extra?.Mechanics)
                | Traits.PrintedKeywordsMissingFromData(cardId), golden,
            Traits.MechanicsFrom(card?.Mechanics) | Traits.MechanicsFrom(extra?.Mechanics)) with
        {
            CreationPart = part,
            TechLevel = Math.Max(card?.TechLevel ?? 0, extra?.TechLevel ?? 0),
        };
    }

    /// <summary>A death before the first attack. Keep the printed card too, for Kangor's plain copies.</summary>
    private SimMinion DeadMinion(Entity e)
    {
        var card = FreshCard(e.CardId, CreationPart(e));
        return card with
        {
            EntityId = e.Id,
            Attack = e.Attack,
            Health = e.Health,
            MaxHealth = e.GetInt(GameTag.Health),
            Golden = card.Golden || e.GetInt(GameTag.Premium) > 0,
            Tribes = card.Tribes | TribeTag(e.GetString(GameTag.CardRace)),
        };
    }

    /// <summary>
    /// Combat the server has finished but whose end transition never reached the log: if no combat block has been
    /// seen for the timeout, treat the fight as over instead of staying on Combat for the rest of the game.
    /// </summary>
    private void EndStaleCombat(GameState game)
    {
        if (_inCombat && _combatActivityAt > 0 && Environment.TickCount64 - _combatActivityAt > CombatLatchTimeoutMs)
        {
            game.CombatOnScreen = false;
            FinishTranscript(game, complete: false, "cut");
            EndCombat(game);
        }
    }

    /// <summary>True (and releases the latch) when the client's combat replay signal is older than the timeout.</summary>
    internal static bool CombatLatchStale(GameState game) => CombatLatchStale(game, Environment.TickCount64);

    /// <summary>Same check with the clock passed in, so tests do not depend on how long the machine has been up.</summary>
    internal static bool CombatLatchStale(GameState game, long nowMs)
    {
        if (game.CombatOnScreenSince <= 0 || nowMs - game.CombatOnScreenSince <= CombatLatchTimeoutMs)
        {
            return false;
        }

        game.CombatOnScreen = false;
        game.CombatOnScreenSince = 0;
        return true;
    }

    /// <summary>Final board for history, captured at the last combat.</summary>
    public IReadOnlyList<BgMinion> LastOwnBoard => _lastOwnBoard;

    /// <summary>This game's combats so far, oldest first (for history).</summary>
    public IReadOnlyList<CombatRecord> Combats => _combats;

    public int FinalTechLevel => _tiers.Count > 0 ? _tiers[^1].Tier : 1;

    // The local tavern board may be captured before the first fighter or phase marker. Move
    // start-of-combat inputs over before that snapshot and consume the shop's shot exactly once.
    private void PrepareCombatInputs()
    {
        _deathsBeforeCapture.Clear();
        _enteredAfterDeaths.Clear();
        _removedBy.Clear();
        if (_loadedShot is { } shot)
        {
            _removedBy[shot.PowerId] = [shot.Shot];
            _loadedShot = null;
        }

        _slotBeforeRemoval.Clear();
    }

    private void BeginCombat(GameState game)
    {
        if (game.IsDuos && (_combatTurn > 0 && _combatTurn == game.BattlegroundsTurn || LocalFinished))
        {
            return;
        }

        if (!game.CombatOnScreen)
        {
            game.CombatOnScreenSince = Environment.TickCount64;
        }

        game.CombatOnScreen = true;
        if (!game.IsDuos) PrepareCombatInputs();
        FinishTranscript(game, complete: false, "cut");
        _inCombat = true;
        _combatBlockBase = game.OpenBlocks.Count;
        _combatTurn = game.BattlegroundsTurn;
        _combatActivityAt = Environment.TickCount64;
        _boardCaptured = false;
        _boardsSnapshotted = false;
        // A fight captured for a combat that was never recorded (no opponent named) is not the next combat's.
        _captures.RemoveAll(c => c.CombatIndex >= _combats.Count);
        _combatOdds = null;
        _combatEstimates = Array.Empty<EstimatedItem>();
        Interlocked.Increment(ref _simulationGeneration);
        _pendingDamage = -1;
        _localAlive = 0;
        _opponentAlive = 0;
        _heroHit = null;
        _heroBlow = null;
        _combatOpponent = game.OpponentPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) ?? 0;
        _localHealthAtCombat = Durability(game.LocalLobbyHero);
        _opponentHealthAtCombat = Durability(LeaderboardHero(game, _combatOpponent));
        NoteDuosCombatStart(game);
    }

    /// <summary>
    /// A fight decided without a hero attack in view (a log joined late): its damage is read from the lobby's health,
    /// which moves after the combat burst (armor first), from the health+armor snapshot taken when it started until the
    /// next combat begins. Only the loser's side counts and the result never changes: the lobby's health also moves for
    /// reasons of its own (a hero hurting itself in its tavern, a heal), and a tie stays a tie.
    /// </summary>
    private void ResolvePendingDamage(GameState game)
    {
        if (_pendingDamage < 0 || _pendingDamage >= _combats.Count)
        {
            return;
        }

        var combat = _combats[_pendingDamage];
        // Keep the largest damage seen, so a later heal (or armor gain) cannot erase it.
        var taken = combat.Result != "Loss" ? 0 : Math.Max(combat.DamageTaken, Math.Max(0, _localHealthAtCombat - Durability(game.LocalLobbyHero)));
        var dealt = combat.Result != "Win" ? 0
            : Math.Max(combat.DamageDealt, Math.Max(0, _opponentHealthAtCombat - Durability(LeaderboardHero(game, combat.OpponentPlayerId))));
        _combats[_pendingDamage] = combat with { DamageTaken = taken, DamageDealt = dealt };
    }

    /// <summary>The lobby's combat damage cap, as the game entity announces it (<see cref="DamageRules.Cap"/>).</summary>
    internal static int DamageCap(GameState game)
    {
        var entity = game.GameEntity;
        if (entity is null)
        {
            return 0;
        }

        int? enabled = entity.Tags.ContainsKey(GameTag.BaconCombatDamageCapEnabled) ? entity.GetInt(GameTag.BaconCombatDamageCapEnabled) : null;
        return DamageRules.Cap(entity.GetInt(GameTag.BaconCombatDamageCap), enabled);
    }

    private static int Durability(Entity? hero) => hero is null ? 0 : hero.Health + hero.GetInt(GameTag.Armor);

    private void CaptureBoards(GameState game, Entity? firstAttacker)
    {
        _boardCaptured = true;
        if (!_boardsSnapshotted)
        {
            // After start-of-combat attacks the history keeps the boards from before them (as they were shown).
            // Taken first: it also reads the combat opponent, whose health the simulation needs.
            SnapshotBoards(game);
        }

        // Start-of-combat effects have resolved by the first regular attack, so these boards are what actually fights.
        _minionFacts.Clear();
        var enchantments = Enchantments(game);
        // Health for lethal comes from the leaderboard heroes as it was when the fight started.
        var ours = BuildSide(game, game.LocalPlayerId, isOpponent: false, enchantments) with { Health = _localHealthAtCombat, Turn = game.BattlegroundsTurn };
        var theirs = BuildSide(game, game.OpponentPlayerId, isOpponent: true, enchantments) with { Health = _opponentHealthAtCombat, Turn = game.BattlegroundsTurn };
        // Only our own cards' values: whether the client shows the opponent's is not established, so theirs stay out
        // (their effects that need one report missing_input).
        ours = ours with { ExtraTags = ExtraTagsOf(game, game.LocalPlayerId, ours.Extras) };

        // Duos: each team's second board, entering when the first is cleared (BattlegroundsTracker.Duos.cs).
        (ours, theirs) = WithTeammates(game, ours, theirs, enchantments);
        var attacker = firstAttacker is { IsMinion: true } a ? a : null;
        bool? oursFirst = attacker is null ? null : attacker.Controller == game.LocalPlayerId;
        var options = SimOptions with
        {
            Effects = Effects,
            FirstAttackerEntityId = attacker?.Id ?? 0,
            DamageCap = DamageCap(game),
        };
        LastCapture = new CombatCapture(ours, theirs, oursFirst, options.FirstAttackerEntityId);
        LastCaptureOptions = options;
        var board = ours.Minions.Concat(theirs.Minions).Select(m => m.EntityId).ToHashSet();
        _captures.Add(new CapturedFight(_combats.Count, LastCapture, options, _minionFacts.Values.Where(f => board.Contains(f.EntityId)).OrderBy(f => f.EntityId).ToList()));
        _combatEstimates = [.. CombatSimulator.ExplainEstimates(ours, isOpponent: false), .. CombatSimulator.ExplainEstimates(theirs, isOpponent: true)];
        StartSimulation(ours, theirs, oursFirst, options);
        if (attacker is not null && RecordsTranscripts)
        {
            StartTranscript(game, attacker);
        }
    }

    /// <summary>
    /// The first pass of a fight, made on the log thread so the odds are on screen at once: few fights and a short
    /// time budget. The background pass then runs <paramref name="options"/> as they are.
    /// </summary>
    internal static SimOptions QuickPass(SimOptions options) => options with
    {
        Runs = 150,
        MinRuns = 0,
        TimeBudget = TimeSpan.FromMilliseconds(40),

        // On the calling thread only: a second thread takes p95 from ~2 to ~1.7 ms on real boards, far inside the budget
        // (docs/bg-combat-sim.md, "Скорость"), and the background pass that starts right after gets the cores.
        Parallelism = 1,
    };

    /// <summary>
    /// A fight that reached its end without a regular attack (TASK-2026-11-26 Q4): no minion on either board could attack -
    /// both empty - and so no hero attacked either: a tie without damage. Its odds, a sure tie from the simulator's two empty
    /// boards, show while the client plays the fight and go with its record like any fight's. The boards are not captured:
    /// by the end line the log has cleared the fight's boards and put our tavern board back.
    /// </summary>
    private void TieWithoutAttacks(GameState game)
    {
        // The opponent is named after the board switches to combat and cleared only after this line (15.11 log).
        if (game.OpponentPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) is > 0 and var opponent)
        {
            _combatOpponent = opponent;
        }

        var ours = new SimSide([]) { Health = _localHealthAtCombat };
        var theirs = new SimSide([]) { Health = Durability(LeaderboardHero(game, _combatOpponent)) };
        _combatOdds = CombatSimulator.Run(ours, theirs, null, QuickPass(SimOptions with { Effects = Effects, DamageCap = DamageCap(game) }));
    }

    /// <summary>
    /// The local player's player-level cards in play (hero power, trinkets, quest rewards) at capture, by card id: only
    /// the tags effects read (<see cref="CombatEffect.CapturedTags"/>), values that grow over the game (Fang Anklet,
    /// Tentacular...). A card not in play, or without such a tag, has no value, so its effect reports missing_input.
    /// </summary>
    private static Dictionary<string, IReadOnlyDictionary<string, int>> ExtraTagsOf(GameState game, int controller, IReadOnlyList<string> extras)
    {
        var tags = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
        if (extras.Count == 0)
        {
            return tags;
        }

        // Quests and lasting Tavern spells wait in the SECRET zone (BattlegroundsTracker.Objectives), with their own values.
        var cards = game.Controlled(controller, "PLAY").Concat(game.Controlled(controller, "SECRET"));
        foreach (var entity in cards.Where(e => e.CardId.Length > 0 && extras.Contains(e.CardId)).OrderBy(e => e.Id))
        {
            var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var tag in entity.Zone == "SECRET" ? SimInputs.ObjectiveTags : CombatEffect.CapturedTags)
            {
                if (entity.Tags.ContainsKey(tag))
                {
                    wanted[tag] = entity.GetInt(tag);
                }
            }

            if (entity.CardId == LockAndLoad.Id && entity.Tags.ContainsKey(LockAndLoad.Activated))
            {
                wanted[LockAndLoad.Activated] = entity.GetInt(LockAndLoad.Activated);
            }

            tags.TryAdd(entity.CardId, wanted);
        }

        return tags;
    }

    /// <summary>
    /// Takes the accurate odds from the background simulation. Runs on the tracking thread, so the combat list is
    /// only ever written here.
    /// </summary>
    private void ApplyRefinedOdds()
    {
        var refined = _refinedOdds;
        if (refined is null || _refinedGeneration != _simulationGeneration)
        {
            return;
        }

        _refinedOdds = null;
        _combatOdds = refined;
        if (_simulatedCombatIndex >= 0 && _simulatedCombatIndex < _combats.Count)
        {
            _combats[_simulatedCombatIndex] = _combats[_simulatedCombatIndex] with { Odds = refined };
        }
    }

    /// <summary>
    /// Estimates the fight. A quick estimate is calculated right away (the odds must be on screen while the fight
    /// runs) and the accurate one is simulated in the background: a full simulation of two big boards takes seconds
    /// on a slow PC, and doing that inline blocked the log reader, so the overlay stopped following the game.
    /// </summary>
    private void StartSimulation(SimSide ours, SimSide theirs, bool? oursFirst, SimOptions options)
    {
        var generation = Interlocked.Increment(ref _simulationGeneration);
        // A newer fight (or a replay of the game) makes the running simulation useless: stop it instead of letting
        // several of them fight over a slow CPU.
        var cancel = new CancellationTokenSource();
        Interlocked.Exchange(ref _simulationCancel, cancel)?.Cancel();
        _refinedOdds = null;
        _refinedGeneration = -1;
        _simulatedCombatIndex = _combats.Count;

        try
        {
            _combatOdds = CombatSimulator.Run(ours, theirs, oursFirst, QuickPass(options));
        }
        catch (Exception ex)
        {
            Diag.Error("Combat simulation failed", ex);
        }

        _ = Task.Run(() =>
        {
            try
            {
                var odds = CombatSimulator.Run(ours, theirs, oursFirst, options with { Cancel = cancel.Token });
                if (Volatile.Read(ref _simulationGeneration) == generation)
                {
                    _refinedOdds = odds;
                    _refinedGeneration = generation;
                }
            }
            catch (Exception ex)
            {
                Diag.Error("Combat simulation failed", ex);
            }
        });
    }

    /// <summary>Records both boards for history (the opponent's last seen board, our final board).</summary>
    private void SnapshotBoards(GameState game)
    {
        _boardsSnapshotted = true;
        // The combat opponent id is tagged just after the board switches to combat.
        _combatOpponent = game.OpponentPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) is > 0 and var id ? id : _combatOpponent;
        _opponentHealthAtCombat = Durability(LeaderboardHero(game, _combatOpponent));

        var theirs = Minions(game, game.OpponentPlayerId).Select(ToMinion).ToList();
        var active = Minions(game, game.LocalPlayerId).Select(ToMinion).ToList();
        // The attacking side can be our partner. In that case history keeps our own board from the tavern.
        if (!game.OtherDuosBoard)
        {
            _lastOwnBoard = active;
        }

        _localAlive = active.Count;
        _opponentAlive = theirs.Count;
        if (_combatOpponent > 0)
        {
            _boards[_combatOpponent] = new SeenBoard(game.BattlegroundsTurn, theirs);
        }

        NoteRound(game, theirs);
    }

    private void CloseCombat(GameState game, bool clearScreen)
    {
        // The server resolves combat in a burst. If the client plays it back, keep the odds up until
        // the client replay ends. Otherwise the server's return to the tavern is the only signal.
        if (clearScreen && !game.CombatReplaySeen)
        {
            game.CombatOnScreen = false;
        }

        if (!_inCombat) return;
        if (!_boardCaptured) TieWithoutAttacks(game);
        EndCombat(game);
    }

    private void EndCombat(GameState game)
    {
        FinishTranscript(game, complete: true, "end");
        _inCombat = false;
        if (_combatOpponent == 0)
        {
            return;
        }

        // In Duos an entire tavern can come back into PLAY before the last block ends. Only a
        // finishing attack or a loss of our shared health can distinguish a win/loss from a draw.
        FinishHeroHit();
        if (game.IsDuos && _heroBlow is not { Ours: true })
        {
            var taken = Math.Max(_heroBlow?.Damage ?? 0, _localHealthAtCombat - Durability(game.LocalLobbyHero));
            if (taken > 0) _heroBlow = (false, taken);
        }

        var result = _heroBlow is { } blow ? (blow.Ours ? "Win" : "Loss")
            : game.IsDuos ? "Tie"
            : _localAlive == 0 && _opponentAlive > 0 ? "Loss"
            : _opponentAlive == 0 && _localAlive > 0 ? "Win"
            : "Tie";
        var damage = _heroBlow?.Damage ?? 0;
        var hero = LeaderboardHero(game, _combatOpponent)?.CardId ?? string.Empty;
        _combats.Add(new CombatRecord(_combatTurn, _combatOpponent, hero, result, result == "Loss" ? damage : 0, result == "Win" ? damage : 0,
            _combatOdds));
        // Duos ends on a confirmed hero strike or a shared health change. A blocked strike
        // does zero damage. Later self-damage in the shop cannot belong to it.
        _pendingDamage = !game.IsDuos && result != "Tie" && damage == 0 ? _combats.Count - 1 : -1;
        _combatOpponent = 0;
        ResolvePendingDamage(game);
    }
}
