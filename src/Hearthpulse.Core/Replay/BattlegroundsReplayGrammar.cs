using System.Text.RegularExpressions;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// The grammar of a format 4 Battlegrounds event line, as <c>docs/match-replay.md</c> ("File format 4") writes it: what
/// <see cref="BattlegroundsReplayRecorder"/> writes and what an imported file may hold. Which card types a side and zone
/// can show is part of it (ours in play and in hand, Bob's offer, the combat opponent in play, the Deity's sigil in a
/// SECRET zone, ours or the combat opponent's, with its own tags); the order of the lines (Bob's offer only outside a
/// combat...) is checked on top of it.
/// </summary>
internal static partial class BattlegroundsReplayGrammar
{
    private const string Id = "[1-9][0-9]{0,6}";
    private const string IdOrNone = "(?:[1-9][0-9]{0,6}|-)";
    private const string Number = "(?:0|[1-9][0-9]{0,8})";
    private const string Small = "(?:[0-9]|[1-9][0-9])";
    private const string Card = ReplayImport.Card;
    private const string CardTag = "(?:ATK|HEALTH|DAMAGE|ARMOR|PREMIUM|TAUNT|DIVINE_SHIELD|REBORN|POISONOUS|VENOMOUS|WINDFURY|MEGA_WINDFURY|STEALTH|FROZEN|TECH_LEVEL)";
    private const string Table = "(?:HERO|HERO_POWER|MINION|BATTLEGROUND_TRINKET|BATTLEGROUND_QUEST_REWARD)";
    private const string Offer = "(?:MINION|BATTLEGROUND_SPELL|SPELL)";
    private const string Tags = "(?: " + CardTag + "=" + Number + ")*(?: COST=" + Number + ")?";
    private const string SigilTag = "(?:BACON_EVOLUTION_CARD_ID|EXHAUSTED|QUEST_PROGRESS|QUEST_PROGRESS_TOTAL|TAG_SCRIPT_DATA_NUM_2|TAG_SCRIPT_DATA_NUM_3)";
    private const string At = " " + Small + " " + Card + " ";

    // A transfer with an id is a pair. With no visible card, the marker contains only a direction and "-".
    public static bool TransferMatches(string kind, string id, (char Side, string Zone)? previous, string next)
    {
        if (id == "-")
        {
            return true;
        }

        return kind == "PASS"
            ? previous is ('L', "HAND") && next == "X " + id
            : previous is null && next.StartsWith("E " + id + " L HAND ", StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="line"/> is a Battlegrounds event line of format 4.</summary>
    public static bool IsLine(string line) => Line().IsMatch(line);

    [GeneratedRegex(
        "^(?:"
        + "[TF] [1-9][0-9]{0,2} " + Number
        + "|f (?:WIN|LOSS|TIE) " + Number + " " + Number
        + "|M (?:BUY|SELL|MOVE|TRIGGER|PASS|RECEIVE) " + IdOrNone
        + "|M (?:PLAY|POWER|USE|ATTACK) " + IdOrNone + " " + IdOrNone
        + "|M (?:REFRESH|UPGRADE|FREEZE|DEATHS) -"
        + "|C (?:HERO|DISCOVER|TRINKET|QUEST) (?:" + Card + "|-) " + Card + "(?:," + Card + "){0,15}"
        + "|c " + Card
        + "|H (?:[1-9]|1[0-6]) " + Card + " " + Small + " " + Small + " [01]"
        + "|R " + Small
        + "|E " + Id + " (?:(?:L PLAY" + At + Table + "|L HAND" + At + Offer + "|L SECRET" + At + "SPELL|B PLAY" + At + Offer + "|O PLAY" + At + Table + "|P PLAY" + At + "MINION)" + Tags
        + "|[LO] SECRET" + At + "SPELL BACON_DEITY_SIGIL=1(?: " + SigilTag + "=" + Number + ")*)"
        + "|[XY] " + Id
        + "|Z " + Id + " " + Small
        + "|V " + Id + " (?:" + CardTag + "|" + SigilTag + ") " + Number
        + "|V (?:" + Id + " COST|L (?:REFRESH|UPGRADE|FREEZE)_COST) (?:-1|" + Number + ")"
        + "|V L (?:RESOURCES|RESOURCES_USED|TEMP_RESOURCES|PLAYER_TECH_LEVEL"
        + "|TAVERN_SPELL_ATTACK_INCREASE|TAVERN_SPELL_HEALTH_INCREASE|BACON_BLOODGEMBUFFATKVALUE|BACON_BLOODGEMBUFFHEALTHVALUE) " + Number
        + "|L " + Small + " [L-] " + Card + " " + Small + " " + Number + " " + Number + " " + Small
        + ")$", RegexOptions.CultureInvariant)]
    private static partial Regex Line();
}
