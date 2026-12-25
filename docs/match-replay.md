# Match replay ("разбор матча")

Click a game in History and its page opens: header, a turn-by-turn replay seen from either side, both decks and an
analysis. Modelled on what HSReplay / HDT / Firestone show; no code taken from them.

## The rule: during a game only what the player sees; after it, what the log revealed

**During a game - only what the player can see; after the match the review may show everything the log revealed by
the end of the game.** The overlay, the live trackers and everything shown while a game runs are unchanged by this
page. The page of a finished game shows, like HSReplay, the opponent's cards the game revealed later: a card that was
a card back in the opponent's hand and was played or shown later is face up on the earlier turns too, marked
"revealed on turn N"; the opponent's mulligan shows the kept and replaced cards that came to light; the Decks tab lists
every card the opponent revealed. A card the game never revealed (nowhere in the log) stays a card back.

**One exception during a game (owner's decision, 2026-10-29, "давай сделаем как в firestone"; legal report
`reference/reviews/LEGAL-Hearthpulse-bg-opponent-mmr.md`, L-M1):** Battlegrounds opponents' ratings from Blizzard's
public leaderboard, matched by the names the client shows on its leaderboard. The rating is open data outside the
client, not game state: the player could look the names up on Blizzard's site. It stays an off-by-default option with
the conditions in [bg-opponent-mmr.md](bg-opponent-mmr.md) (whole table downloaded, names never sent or saved, "?"
for a shared name, "<8000" below the table, no lobby average). Nothing else from outside the client is covered.

How the two parts stay apart:

- The **events** of the file are recorded as seen, under the rules below (`ReplayRecorder.Events`). They are the same
  during and after a game and never hold a later reveal.
- The **post-game part** (`N`, `K` lines, format 3) is appended only by `ReplayRecorder.Text()` when a game that
  ended is saved (an abandoned game - the client left mid-game - is saved without it: it may go on after a reconnect): the game entity behind each opponent card back and what the log revealed about each opponent entity
  that was hidden (hand, secret, deck) by the end. Only `MatchReplay`/`MatchPage` read it.
- Test: `ReplayRevealTests.The_live_game_gets_nothing_from_the_future` (the live view and the events at turn 5 hold
  nothing of the card played on turn 7, and stay as they were after it).

### Events: as the player saw them

The event lines show only what the local player could see at that moment. This is enforced **when recording**
(`ReplayRecorder`, the same for live games and log imports).

- A card's id is written only while the card is face up for the local player: anything in `PLAY` or `GRAVEYARD`, the
  local player's `HAND` and `SECRET` zones, an opponent's quest. The opponent's hand and secrets are card backs: no
  id, no tags, no creator (`CREATOR_DBID` is never read), only "entered hand on turn N" and how it got there as the
  player saw it (`ORIGIN`: start / drawn / created / returned / stolen / coin / unknown). An opponent's secret-zone
  card is a card back whatever order `ZONE=SECRET` and `SECRET=1` arrive in. An opponent's quest is face up from the
  play that shows it, its `P` line included, though its `SHOW_ENTITY` gives `ZONE=SECRET` before `QUEST=1`: a card
  shown into a secret zone is placed once all the tags of its reveal are in (`Entity.Revealing`).
- **A deck is a number of cards, nothing more** (`D L 24`, `D O 25`). No card in a deck has a replay id: a card that
  goes into a deck (a mulligan, a trade, a shuffle) only ends its hand or table id (`X n`), and a drawn card is a new
  id in the hand. Which card was drawn therefore cannot be told from the file: the review of v1 found that per-card
  deck ids linked "sent back at the mulligan" with "drawn later and played" (6 of 20 games on 23.10).
- Any card crossing a hidden zone (a deck, the opponent's hand, an opponent's secret) gets a new replay id, so it
  cannot be followed in the events. Game entity ids are never written in the events (only in the post-game part).
- Tags are written for face-up cards only, from a short allow-list (stats, keywords, mana). Choices are the local
  player's only (the parser reports nothing else).
- The filter depends on which player is local, so the recorder checks it: a game whose mulligan offer belongs to the
  player taken for the opponent, or whose "opponent" holds named starting cards while the local player holds none, is
  not recorded at all.
- After the game-over step only the result line is written; the last frame is what the game showed at its end.
- No new memory reads: the header uses what the tracker already has (our rank, the opponent's rank medal the client
  shows at game start, BG rating), read-only.

### Battlegrounds: as seen

A Battlegrounds game (format 4) is recorded by `BattlegroundsReplayRecorder`, which `ReplayRecorder` hands the game's
events once the game is Battlegrounds and the local player is known (live games and log imports alike), on the same
rule:

- **Bob's offer only in the tavern.** When a combat starts every offer card leaves view (`X`), and a card of the offer
  left in play during the fight (a frozen one) is never taken for the opponent's; it shows again in the next tavern. A
  recording that starts during a combat (a reconnect) takes a frozen minion in Bob's play for his offer.
- **The combat opponent only during the combat with it**: its hero (a hero in the innkeeper's slot with a leaderboard
  slot, `PLAYER_ID`; Bob has none), hero powers, trinkets and board in play. They leave view at the combat's end; the
  page keeps no "last known board" between combats.
