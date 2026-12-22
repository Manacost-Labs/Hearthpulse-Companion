namespace Hearthpulse.Core.Replay;

/// <summary>
/// The game a format 4 replay is of: enough for a library card and a match page without a history row. Never holds
/// names, BattleTags, account ids or the deck name.
/// </summary>
public sealed record ReplaySummary
{
    public string Mode { get; init; } = "Other";

    public string GameType { get; init; } = string.Empty;

    public string Format { get; init; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime StartedAt { get; init; }

    public int Seconds { get; init; }

    public string HeroCardId { get; init; } = string.Empty;

    public string PlayerClass { get; init; } = string.Empty;

    public string? OpponentHeroCardId { get; init; }

    public string? OpponentClass { get; init; }

    /// <summary>As <c>GameRecord.Result</c>: Win, Loss, Tie, Unknown, Abandoned.</summary>
    public string Result { get; init; } = "Unknown";

    public int Turns { get; init; }

    public bool? WentFirst { get; init; }

    public string? DeckCode { get; init; }

    public string? OpponentArchetype { get; init; }

    public int Placement { get; init; }

    public int? RatingBefore { get; init; }

    public int? RatingAfter { get; init; }

    public int TavernTier { get; init; }

    public string? AnomalyCardId { get; init; }

    /// <summary>
    /// Battlegrounds: the lobby's Deity, whose medallion the game shows over the heroes (BACON_GLOBAL_OLD_GOD_DBID, set
    /// once when the game is created); null when the lobby has none.
    /// </summary>
    public int? DeityDbfId { get; init; }

    /// <summary>The card id of <see cref="DeityDbfId"/>, when the card data knows it.</summary>
    public string? DeityCardId { get; init; }

    /// <summary>The first observed board and the choices per combat. A zero between two choices clears the game tag only.</summary>
    public int? BoardSkinId { get; init; }

    public IReadOnlyList<ReplayBoardSkin>? BoardSkins { get; init; }

    public int? BartenderDbfId { get; init; }

    public string? BartenderCardId { get; init; }

    /// <summary>
    /// Battlegrounds: true when the file's events would carry the Deity's sigil (<c>docs/match-replay.md</c>, "The
    /// Deity's sigil"), so a lobby without one showed no medallion; null in files recorded before the sigil was.
    /// </summary>
    public bool? DeitySigils { get; init; }

    /// <summary>
    /// Constructed: true when the file's events carry the tags that tell whether a minion in play sleeps
    /// (<c>docs/match-replay.md</c>, "Sleeping minions and quest progress"), so a reader can draw the "Zzz"; null in
    /// files recorded before them, whose minions show no sleep.
    /// </summary>
    public bool? MinionSleep { get; init; }

    /// <summary>
    /// Constructed: true when the file's events carry what a hand card's text reads (<c>docs/match-replay.md</c>, "Live
    /// card text"): both players' spell damage and its doublings, a hand card's TAG_SCRIPT_DATA_NUM_1/2. Null in files
    /// recorded before them, whose hand cards show their printed text.
    /// </summary>
    public bool? LiveText { get; init; }

    /// <summary>
    /// Constructed: true when the file's events carry the target a play or a use was given, both players' fatigue, secret
    /// locks and sheaths and location cooldowns (<c>docs/match-replay.md</c>, "Data for the 3D player"). Null in files
    /// recorded before them, whose plays mostly show no target.
    /// </summary>
    public bool? PlayDetails { get; init; }

    /// <summary>
    /// True when the file's events carry what the client draws beside the cards (<c>docs/match-replay.md</c>, "What the
    /// client draws"): Constructed the corpse counters, triggers and the rope, Battlegrounds the tavern's prices. Null
    /// in files recorded before them: a missing counter, trigger, rope or price then says nothing.
    /// </summary>
    public bool? ClientFields { get; init; }

    /// <summary>Arena: the run's score before and after this game, from the earlier games of the history; null for other games.</summary>
    public ReplayArenaScore? Arena { get; init; }

    /// <summary>Battlegrounds: our hero's favorite finisher (BATTLEGROUNDS_FAVORITE_FINISHER); null when the log gave none.</summary>
    public int? FinisherId { get; init; }

    /// <summary>
    /// Battlegrounds: the favorite finisher of the hero that struck at the end of a combat, ours or the opponent's,
    /// keyed by the same turn as the F line; null when no combat ended with a strike.
    /// </summary>
    public IReadOnlyList<ReplayFinisher>? Finishers { get; init; }

    /// <summary>Duos: our partner's hero, as the leaderboard shows it beside ours; null in other games.</summary>
    public string? PartnerHeroCardId { get; init; }

    public IReadOnlyList<string> Tribes { get; init; } = [];

    /// <summary>Battlegrounds: hero power card ids at the end of the game.</summary>
    public IReadOnlyList<string> HeroPowers { get; init; } = [];

    /// <summary>Battlegrounds: trinkets, quest and reward card ids at the end of the game.</summary>
    public IReadOnlyList<string> Trinkets { get; init; } = [];

    public IReadOnlyList<ReplayBgMinion> FinalBoard { get; init; } = [];

    public IReadOnlyList<string> FinalHand { get; init; } = [];
}

/// <summary>A board skin observed in a Battlegrounds combat, keyed by the same turn as the F line.</summary>
public sealed record ReplayBoardSkin(int Turn, int Id);

/// <summary>A finisher (BATTLEGROUNDS_FAVORITE_FINISHER) that ended a Battlegrounds combat, keyed by the same turn as the F line.</summary>
public sealed record ReplayFinisher(int Turn, int Id);

/// <summary>An Arena run's wins and losses before an Arena game and after it.</summary>
public sealed record ReplayArenaScore(int WinsBefore, int LossesBefore, int WinsAfter, int LossesAfter);

/// <summary>A minion of the final board: stats, golden, keywords (TAUNT, DIVINE_SHIELD, REBORN, VENOMOUS...).</summary>
public sealed record ReplayBgMinion(string CardId, int Attack, int Health, bool Golden, IReadOnlyList<string> Keywords);