- **No hand but ours, no other player's tavern**; no secret but our quest and the Deity's sigil (ours, and the combat
  opponent's during the fight with it: "The Deity's sigil" below); nothing set aside except the options of our own
  choices, as card ids on the `C` line.
- **Duos** (format 5). A local player's `BACON_DUO_TEAMMATE_PLAYER_ID` matches the active fighter
  (`BACON_CURRENT_COMBAT_PLAYER_ID`) or the player id of the combat hero, even when the combat copy has
  no team tag. The fighter and hero can change in either order. The most recent confirmed fighter determines
  the side of incoming minions. In older logs the partner is the other hero on our team.
  At the even turn boundary, Companion remembers the tavern hero and board before any swap. The tracker and
  recorder resolve the fighter from the same state. The hero in the lobby still determines the final place.
  A change of fighter within a round continues that combat. The return of tavern minions cannot settle
  the fight. A shared hit counts once even if the log updates both heroes. An unfinished fight stays open.
  The local hero and powers already shown can be set aside while the partner fights. The recorder keeps the
  local panel until it returns or the combat ends. A new combat hero on the same controller cannot replace it.
  A minion first shown while the partner is fighting gets side `P`. Our minions already visible stay
  `L` even if taken off the board and returned before our portrait. A late position change on the
  partner's power cannot move it to our panel. Returning to the local player after the combat has closed
  cannot start a second fight in that round. A separate player on our team can also own the partner's minions. Only minions in play during a
  fight are shown. The partner's hand, shop, hero power, trinkets and choices stay private; their hero only as the
  leaderboard shows it (their `L` row, `partnerHeroCardId`: "Data for the 3D player").
  A confirmed combat copy of a team hero hitting the opposing hero counts as a win without replacing our hero on the
  board. A loss uses our own change in health and armor once, even if the partner also takes the damage.
- **No names**: no player name, BattleTag, account id, rating or MMR of anybody (the bg-mmr rule); the leaderboard is
  hero card ids with place, health, armor and tavern tier, as the game shows them. The file's summary has our hero,
  place and rating (`ReplaySummary`), never a name.
- Enchantments, the game, the players, buttons and empty trinket slots (`BG30_Trinket_1st/2nd`) are never cards on
  screen.

## Storage

- One file per game: `<data>/replays/<started yyyyMMddHHmmss>-<hash of game key>.hpr`. Gzip of UTF-8 text lines,
  written to a temp file of its own and moved into place. The name is a pure function of the game key, so a re-import
  writes nothing new (`ReplayStore.Save` skips an existing file of the current format).
- `history.db`: new column `replay TEXT NULL` (file name), appended to `HistoryStore.AddedColumns`; filled live by
  `GameSession`, by `LogBackfill` for imported games, kept by `FillMissingFields`. Old rows: NULL -> "No replay for
  this game".
- Reconnects: the part of a game played before the client went away is a separate (abandoned) row that the
  reconnect's row replaces. Its replay goes with it (`HistoryStore.Replays`): the reconnect takes the file over when
  it has none of its own, else the file is deleted; an abandoned part saved after its reconnect deletes its own file.
  A reconnect's replay starts from the table at the moment of the reconnect.
- Limits (`ReplayStore`): a game stops recording after 60 000 events (marked `truncated`); a Battlegrounds game after
  100 000 events, and a combat stops adding steps after 800 (its state lines go on, the end still shows, marked
  `truncated`); the folder keeps at most
  300 MB / 3 000 files (Settings → Data says so), oldest game first (by the start time in the name, else by the
  file's date). A log import trims once at the end. A deleted file just means "no replay".
- Format 1 (`HPR1`, with deck card ids in the events) is never read: such a file is deleted when it is opened or saved
  over, and the first trim of a session deletes every one left (plus temp files a crash left behind).
- Format 5 (`HPR5`) adds the partner's combat minions (side `P`) and hand transfers. Only a game with one of
  those events needs format 5. The public copy keeps them. A partner's hand, shop and name are never written.
  A direct controller change between our player and the partner in a recruit phase yields `M PASS n` before
  the local card leaves or `M RECEIVE n` before it arrives (`-` when no id is visible). There is no guess from a
  disappearing card or a new draw. A log without that evidence can still show the partner in combat.
  For a known id, the next event must remove the local hand card (`X n`) or show a new one (`E n L HAND …`).
  Import and sharing reject mismatched pairs. Direct playback never substitutes a stale card.
- Battlegrounds summaries keep the first positive `boardSkinId`, observed combat choices as `boardSkins`
  (objects with `turn` and `id`), `bartenderDbfId` and, when available, `bartenderCardId`. They are optional.
  The recorder ignores a zero reset between choices. The last valid entry for each turn wins. A missing skin can use the pack's original board.
- Format 2 (`HPR2`, events only) is still read: its games show as seen, without later reveals. Format 3 (`HPR3`) is
  read too: its Battlegrounds games have rounds and lobby but no steps (they cannot be rebuilt without the log). A log
  import of the same game replaces either with format 4 (`ReplayStore.Save` overwrites any file that is not of the
  current format).
- Size on a real game (28.10, 12 turns, 12 combats): 2 935 event lines, 368 steps, 67 KB of text, 14 KB gzip.

### File format 3

```
HPR3
{"kind":"constructed"|"battlegrounds","localRank":..,"opponentRank":..,"truncated":..,"events":..}
<event lines>
```

The header holds only what the history row lacks (both ranks), whether the game was cut at the event cap and how
many lines follow; no names. Events (space-separated; `L`/`O` = local/opponent side; `n` = replay id; `-` = none):

| Line | Meaning |
|---|---|
| `T turn side secs` | Game turn starts, `side` is to act; `secs` since game start |
| `D side count` | The side's deck now holds `count` cards |
| `E n side zone pos card type [TAG=v ...]` | Card `n` now is in `zone` (`PLAY`, `GRAVEYARD`, `HAND`, `SECRET`) at `pos` (card `-` = card back); face-up tags follow |
| `X n` | Card `n` left view (into a deck, a hidden zone under a new id, or set aside) |
| `V n TAG v` | Face-up tag change (`n` may be `L`/`O` for the player: mana, spell damage, the local mulligan state and result) |
| `B` | A card is about to be played: a step boundary (its `P` follows once the card left the hand) |
| `P n target` | Card `n` played from hand (target `n` or `-`) |
| `U n target` | Card `n` already on the table used: hero power, location |
| `A n target` | `n` attacks `target` |
| `C kind source opt,opt,..` | Local choice offered (Discover etc.); `c card` = picked |
| `Z n pos` | Card `n` moved within its zone |
| `S step` | Game step `BEGIN_MULLIGAN`, `MAIN_READY`, `FINAL_GAMEOVER` |
| `t n KEYWORD` | Face-up card `n` triggered; its effects follow (since 2026-12-22: "What the client draws") |
| `r elapsed limit` | The rope burns: `elapsed` seconds of a turn of `limit` (since 2026-12-22: "What the client draws") |
| `R result` | Local PLAYSTATE at the end |

Post-game part, after the events (written once the game is over, read only by the match page):

| Line | Meaning |
|---|---|
| `N n entity` | Opponent card back `n` (hand or secret) was game entity `entity` |
| `K entity card turn how created [from]` | What the log revealed about an opponent entity that was hidden: the first card id it was given (later ids are transformations, as `initial_card_id` in python-hearthstone), the game turn of that, how it came to light (`played` from hand, `summoned` to the table, `burned` - into the graveyard without being played, `shown` - anything else), `1` when created during the game (not a deck card; the Coin too), and `TRANSFORMED_FROM_CARD` (dbf id) when set - the page then names the card it was in hand |

The opponent's mulligan is read from the events with `N`: its hand at `S BEGIN_MULLIGAN` against its hand at
`S MAIN_READY` (at most four cards; the Coin, hidden as a fifth opening card in real logs, is left out).

A card back in the opponent's hand carries `ORIGIN=...` instead of tags. The local mulligan is
`C MULLIGAN - <offered>`; what went back is read from the hand while the replacements are dealt.

In format 3 Battlegrounds games had no events; their file held one JSON line after the header: rounds (turn, tier,
health, our board, the combat opponent's hero and board as fought, shop offers, result and damage) and the lobby
(heroes, final places). Format 4 keeps that line as its `G` line.

### File format 4

```
HPR4
{"kind":"constructed"|"battlegrounds","summary":{...},"localRank":..,"opponentRank":..,"truncated":..,"events":N}
<N event lines>
<post-game part>      Constructed: N/K lines as in format 3; Battlegrounds: one line G {json BattlegroundsReplayData}
```

The header adds `summary` (`ReplaySummary`): mode, game type, format, start (UTC), seconds, our hero and class, the
opponent's hero, class and archetype (Constructed), result, turns, first/coin, deck code, place, rating before and
after, tavern tier, anomaly, tribes, and for Battlegrounds the hero powers, trinkets, final board (stats, golden,
keywords), hand at the end and the lobby's Deity (`deityDbfId`, `deityCardId`: see "Hero choice" below). No names, BattleTags, account ids or deck name. Constructed events are the grammar of
format 3, with the tags of "Sleeping minions and quest progress" and "Live card text" below added since 2026-12-17 and
the lines of "What the client draws" since 2026-12-22 (same format line).

### Sleeping minions and quest progress (Constructed)

The client draws a "Zzz" over a minion that cannot attack yet, and a quest's "x/y" when its progress moves. Neither
was in the file before 2026-12-17; since then the Constructed recorder writes these tags (`E` and `V` lines, the same
grammar as the other face-up tags, written when not 0 on an `E` line), and the summary says so with
`"minionSleep":true` (a reader draws no Zzz in a file without it: there every count reads 0).

The rule is the client's own (`EntityBase.IsAsleep`, client 37.2.2): asleep when `SHOW_SLEEP_ZZZ_OVERRIDE`, else when
`NUM_TURNS_IN_PLAY` and `NUM_ATTACKS_THIS_TURN` are 0 and the minion has none of `CHARGE`, `NON_KEYWORD_CHARGE`,
`RUSH`, `UNTOUCHABLE` (a dormant minion has it), `ACTIVATABLE_MINION`; also never for a card that refers to
`AUTO_ATTACK` (card data, not in the file). `EXHAUSTED` and `FROZEN` play no part, and `JUST_PLAYED` is cleared by the
end of the play. The client wipes every Zzz at each turn change; in the log `NUM_TURNS_IN_PLAY` rises for every
entity in play, both sides, at each turn start (arena.power.log of `.hp-cache/arena-logs`), and a minion that comes
back into play (returned, stolen) gets it set to 0 again (hslog's 49534 log).

| Tags | Written for | When |
|---|---|---|
| `NUM_TURNS_IN_PLAY` | a face-up minion in `PLAY` | on its `E` line; `V` only when it leaves 0 or comes back to 0 (a value above 1 is not kept up to date) |
| `NUM_ATTACKS_THIS_TURN` | a face-up minion in `PLAY` | `V` while the minion's `NUM_TURNS_IN_PLAY` is 0 (a Rush or Charge attack on its first turn), and its clearing after a count was written |
| `CHARGE` `NON_KEYWORD_CHARGE` `RUSH` `UNTOUCHABLE` `ACTIVATABLE_MINION` `SHOW_SLEEP_ZZZ_OVERRIDE` | a face-up minion in `PLAY` | every change |
| `QUEST_PROGRESS` `QUEST_PROGRESS_TOTAL` | a face-up card in `SECRET` (a quest, a questline; the opponent's quest is face up) | every change |

Nothing of these is written in a hand, a graveyard or for a card back. On the arena game of `.hp-cache/arena-logs`
(917 events) they add 1.2 KB to 15.3 KB (7.8 %), 269 bytes packed (+6.7 %): one `NUM_TURNS_IN_PLAY` line per minion
that stays a turn, a few Rush lines, the quest's progress. The import filter accepts them (`ReplayImport` grammar)
and keeps `minionSleep`; an older Hearthpulse refuses a file with them on import (its grammar does not know them).

### Live card text (Constructed)

A hand card's text shows numbers the game changes: spell damage ("Deal *4* damage" with Spell Damage +1), doubled
spell damage or healing, and counters (`{0}` in the text: "Costs (1) less for each ...", a card's stored value). Since
2026-12-17 the recorder writes what that text reads, and the summary says so with `"liveText":true` (a reader shows
the printed text in a file without it).

| Tags | Line | Written for | When |
|---|---|---|---|
| `CURRENT_SPELLPOWER` `SPELLPOWER_DOUBLE` `HEALING_DOUBLE` `SPELL_HEALING_DOUBLE` | `V L TAG v` / `V O TAG v` | both players | every change |
| `TAG_SCRIPT_DATA_NUM_1` `TAG_SCRIPT_DATA_NUM_2` | `E` (`TAG=v`, when not 0) and `V n TAG v` | a face-up card in `HAND` | every change while in hand |

Real logs write the player tags by name (`TAG_CHANGE Entity=<player> tag=CURRENT_SPELLPOWER value=2`,
34104_subspell.power.log of `.hp-cache/ext-logs`). Script data is not written for a card on the table, in a graveyard
or for a card back. On the arena game of `.hp-cache/arena-logs` they add 69 bytes to 17.0 KB (31 bytes packed); on
the spell-damage game of 34104_subspell.power.log 393 bytes to 91.4 KB (93 bytes packed). The import filter accepts
them and keeps `liveText`; an older Hearthpulse refuses a file with them on import.

Battlegrounds events, one space between tokens, nothing else on the line. Tokens: `n`, `t` - a replay id
`[1-9][0-9]{0,6}`, `-` where a line allows none; `card` - a card id `[A-Za-z0-9_]{1,64}`; numbers (`secs`, `taken`,
`dealt`, `v`, `health`, `armor`) - `0` or `[1-9][0-9]{0,8}`, never negative; small numbers (`pos`, `place`, `slot`,
`tier`, `left`, `price`) - `0`-`99`; `turn` - `1`-`999`. A step line closes the step before it; the step's table is the state when the
next step line comes. `BattlegroundsReplayGrammar` (internal, Core) holds this table as one regular expression: every
line the recorder writes matches it (tests run it over the 28.10 game and the fixture), and a stricter check of a
foreign file can start from it.

| Line | Meaning |
|---|---|
| `T turn secs` | The tavern of Battlegrounds turn `turn` ((TURN + 1) / 2) opens; `secs` since game start. Step |
| `F turn secs` | The combat of `turn` starts on BOARD_VISUAL_STATE 2, BACON_IN_COMBAT_PHASE 1, or the first positive local BACON_CURRENT_COMBAT_PLAYER_ID on an even Duos turn. Step |
| `f result taken dealt` | The combat ends (BOARD_VISUAL_STATE 1, BACON_IN_COMBAT_PHASE 0, the next odd TURN or our end): `WIN`, `LOSS` or `TIE` and the hero damage of the attack after the fight. Step: the boards as the fight left them; the lines after it (the game's clean-up) show with the next step |
| `M kind n` | A step about one card or none: `BUY n`, `SELL n`, `MOVE n`, `TRIGGER n` (a card's trigger); `n` may be `-` (no `CARD_TARGET`, a source never shown) |
| `M kind n t` | A step with a target: `PLAY n t`, `POWER n t` (hero power), `USE n t` (an activated power of our minion on the table), `ATTACK n t`; either may be `-` |
| `M kind -` | A step about no card: `REFRESH -`, `UPGRADE -`, `FREEZE -` (freeze or unfreeze), `DEATHS -` |
| `C kind source opt,opt,..` | Our choice, written at the pick with the options as they were then (a hero reroll changes one): `HERO`, `DISCOVER`, `TRINKET`, `QUEST`; `source` a card id or `-`; 1-16 option card ids. Step (the hero choice opens the game). A choice the log never shows picked (the turn ran out) is written without `c` when the next choice comes, the combat starts or the game ends |
| `c card` | Our pick, one of the options of the `C` before it (several lines for several picks) |
| `H slot card left price lock` | Our hero choice's slot `slot` (`1`-`16`, the option's place in the `C HERO` line that follows) shows hero `card`; `left` - rerolls the slot still has, `price` - the number on the reroll tokens, `lock` - `1` for a hero offered locked, else `0` (tags in "Hero choice" below). Written for every slot when the choice is offered, then for each slot that changed when an option is rerolled and at the pick, all before the `C HERO`; only in a lobby with hero rerolls or a locked hero. Not a step: the match page and its frames skip it |
| `R place` | The game is over for us: our hero's leaderboard place when it ended (`0` when the game gave none). A log without `PLAYSTATE` lines gets it when the game is complete with our place set. Step |
| `E n side zone pos card type [TAG=v ...]` | Card `n` is shown at `zone` slot `pos` (`0` for a hero, a hero power, a trinket, a card just put in hand). `side` + `zone` + `type`: `L PLAY` `HERO HERO_POWER MINION BATTLEGROUND_TRINKET BATTLEGROUND_QUEST_REWARD`; `L HAND` `MINION BATTLEGROUND_SPELL SPELL`; `L SECRET` `SPELL` (our quest); `B PLAY` (Bob's offer) `MINION BATTLEGROUND_SPELL SPELL`; `O PLAY` (the combat opponent) the types of `L PLAY`; `P PLAY` (our Duos partner's table in combat, format 5) `MINION` only; `L SECRET` / `O SECRET` `SPELL` with `BACON_DEITY_SIGIL=1` first: the Deity's sigil, ours or the combat opponent's. Nothing else. Tags from `ATK HEALTH DAMAGE ARMOR PREMIUM TAUNT DIVINE_SHIELD REBORN POISONOUS VENOMOUS WINDFURY MEGA_WINDFURY STEALTH FROZEN TECH_LEVEL`, a sigil's from `BACON_EVOLUTION_CARD_ID EXHAUSTED QUEST_PROGRESS QUEST_PROGRESS_TOTAL TAG_SCRIPT_DATA_NUM_2 TAG_SCRIPT_DATA_NUM_3`, written when not 0 |
| `X n` | Card `n` left view (sold, refreshed away, removed after a fight) |
| `Y n` | Card `n` died (from play to the graveyard): shown dying in this step, gone after it |
| `Z n pos` | Card `n` moved to slot `pos` |
| `V n TAG v` | A tag of card `n` (the lists above: a sigil's for a sigil, the card tags for any other card), the value the block left |
| `V L TAG v` | Our player: `RESOURCES`, `RESOURCES_USED`, `TEMP_RESOURCES` (gold), `PLAYER_TECH_LEVEL`; since 2026-12-22 the buttons' prices ("What the client draws"); since 2026-12-17 also what a card's text reads: `TAVERN_SPELL_ATTACK_INCREASE`, `TAVERN_SPELL_HEALTH_INCREASE` (the extra +X/+Y tavern spells give), `BACON_BLOODGEMBUFFATKVALUE`, `BACON_BLOODGEMBUFFHEALTHVALUE` (a Blood Gem's extra stats), as the log writes them on our player entity (`TAG_CHANGE Entity=<player> tag=TAVERN_SPELL_ATTACK_INCREASE value=1`). Not written while 0, so a file without them means no bonus; an older Hearthpulse refuses a file with them on import |
| `L slot side hero place health armor tier` | A leaderboard row changed: `slot` = the game's player slot, `side` `L` ours or `-`, the hero card shown, place (`0` before it is known), health left (`0` for a dead hero, never negative), armor, tavern tier. The rows before `f` and `R` are the ones of that moment |

Rules a reader (and the import sanitizer) can check: `H` lines come before the `C HERO` they describe;
`B` cards never appear between `F` and `f`; `O` cards only there
(all of them leave view by the next `T`); `P` cards only there and only in a format 5 file (they leave view by the next
`T` too); `HAND` only on side `L`, `SECRET` on side `L` or, for the Deity's sigil only (`BACON_DEITY_SIGIL=1`), `O`;
a `V`/`Z`/`X`/`Y` line only for a card shown. Steps: a tavern action is one top-level block of ours (`TB_BaconShop_DragBuy(_Spell)` buy, `TB_BaconShop_DragSell`
sell, `TB_BaconShop_8p_Reroll_Button` refresh, `TB_BaconShopTechUp0N_Button` upgrade, `TB_BaconShopLockAll_Button`
freeze, a PLAY from our hand, a hero power, a PLAY of our minion on the table (its activated power: `USE`),
`MOVE_MINION` or a slot change of ours outside a block, a TRIGGER of a card
of ours in play); in combat an ATTACK, a DEATHS block where a shown card died, or a TRIGGER of a minion, hero, hero
power, trinket or quest reward of either side. Blocks of the game, a player or an enchantment are no step; nested
blocks belong to the step around them; a step writes the values its block left, one line per card and tag. Real logs
leave some blocks without their `BLOCK_END` (a play with a choice, a minion's activated power): a player's PLAY or
MOVE_MINION and every game STEP but `MAIN_END` are printed at the top level, so they end such a step.

### Hero choice: the Deity and the reroll tokens

What the hero choice shows besides the heroes (task of 2026-12-08 for the web player). Checked on the kept logs of
2026-12-05..08: 14 Battlegrounds games in 6 sessions, 3 of them with a hero reroll (2026-12-05 games 3 and 5,
2026-12-08 game 1). Lines as the log prints them, our BattleTag left out:

```
GameState.DebugPrintPower() -     GameEntity EntityID=22
GameState.DebugPrintPower() -         tag=BACON_MULLIGAN_HERO_REROLL_ACTIVE value=1
GameState.DebugPrintPower() -         tag=BACON_GLOBAL_OLD_GOD_DBID value=130610
GameState.DebugPrintPower() -         tag=BACON_GLOBAL_OLD_GOD_SUMMON_REQ value=4
GameState.DebugPrintPower() -     TAG_CHANGE Entity=22 tag=BACON_NUM_MAX_REROLL_PER_HERO value=1
GameState.DebugPrintPower() -     TAG_CHANGE Entity=95 tag=BACON_LOCKED_MULLIGAN_HERO value=1
GameState.DebugPrintPower() -     TAG_CHANGE Entity=94 tag=BACON_LOCKED_MULLIGAN_HERO value=1
GameState.DebugPrintEntityChoices() - id=1 Player=... TaskList=7 ChoiceType=MULLIGAN CountMin=1 CountMax=1
GameState.DebugPrintPower() - TAG_CHANGE Entity=... tag=BACON_NUM_PAID_REROLLS_USED value=1
GameState.DebugPrintPower() - CHANGE_ENTITY - Updating Entity=[entityName=... id=97 zone=HAND zonePos=2 cardId=TB_BaconShop_HERO_39_SKIN_F player=8] CardID=TB_BaconShop_HERO_55_SKIN_E
GameState.DebugPrintPower() -     tag=BACON_NUM_MULLIGAN_REFRESH_USED value=1
```

- **The Deity** is the game entity's `BACON_GLOBAL_OLD_GOD_DBID`, set in the `CREATE_GAME` block and never changed by
  a `TAG_CHANGE` in any of the 14 games (a reconnect's game dump carries it again). It is one value per game, so it goes
  in the header's summary: `deityDbfId` (the tag's dbf id) and `deityCardId` (its card id when the card data knows it:
  130610 is `BGFYM_000`, 132532 `BGFYM_011`; 132510, also seen, was not in HearthstoneJSON or hsbg.cards yet). Both are
  left out when the lobby has no Deity. `BACON_GLOBAL_OLD_GOD_SUMMON_REQ` (4 or 3) is not written.
- **Hero rerolls.** The game entity says the lobby has them (`BACON_MULLIGAN_HERO_REROLL_ACTIVE` 1) and how many times
  each offered hero can be rerolled (`BACON_NUM_MAX_REROLL_PER_HERO`, 1 in every game). Two of the four heroes come
  locked (`BACON_LOCKED_MULLIGAN_HERO` 1). A reroll raises our player's `BACON_NUM_PAID_REROLLS_USED`, then turns the
  option into another hero by a `CHANGE_ENTITY` that carries the slot's count `BACON_NUM_MULLIGAN_REFRESH_USED`. Hence
  the `H` line: `left` = rerolls per hero - the slot's count (not below 0; 0 in a lobby without rerolls), `price` = our
  `BACON_NUM_PAID_REROLLS_USED`, `lock` = `BACON_LOCKED_MULLIGAN_HERO`.
- **What the log does not say.** No tag holds a price: the token's number is our reroll count, which matches the
  reference video (0 on every token before the first reroll, which is free; 1 after it). No game rerolled twice (two
  heroes can be rerolled once each), so whether the number grows past 1 is unchecked. Whether a locked hero shows a
  token is not in the log: its line keeps both `left` and `lock`. Other players' offers and rerolls are hidden and not
  in our log.

The example file of 2026-12-08 game 1 starts (slots in the order of the `C HERO` options; slot 2 rerolled, slot 3
picked):

```
H 1 BG36_HERO_105 1 0 1
H 2 TB_BaconShop_HERO_39_SKIN_F 1 0 0
H 3 BG20_HERO_201_SKIN_B 1 0 0
H 4 BG31_HERO_802 1 0 1
H 1 BG36_HERO_105 1 1 1
H 2 TB_BaconShop_HERO_55_SKIN_E 0 1 0
H 3 BG20_HERO_201_SKIN_B 1 1 0
H 4 BG31_HERO_802 1 1 1
C HERO - BG36_HERO_105,TB_BaconShop_HERO_55_SKIN_E,BG20_HERO_201_SKIN_B,BG31_HERO_802
c BG20_HERO_201_SKIN_B
```

and its header's summary holds `"deityDbfId":130610,"deityCardId":"BGFYM_000"`.

The format number stays: `H` is a new line kind and the Deity two new summary fields. The match page
(`BattlegroundsMatchReplay`) and the web player's parser skip a line kind they do not fold and keep reading the rest;
a reader of the header ignores fields it does not know. The import, Share and upload filter (`ReplayImport`) of this
version accepts `H` lines (`BattlegroundsReplayGrammar`) and keeps the two fields; an older app's import refuses a file
with `H` lines, as any line outside its grammar.

### The Deity's sigil

What the game draws as the Deity's medallion by a hero, ours all game and the combat opponent's in the fight (task of
2026-12-09 for the web player). Checked on the kept logs of 2026-12-05..08 (copies): 15 Battlegrounds games, 10 of
them with a sigil. Lines as the log prints them, the entity in brackets shortened to its id:

```
GameState.DebugPrintPower() -     FULL_ENTITY - Creating ID=357 CardID=BG_OldGod
GameState.DebugPrintPower() -         tag=CONTROLLER value=3
GameState.DebugPrintPower() -         tag=CARDTYPE value=SPELL
GameState.DebugPrintPower() -         tag=TAG_SCRIPT_DATA_NUM_2 value=1
GameState.DebugPrintPower() -         tag=ZONE value=SECRET
GameState.DebugPrintPower() -         tag=BACON_EVOLUTION_CARD_ID value=132532
GameState.DebugPrintPower() -         tag=TAG_SCRIPT_DATA_NUM_3 value=1
GameState.DebugPrintPower() -         tag=QUEST_HIDE_PROGRESS value=1
GameState.DebugPrintPower() -         tag=BACON_DEITY_SIGIL value=1
GameState.DebugPrintPower() -     BLOCK_START BlockType=TRIGGER Entity=357 ... EffectIndex=6 ...
GameState.DebugPrintPower() -         TAG_CHANGE Entity=357 tag=TAG_SCRIPT_DATA_NUM_1 value=4
GameState.DebugPrintPower() -         TAG_CHANGE Entity=357 tag=QUEST_PROGRESS_TOTAL value=4
    (each combat: the opponent's copy, made under our controller and set aside, then theirs)
GameState.DebugPrintPower() -     HIDE_ENTITY - Entity=[id=497] tag=ZONE value=SETASIDE
GameState.DebugPrintPower() -     TAG_CHANGE Entity=[id=497] tag=CONTROLLER value=11
GameState.DebugPrintPower() -     SHOW_ENTITY - Updating Entity=[id=497] CardID=BG_OldGod
GameState.DebugPrintPower() -         tag=ZONE value=SECRET
GameState.DebugPrintPower() -         tag=QUEST_PROGRESS value=0
GameState.DebugPrintPower() -     TAG_CHANGE Entity=[id=497] tag=ZONE value=REMOVEDFROMGAME
    (an Aberration of ours died: the sigil's own block at the top level)
GameState.DebugPrintPower() - BLOCK_START BlockType=TRIGGER Entity=[id=393] ... TriggerKeyword=OBJECTIVE
GameState.DebugPrintPower() -     TAG_CHANGE Entity=[id=393] tag=QUEST_PROGRESS value=4
GameState.DebugPrintPower() -     TAG_CHANGE Entity=[id=393] tag=TAG_SCRIPT_DATA_NUM_1 value=0
GameState.DebugPrintPower() -     FULL_ENTITY - Creating ID=4190 CardID=BGFYM_000
GameState.DebugPrintPower() -     TAG_CHANGE Entity=[id=393] tag=EXHAUSTED value=1
```

(2026-12-06 00:09 session L2381-2411, L5537-6621; 2026-12-05 game 4 L659859-659934.)

- **The entity** is `BG_OldGod` ("Secret Deity [DNT]"), a `SPELL` with `BACON_DEITY_SIGIL` 1, in a SECRET zone. Ours
  is created on turn 1 and stays all game. The combat opponent's is a new entity every combat: created under our
  controller in SETASIDE, made theirs (HIDE_ENTITY, CONTROLLER) and revealed in their SECRET zone (SHOW_ENTITY) when
  the combat starts, put in REMOVEDFROMGAME when it ends, where the game resets its tags (another Deity's dbf id among
  them). The recorder writes it only from the reveal to the removal, and never a secret of theirs beside it.
- **Not every lobby with a Deity has one.** In 5 of the 15 games the game entity named a Deity
  (`BACON_GLOBAL_OLD_GOD_DBID`, so the summary's `deityDbfId` is there) but the log has no sigil at all and hardly an
  Aberration (0-10 `CARDRACE` lines naming one, against 73-431 in the games with a sigil). Draw the medallion from the
  sigil's line, not from the summary. A file whose events would carry the sigil says so in its summary,
  `"deitySigils":true` (written since 2026-12-09 whenever the Battlegrounds events are written): there, no sigil line
  means the game showed no medallion. An older file has no such field and cannot tell; a reader may fall back to
  `deityDbfId` for it.
- **Its tags**, written on its `E` line (after `BACON_DEITY_SIGIL=1`, when not 0) and as `V` lines:
  - `BACON_EVOLUTION_CARD_ID` - the Deity it shows (dbf id; always the lobby's here: 130610 `BGFYM_000`, 132532
    `BGFYM_011`, 132510).
  - `QUEST_PROGRESS` / `QUEST_PROGRESS_TOTAL` - our Aberrations dead in this combat / the count that awakens the Deity
    (4, 3 with 132510). The progress rises in the sigil's own block after a deaths block and goes back to 0 in its
    block at the next tavern's `MAIN_START_TRIGGERS`; the opponent's copy is revealed with its own (0 at all 101
    reveals here).
    `TAG_SCRIPT_DATA_NUM_1`, the "N more!" of its text, was the total minus the progress at the end of every block (289
    changes) and is not written.
  - `EXHAUSTED` 1 - dark: the Deity awoke in this combat (set in the block where the progress reaches the total, the
    one that summons the Deity). Back to 0 with the reset. The game also sets it to 1 at every tavern's `MAIN_READY` and back to 0
    at `MAIN_START_TRIGGERS` (97 times): the file then has `EXHAUSTED 0`, or 1 then 0 when a step of ours (a Discover
    at the turn's start) comes in between.
  - `TAG_SCRIPT_DATA_NUM_2` / `TAG_SCRIPT_DATA_NUM_3` - the Deity's Attack and Health as its text says ("awaken
    Y'Shaarj 24/16"); they grow during the game. `BACON_EVOLUTION_CARD_OVERWRITE_ATK` / `_HEALTH` follow them a few
    lines later with the same numbers and are not written; nor are `QUEST_HIDE_PROGRESS` (always 1),
    `TAG_SCRIPT_DATA_NUM_4` / `_6` (the total, the Deity's dbf id again), `USE_ALTERNATE_CARD_TEXT` and `SCORE_VALUE_1`
    (set with the awakening).
- **Steps.** The sigil's own blocks are no step, as before: what they change, the Deity they summon included, shows
  with the next step. The opponent's sigil leaves view (`X`) with their table. Neither is a trinket: the summary's
  trinkets and the match page's trinket row leave it out (by its card id).

The 2026-12-06 game (5th place) starts, and a later fight of 2026-12-05 shows an opponent's Deity awaking:

```
E 3 L SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 BACON_EVOLUTION_CARD_ID=132532 TAG_SCRIPT_DATA_NUM_2=1 TAG_SCRIPT_DATA_NUM_3=1
V 3 QUEST_PROGRESS_TOTAL 4
F 1 75
E 12 O SECRET 0 BG_OldGod SPELL BACON_DEITY_SIGIL=1 BACON_EVOLUTION_CARD_ID=132532 QUEST_PROGRESS_TOTAL=4 TAG_SCRIPT_DATA_NUM_2=1 TAG_SCRIPT_DATA_NUM_3=1
f LOSS 2 0
X 12
...
V 71 QUEST_PROGRESS 3
V 71 EXHAUSTED 1
```

The format number stays: the sigil adds tags to the `E` and `V` lines and `SECRET` to side `O`. The match page folds
it as a card. The web player's parser (`packages/hpr`, `fold.ts`) takes an `E` line of any zone on sides
`L B O P` and a `V` line of any tag: it neither skips nor refuses them; its frames carry the sigil as a card (side,
`SECRET`, card id, type) without these tags (`BgCard` has no field for them), its changes (`show`, `tag`) carry them.
The import, Share and upload filter of this version accepts them (`O SECRET` only with `BACON_DEITY_SIGIL=1`); an older
app's import refuses such a file, as any line outside its grammar.

### Data for the 3D player (Prometeusz)

What the 3D web player (Prometeusz, `D:\Hearthpulse\Prometeusz`, its `planning/roadmap.md` stage 1 "Data") found
missing in the files. Recorded since 2026-12-21 with the same format line (`HPR4`, `HPR5` for a Duos file with the
partner's table): new tags on lines the grammar already had, new summary fields, no new line kind. Source in the log
and what a reader does with it:

| Data | In the file | From the log | Meaning |
|---|---|---|---|
| Target of a play or a use (Constructed) | `P n t`, `U n t` (unchanged lines; `t` was mostly `-` before) | `TAG_CHANGE Entity=[... id=84 zone=HAND ...] tag=CARD_TARGET value=4` inside `BLOCK_START BlockType=PLAY` (arena.power.log of `.hp-cache/arena-logs`, line 1136) | the card or hero the player aimed at, `-` for none or a card back. A `U` comes after the use's mana (`V L RESOURCES_USED`) and before its effects |
| Fatigue (Constructed) | `V L FATIGUE v`, `V O FATIGUE v` | `TAG_CHANGE Entity=<player> tag=FATIGUE value=1` in a `BLOCK_START BlockType=FATIGUE` (toki.power.log of `.hp-cache/ext-logs`, line 8642) | the damage of the player's last draw from an empty deck: each failed draw raises it by 1 |
| Secret lock (Constructed) | `SECRET_LOCKED` (2676) on `E` and `V` lines of a face-up card in `SECRET` | `TAG_CHANGE Entity=[... zone=SETASIDE ...] tag=SECRET_LOCKED value=0` (Hearthstone_2026_12_15_12_24_01/Power.log, line 5332) | 1: the client dims the glow of the secret's icon; the sheath is `EXHAUSTED` (next row) |
| Secret sheath (Constructed) | `EXHAUSTED` on `E` and `V` lines of a face-up secret (`SECRET` 1) in `SECRET` | `TAG_CHANGE Entity=[entityName=Judgment of Justice id=117 zone=HAND ...] tag=EXHAUSTED value=1` just after its `tag=ZONE value=SECRET` in the play's block, `value=0` at that turn's `MAIN_END` (176014_friendly_sideboard.power.log of `.hp-cache/ext-logs`, lines 7794 and 7999); a secret already in play gets 1 at its owner's `MAIN_READY` (34104_subspell.power.log, Dart Trap, line 11174) | 1: the client shows the secret sheathed, from its play or its owner's turn start to the end of that turn |
| Location cooldown (Constructed) | `LOCATION_ACTION_COOLDOWN` (2353) on `E` and `V` lines of a face-up `LOCATION` in `PLAY` | `TAG_CHANGE Entity=[... cardId=SC_000 ...] tag=LOCATION_ACTION_COOLDOWN value=1` (Firestone's `test-tools/top.log`, line 2293) | 1: the location waits for the next turn |
| Arena run score | summary `arena`: `winsBefore`, `lossesBefore`, `winsAfter`, `lossesAfter` | none: the history, runs split as My Stats splits them (`ArenaStats.Runs`) | the run's score before and after this game |
| Finishers (Battlegrounds) | summary `finisherId` (ours), `finishers` (`turn`, `id`; `turn` as on the `F` line) | `TAG_CHANGE Entity=94 tag=BATTLEGROUNDS_FAVORITE_FINISHER value=100` on our hero (Hearthstone_2026_12_20_18_16_01/Power.log, line 530); a combat copy of a hero gets its player's on creation (line 10830, value 86) and 0 after its strike | the strike that ends a combat: `finishers` holds the one of the hero that attacked after the fight, ours or the opponent's, per combat |
| Duos end | `R place` (the existing line) | `TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE` with our `PLAYER_LEADERBOARD_PLACE` set, in a log without `PLAYSTATE` lines (the anonymized Duos logs) | the result; it also closes the last combat (`f`) |
| Duos partner's hero | summary `partnerHeroCardId` | `tag=BACON_DUO_TEAMMATE_PLAYER_ID value=1` on our player (b253216_duos.power.log, line 13): the lobby slot of the partner's `L` row | the hero the leaderboard shows beside ours (the card id of that `L` row) |

The summary flag `"playDetails":true` says a Constructed file carries the first five (a reader of a file without it
shows plays without targets and no fatigue, lock, sheath or cooldown). Only what the player sees: an opponent's secret
is a card back and gets no `SECRET_LOCKED` or `EXHAUSTED`; a target that is a card back is `-`. A quest or another card
of the zone that is no secret gets no `EXHAUSTED`, though the log gives it one (the opponent's quest Bazaar Burglary,
arena.power.log of `.hp-cache/arena-logs`, line 6921). A target the log keeps from an earlier play of a card from hand
is not used (a hero power or location used on the same target again keeps its `CARD_TARGET`: the log does not write an
unchanged value).

Compatibility: the current web player (`packages/hpr/src`) keeps `V` lines of any tag, the `TAG=v` of any `E` line
and `P`/`U` targets, and passes summary fields it does not know; files written before 2026-12-21 read as before. The
import, Share and upload filter (`ReplayImport`) of this version accepts the new tags and keeps the new fields; an
older app's import refuses a file with them, as any line outside its grammar. The site's filter takes
the same tags and summary fields since 2026-12-22, so the upload (`ReplayUpload.Prepare`) sends them as recorded.

Not recorded: the bartender's look and the board skin were already there (`bartenderDbfId`, `bartenderCardId`,
`boardSkinId`, `boardSkins`, "Storage"). No saved log has a secret with `SECRET_LOCKED` 1 or a location; no game of
the saved logs has an immune minion (`IMMUNE` 1 only on heroes and a weapon). The anonymized Duos logs have no direct
hand transfer between partners, so they give no `M PASS` or `M RECEIVE`; the rule of "Storage" (format 5) stays.

### What the client draws

What the client draws beside the cards and the 3D player could not show. Recorded since 2026-12-22 with the same format
line; the summary flag `"clientFields":true`, in a file of either kind, says the events carry it. `ReplayRecorder.Client.cs`
(Constructed), `BattlegroundsReplayRecorder.Prices.cs` (Battlegrounds); tests: `ReplayClientFieldsTests`.

| Data | In the file | From the log | Absent in a file with the flag |
|---|---|---|---|
| Corpse counter (Constructed) | `V L CORPSES n`, `V O CORPSES n`: the corpses left to spend; `-1` when the counter goes away | the player's `CORPSES` less `CORPSES_SPENT_THIS_GAME` | the client shows no counter for this player |
| What triggered (Constructed) | `t n KEYWORD` where the block starts | `BLOCK_START BlockType=TRIGGER Entity=[... id=5 zone=PLAY cardId=CS2_097 ...] ... TriggerKeyword=TRIGGER_VISUAL` (arena.power.log of `.hp-cache/arena-logs`, line 3050) | no card in view triggered |
| Rope (Constructed) | `r elapsed limit` | `TAG_CHANGE Entity=2 tag=TIMEOUT value=45` (the same log, line 447) and the time of the lines since `MAIN_READY` | the rope did not burn, or the turn has no `TIMEOUT` |
| Tavern buttons (Battlegrounds) | `V L REFRESH_COST n`, `V L UPGRADE_COST n`, `V L FREEZE_COST n`; `-1`: no such button | `COST` of our buttons in play | does not happen once a tavern has opened |
| Tavern spell and our hero power (Battlegrounds) | `COST=n` as the last tag of the `E` line (0 is written too), then `V n COST m`; `-1`: the coin goes away | `COST` of the card | no coin on it |

- **Corpses.** The log gives `CORPSES` for both players of every class, so the tag is no sign of a counter. The client's
  rule (`CorpseCounter.ShouldShowCorpseCounter`): a side has one while a card of only the Death Knight class, or one with
  `CORPSE_SPENDER`, is its hero, hero power, weapon, on its board, among its open secrets or, on our side, in hand. The
  opponent's hand never counts here. Not covered: a Death Knight card among the options of an open choice, and an
  enchantment on the player with `CORPSE_SPENDER`.
- **Triggers.** Only the keywords the client plays an effect for (`TriggerSpellController.GetActorTriggerSpellType`), a
  deathrattle and a secret; a block without one shows nothing on the card and is not written. An enchantment's trigger is
  written for the card it is on. A card back has no `t`: an opponent's secret gets it only once the block reveals the
  secret, under the id it is revealed with; a card in the opponent's hand or a deck never does. The import and Share
  filter drops a `t` of a card back. Battlegrounds has `M TRIGGER n` for the same, at the top level only: a trigger inside
  another card's block is not written.
- **Rope.** It lights 20 seconds before the limit (`m_RopeCapSeconds` of the client's `TurnTimer` prefab, 37.2.2). The
  first `r` of a turn is the second it lit, then one comes with the time of each step taken under it and one at the
  turn's end. The client gets the rope from the server (`TurnTimerUpdate`), which the log does not hold: the moment is
  worked out from the limit and was not compared with a recording of the screen. A longer `TIMEOUT` within the turn (an
  away player's 10 seconds end at the first move) writes an `r` with the new limit, and `limit - elapsed > 20` puts the
  rope out. The app's own turn timer still warns at 15 seconds (`TurnClockView.RopeSeconds`).
- **Prices.** The freeze button has no `COST` in the log: 0. The buttons leave for a combat and keep their last price
  in the file. A passive hero power (`HIDE_COST`) and a price that is not gold (`CARD_ALTERNATE_COST` 5,
  `BACON_COSTS_HEALTH_TO_BUY`) have no coin and are not written.

Not recorded, because the log does not say it or it was not established: the price of a minion (usually 3; what the
effects make of it is not read), a price in health, and the **partner's pings in Duos**: four Duos logs and the six
sessions kept in `D:\Hearthstone\Logs` have no line of one in Power.log.

Size over 21 games (gzip): +0.9 % in all; Battlegrounds +0.1 to +1.2 %, Constructed +1.2 to +2.7 %. No kept log has a
Death Knight who gains corpses; by an estimate of 44 changes a game the counter adds 2.1 to 2.6 % more.

Compatibility: files written before read as before. The match page and older web players skip the lines and tags. The
import and Share filter of this version accepts them; an older app's import refuses a file with them. The site's filter
takes them since 2026-12-22, so the upload sends them as recorded ([web-replays.md](web-replays.md)).

## Model (`Core/Replay`)

- `ReplayRecorder : IPowerListener` - the projection above; `Text(header)` gives the file text. A Battlegrounds game
  goes to `BattlegroundsReplayRecorder` (`Battlegrounds.Text(header, data)`).
- `ReplaySummary` - the header's game summary (format 4), built by `ReplayCapture` from the history row and the end of
  the recording.
- `BattlegroundsMatchReplay` - folds Battlegrounds events into `BgReplayFrame`s: the hero choice, each tavern action,
  each combat step, the end of each combat (`Result`, damage) and of the game (`Place`), with every card shown, gold,
  tier and the leaderboard. A step's `Seconds` is that of the `T` or `F` line it follows (0 before the first).
- `tests/Hearthpulse.Tests/Fixtures/Replay/Golden/*.frames.json` - the web player's parity contract: for each golden
  Battlegrounds game (`battlegrounds-5th`, `duos-partner`, `battlegrounds-steps` with every kind of step),
  `BgFramesGoldenTests` folds `<name>.web.hpr` (its golden `.hpr` with `@STARTED@` as `2026-11-05T12:30:00Z`) with
  `BattlegroundsMatchReplay.Parse` and compares its frames as JSON (camelCase, enums by name, nulls left out) byte for
  byte; the player's TypeScript parser must give the same frames. A change to what the frames hold changes that
  contract: `HEARTHPULSE_GOLDEN_UPDATE=1` rewrites both files with the `.hpr`, and the player's copy
  (`Prometeusz/packages/hpr/test/fixtures/`, the Hearthpulse commit in its `README.md`) is updated with it.
- `ReplayStore` - path, save (gzip, atomic), load, delete, trim.
- `ReplayCapture` - saves a finished game's replay and puts its name on the history row.
- `MatchReplay.Parse(text)` - folds events into `ReplayFrame`s (one per step: game start, mulligan, turn start, play,
  hero power, location use, attack, choice, end) with both sides' hero, hero power, weapon, board, hand (face up or
  card back), secrets, deck count, mana; `ReplayTurn`s group the steps of a game turn. With the post-game part a card
  back carries `ReplayCard.Reveal`; `Reveals` and `OpponentMulligan` list what came to light.
- `MatchPage` - what the page shows (header, steps from either side, turn chips, actions, decks, rounds, lobby), in
  the interface language (`Strings/*/match.json`); the open page is built again when the language changes.
  `MatchPage.Battlegrounds.cs`: `HasBattlegroundsSteps`, `BattlegroundsStep(frame)` (`MatchBgStepView`, contract in
  `MatchPlayerContract.cs`), the marks and spans of the timeline (texts `Strings/*/bgreplay.json`); `FrameCount`
  counts Battlegrounds steps too. The last step of each combat carries `ResultKey`.
- `MatchAnalysis` - see below.
- Memory: only the open match is kept (`MatchViewModel.Clear` on Back, on leaving History, before another game).

## Screens (WPF + Avalonia)

History row (or a recent game on the Overview) -> match page (replaces the History list, "History" goes back):

The layout, its sizes and what it costs: [home-table.md](home-table.md#match). What each part does:

1. The head (`MatchHead`): Back, the place or "Win" / "Loss", the hero or both classes (a game recorded with only the
   classes shows their default heroes), the mode (Underground Arena by its name) and the format where the player picked
   one (Ranked, Casual, Friendly), when, turns, how long; under it names and ranks. Then the star (the same state as on
   the game's History card), "Share" and "Watch in 3D".
   "Share" is a menu: a picture of the board, the deck code, the step as a PNG, the replay's file, and "View in
   browser" ([web-replays.md](web-replays.md); not for an imported game). What the game has no data for is off, and its
   tooltip says why. A status line or the site's question shows under the head.
   The step as a PNG (plan R4, `MatchPlayer.Export.cs` and `MatchView.Export.cs` in each UI): the playback stops, a
   save dialog (Pictures, "Hearthpulse Step 34 · turn 7.png") takes the step's table as the page shows it, on the
   page's colour, at twice its size (at most 4096 px a side), whole even when scrolled partly out of view; the status
   line says "Saved: <file>" or that it failed. The table holds no names, BattleTags or ranks, and only what the page
   may show after the game, so the picture carries no more than the Share copy. No video or GIF (estimate in the R4
   task card).
   "Watch in 3D" (a Constructed game or a Battlegrounds game with a format 4+ file, its file in Recent or Saved, in an
   app built with the player): the game on the Hearthstone board, from the step on screen; "Table of steps"
   takes its place. See [replay-3d.md](replay-3d.md).
2. Tabs: **Replay** | **Decks** | **Analysis** (Battlegrounds: **Rounds** | **Lobby**).
3. Replay (Constructed, and Battlegrounds games with a format 4 file, where it opens first): the
   table first, under it the ribbon of turns (`MatchRibbon`; a press goes to the turn's first step), then the player:
   the whole-game timeline (`MatchPage.Timeline`: mulligan and turns, or tavern and combats coloured by the combat's
   result; event ticks from `MatchPage.Marks`, merged into at most 300 on long games; position by step, not time;
   click a tick or stretch, or drag to scrub; `MatchTimeline` panel in each UI) over the bar: turn / event / step
   back and forward around play-pause, speed x1/x2/x4 (a step a second / speed, pauses on the last step, stops on
   another tab, another game or Back), the position, "?" with the legend and keys. Keys on the tab (caught before the
   focused control): Space play/pause, ←/→ event (`EventFrom`; turn starts, combat deaths and triggers are steps
   only), Ctrl+←/→ turn (`TurnFrom`: the next stretch that is not a combat), Enter/Backspace step, +/− speed, Esc back,
   G the "Turn" list, M the mulligan, B a bookmark on the step, Shift+B the "Bookmarks" menu, [ / ] the bookmark
   before / after (letters by their
   physical place, so the Russian layout works the same; none of them while the "Turn" list is open).
   Over the timeline a navigation row (plan R1, `MatchPlayer.Navigation.cs`): "Turn" - the timeline's stretches one
   to one (Constructed: the mulligan, then each turn, ours and theirs; Battlegrounds: the hero choice, each tavern and
   combat, the end), each with a marker in its stretch's colour; choosing one goes to its first step, the mulligan to
   its choice step (where the offer shows); the entry on screen follows the steps (not while the list is open). On the
   right the bookmark toggle, ‹ / › and "Bookmarks N ▾" (a menu in step order: "Step 34 · turn 7"). Bookmarks are
   kept in the local history (`HistoryStore.Bookmarks`, table `replay_bookmarks`) by the replay file's name, so a
   starred copy in Saved shares them; they never leave the PC (not in Share, not uploaded). Each keeps its step, the
   replay's step count and its place in the game (`ReplayBookmark`: its timeline stretch and the step in it): a file
   written again with other steps (a newer recorder, a reconnect, an import) moves it to that place, or drops it when
   the place is gone. They are read and written off the UI thread, and go with the replay's last file (the last copy
   unstarred, an import deleted; files gone otherwise are tidied when the library loads). Each shows as a bookmark
   glyph in its own row under the timeline's stretches (the timeline is 52 high with or without them; the marks change
   only when a bookmark does); a click there goes to the nearest one. A bookmark that cannot be written is taken back
   and the header says so.
   Avalonia compact: "Turn" over the bookmarks, which drop their word.
   Battlegrounds: the step's table from `MatchBgStepView` (Bob's offer or the combat opponent on top, ours at the
   bottom, the step bar, choices, hand; the lobby in a row over it, the tavern's or combat's events under the player or
   beside the table); a format 3
   file keeps Rounds / Lobby with a note. Every Battlegrounds minion on the table (ours, Bob's offer with its tier
   shield, the combat opponent's, the Duos partner's) and on the Rounds tab is the token the game draws
   (`MinionToken` on `MinionFace`, [bg-minion-token.md](bg-minion-token.md)): 96 high in a 72 x 96 cell on the table,
   76 in a 56 x 76 cell on Rounds (seven fit half a round's width at the default window); a spell in Bob's offer keeps
   its round portrait, its tier on the token's shield. A cell is named by its tooltip for a screen reader. The step's state is a halo under the token and a badge on its corner (frozen `Info` + snowflake, the step's
   actor `AccentSoft`/`AccentLine`, the defender `Negative` + shield, the attacker `Accent` + sword); one dying fades to
   0.4 under a skull that stays opaque; damaged health is the token's red number. The full Battlegrounds card rises out
   of the token on hover (`CardPreview.Rise`). A step changes the face of the same item, the token draws it again in
   place. Each recorded combat links to its first replay step, even for an imported game or a Duos game with no
   forecast. The return link opens the round shown on the table or the 3D board. A round without recorded combat
   has no jump target. A round of a History game whose fight this machine kept (`<data>/combat-captures`, read with the page
   off the UI thread; `MatchFights`, `RoundFightViewModel`) has a fight block over its boards: the forecast the app
   showed (win/tie/loss, lethal both ways) beside the real result and damage, "Forecast right"/"Forecast missed" in
   `Positive`/`Negative`, "Not simulated: N effects" with each card, side and reason in its tooltip; "Recompute" runs
   the fight with today's simulator on a pool thread (the button turns into "Cancel"; a new game or closing the page
   cancels it) and shows today's odds under the saved ones; "Step by step" replays it once with the log's choices
   (`FightReplay`) and lists the log's attacks, the first one the simulator made otherwise highlighted in
   `NegativeSoft` with what differed. Nothing of it is sent. Constructed: "My side / Opponent's side" (which side is at the bottom), both
   heroes, boards, hands, secrets, mana, and the game's event feed. Hands, boards and choices are full card
   renders from Manacost in Russian and HearthstoneJSON in other card locales through `CardArt.Card`
   (disk cache per locale, decoded at 256 px, memory cache bounded in bytes); the current attack and health sit over
   the printed ones; a card back is drawn in the theme. A step with a choice shows its row: the Discover options with
   the picked one framed, or at the mulligan both players' cards kept and replaced. Hover shows the full card.
   The Constructed table (plan R2, `MatchStepView.ActorRef` / `TargetRef` / `IsAttack`, `MatchCardView.Acting` /
   `Targeted` / `Change` / `Dying`, `MatchSideView.Hero*` / `HealthChange` / counts):
   - **Marks.** The step's actor (the attacker, the card played; a spell's is its side's hero, a hero power's its chip)
     glows in a frame of whose step it is (`Accent` yours, `Accent2` theirs), with a sword badge when it attacks; an
     attack's target is framed in `Negative` with a target badge; a play's target (spell, hero power, battlecry, Secret)
     has a dashed frame and an auto-fix badge in the step's colour. Heroes take a ring and the same badges, chips (hero
     power, weapon, Secret) a ring only. Colour says whose step, the shape what kind (not colour alone: Ember, Frost).
   - **Arrow.** `MatchArrowLayer` (one per UI) lies over the table, never takes the mouse, finds the two ends by their
     replay ids (`MatchArrowLayer.Ref` on minions, hero portraits and chips; the step bar is `Middle`) and draws after
     every layout that moves them. Geometry once in `Presentation/Main/Match/MatchArrowLayout.cs`: straight between the
     sides, bent towards the step bar on one side; an attack solid with a filled head, a play dashed with a chevron, a
     shade (`OverlayBadgeShade`) under both. No arrow when an end is not on the table or actor and target are one.
   - **Badges.** The health a minion or hero gained or lost on the step ("−3" / "+2"; a hero's with its armor, one
     number) sits over its art or by its portrait, in `Positive` / `Negative`; its tooltip names it. A minion that died
     on the step (the step's deaths, `ReplayDeath.Ref`: from play to the graveyard) stays where it stood for that step,
     faded under a skull, with its badge and marks (an exchange keeps its arrow); it is gone from the next step. One
     that left otherwise (back to the hand, shuffled into the deck, transformed, taken by the other side) is no ghost.
   - **Counters.** Under each side's name and mana (the mana wraps under the name when narrow): cards in deck, in hand
     and Secrets in play (the Secrets at zero too), each with a "9 cards in hand" tooltip; the opponent's hand is card
     backs and its Secrets "?" as before. Avalonia compact: the name and counters go under the portrait.
   - **Event feed** (in place of "This turn"; Battlegrounds keeps its own list): every action of the game
     (`MatchPage.Feed`) under each turn's header ("Turn 7 · You · 1:20", a marker in the turn's colour; the turn on
     screen in the text colour), the same texts as the turn's actions, the step's row marked and a key card's starred.
     Built once per game (`MatchViewModel.FeedRows`), each step only moves the marks in place. Only the rows near the
     feed's view are built (a whole game is 100-300 rows), so a screen reader sees those rows, not the whole game. A row
     goes to its step, a
     header to its turn's first step; neither takes the focus. The feed lies under the player, or beside the table from
     1240 of the page's width, and scrolls on its own to keep the step's row in view (out of sight: a third of the way down; near
     an edge: just 40 off it; a turn's first action brings its header; `MatchFeedLayout`). Avalonia compact: under the
     table, 360 at most. It shows later steps too: this is the finished game's review, under the same reveal rule.
4. Decks: deck-tracker tiles (cost, tile art, copies, as the overlay's deck) with a hover preview. Our list (deck code,
   else the cards we drew) with drawn/played marks; "Opponent's cards": every card the log revealed, with counts, how
   and the first turn (created cards last); its archetype guess; "Likely deck": the most played meta list of its
   archetype (the clear call, else the closest by shown core cards), marked as a guess, the shown cards highlighted.
5. Analysis: tiles, health and board charts, mana bars, key cards, mulligan vs the meta, meta standing, turn table.

## Analysis heuristics (`MatchAnalysis`)

- Health and board: at the last step of each game turn, hero health + armor and the attack + health of each side's
  minions.
- Mana: on each completed own turn, (RESOURCES_USED - OVERLOAD_LOCKED) / (RESOURCES + TEMP_RESOURCES -
  OVERLOAD_LOCKED); the turn the game ended in is left out.
- Cards that decided the game: per play, hero power, location use or attack, the acting side's board gain minus the
  other side's, plus face damage (+100 for lethal); a card's best action counts, top three per player.
- Mulligan: offered cards kept or replaced, against the keep rate and in-hand win rate of the deck's meta archetype
  (`ConstructedMeta.Match` on the deck code); a choice "agrees" when it follows a majority above 60% / below 40%.
- Meta: both archetypes' win rates, first/coin win rate of ours, which deck was stronger on paper.

## Stages

1. Recording and storage (recorder, store, history column, live + backfill wiring, limits). Done.
2. Replay model + tests (synthetic hidden-info cases, real logs in `D:\Hearthstone\Logs`). Done.
3. UI in both apps + render scenes (`main-match*`, Avalonia also `main-match-compact`). Done.
4. Analysis. Done.
5. Review fixes: deck as a count (format 2), reconnect files, local player checks, interface languages. Done.
6. Post-game reveals (format 3), full card renders, deck tiles, choice rows, likely deck. Done.
7. Format 4: Battlegrounds step by step, the header's summary (TASK-2026-10-29-replay-v2, P1). Done; the player bar,
   timeline and BG table (P2) and the library (P3) build on it.

Ideas checked (only ideas, no code taken): python-hearthstone / python-hslog (MIT) - first card id of an entity kept
as `initial_card_id`, `TRANSFORMED_FROM_CARD`; HSReplay's Joust viewer (AGPL, ideas only)
 - an entity id to card id map
built from the whole game and applied to earlier turns; Manacost and HearthstoneJSON - card renders; RTantrumR/HS_ReplayWatcher
(Apache-2.0, ideas only, no code: its code was not read) - a Battlegrounds replay by shop action and combat block,
playback speeds, a library of replays.


Known limits: Battlegrounds games saved before format 4 keep rounds, not a step-by-step replay; the opponent's rank
shows only when the client's memory was read during the game (live, not log imports); a reconnect's replay starts at
the reconnect; games played before this feature have no replay. Battlegrounds: the combat is the server's (GameState
lines, the whole fight within a second), not the client's animation; a comparison on four anonymized Duos logs
covered 43 combats and 2,107 steps (run `replaycheck --partial 1` on logs with the result stripped).
All 39 closed combats matched the observed result and damage, including 11 wins on the partner's final hit.
Their last combat was left open before 2026-12-21 (no final play state); now the game's end closes it ("Data for the
3D player"). The logs identify the
fighter and omit direct hand transfers. Controller changes are tested on synthetic lines. The result and damage come
from the hero attack after the fight (none: a tie, unless our hero lost health otherwise); a recording that starts
during a combat would hide an opponent's minion frozen at that moment (it is taken for Bob's frozen offer).
The Rounds tab, History and My Stats take a combat's result and damage from the same hero attack: against the ghost of
an eliminated player the damage to its combat copy counts (owner, 2026-10-29), and a fight conceded before any hero
attack has no result (no `f` line).
A Battlegrounds choice the timer made for the player (a hero, a Discover, a trinket) without a
`DebugPrintEntitiesChosen` line in the log is not recorded: the step shows the offer without the pick.
