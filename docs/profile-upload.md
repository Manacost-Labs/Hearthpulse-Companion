# Games to the hearthpulse.net profile ("My statistics")

The app sends finished games to the player's profile on hearthpulse.net, where `/profile/` shows Battlegrounds,
Standard, Wild and Arena statistics built from them. Code: `src/Hearthpulse.Core/Accounts/ProfileEvents.cs` (mapping),
`ProfileEvents.Lists.cs` (the card lists), `ProfileEventSchema.cs` (the site's check, ported), `ProfileUploadQueue.cs`
(queue), `ProfileUploader.cs` and `ProfileUploader.Send.cs` (sending and the answers), `ProfileUploadClient.cs` (HTTP,
reads `Retry-After`), `ProfileGameSync.cs` (one game's state for its marker), `HistoryStore.PageForUpload`
(backfill reads). Tests: `tests/Hearthpulse.Tests/ProfileEventsContractTests.cs` (contract, fixture
`Fixtures/ProfileUpload/`), `ProfileEventsCardListsTests.cs` (the card lists), `ProfileUploadTests.cs`,
`ProfileUploadTests.Reliability.cs` and `ProfileUploadTests.CardLists.cs` (a fake `HttpMessageHandler`, no network).

Site contract (HeartPulse repo, branch `claude/profile-game-stats-e88af0`, commit 0ac2bcf; checked again at 679f078e,
2026-12, where the schema files are unchanged): `docs/specs/player-game-stats.md`, `docs/specs/tracker-ingestion.md`,
strict check `server/modules/playerGames/schema/gameSchema.ts` and `fields.ts`, the card lists it keeps
`schema/v1Lists.ts`, the list limits `server/modules/trackerIngestion/model.ts` (`listLimits`), the route
`trackerIngestion/routes.ts` and `server/app/registerTrackerIngestion.ts` (rate limit), the body parser
`server/jsonBody.ts`.

## When games are sent

- **On by default, opt-out (owner, 2026-12-17).** `AppSettings.UploadGamesToProfile` is on by default: every
  signed-in player sends, with no question first. The opt-in of the legal review L-M1 (a card "Send games to your
  profile?" after the first sign-in, "Send games" / "Not now", `ProfileUploadAsked`) was removed by the owner's
  decision; only the switch turns sending off. Nothing is sent without a signed-in account.
- **Migration** (`AppSettings.MigrateProfileUpload`, once per settings file, `ProfileUploadConsentVersion` → 2):
  - a file from before the opt-in (version 0; the switch was on by default there): off means the player turned it off
    in Settings and it stays off; on stays on;
  - a file of the opt-in beta (version 1; off by default, the card asked): off turns on, whether the card was never
    answered or answered "Not now". A beta tester who turned the switch off by hand looks the same in the file (both
    only set `ProfileUploadAsked`) and turns on too;
  - a new install starts at version 2, on.
  The branches that change or keep off log one `settings:` line.
- The switch "Send games to my profile" (Settings → Hearthpulse account, both apps) turns it off or on again. Under
  it: one grey line on what goes and what never does (`Upload.Summary`: "Each finished game goes to your profile:
  mode, result, heroes, decks and the cards played face up. Never your BattleTag, your opponent's name or anything
  hidden in the game."), no question and no buttons; the switch's tooltip holds the full list (`Upload.What`; every
  text of the feature is in `Localization/Strings/{en,ru}/upload.json`), links "Privacy policy" (`{site}/privacy/`) and
  "See, download or delete your data on the site" (`{profile}#account-tracker-data`, the account page's «Данные
  приложения»: export and deletion of everything the tracker stored), the "Send past games" button and the queue
  status.
- Only while signed in and switched on: a game that ends otherwise is not queued, and switching off drops what was
  waiting (and a backfill under way). While games wait, the switch asks first ("3 games haven't been sent yet. If you
  turn sending off, they won't reach your profile." — "Turn off" / "Keep it on").
- **Status texts in the account center** (Settings → Account → "Games in your profile", `account.json` strings,
  `Account.Center.*`), both apps, en and ru:
  - "12 games sent · last sent 5 min ago · 3 in queue" / «Отправлено 12 игр · последняя отправка 5 мин назад · в
    очереди 3» (or "No games sent yet."; the age reads "just now", "N min ago", "N h ago" or the day);
  - "Sending is paused: <reason>. Next try at 14:20." with the reason from the journal's code (can't reach the site /
    the site is answering with errors / too many requests in a row / the site did not take the request);
  - an error line with a sync-alert icon: sending stopped (a permanent 4xx, with its code), games kept aside by the
    site (parked, with the last code), games the full queue pushed out (overflow). Beside it **"Retry"**
    (`ProfileUploader.RetryNow`, shown while `CanRetry`): ends a stop or the backoff (a `Retry-After` the site named
    still holds) and queues the parked games again;
  - "Refused by the site: 2 · stored without statistics: 1";
  - under "Send past games", the backfill's progress: "Past games: 400 of 1 250" (`HistoryStore.UploadProgress`).
  The counts and the pause live in `AccountActivity` (`account-activity.json`), so they survive a restart;
  `ProfileUploader.RetryAt` is the next try.
- **Per-game marker** (`ProfileMarker`, from `ProfileUploader.SyncOf`): an account glyph on each History card (beside
  the result) and in the match page's header, with a tooltip: sent (Positive), sent without statistics (InfoCaution,
  with the code), waiting (Muted), waiting while paused or stopped (InfoCaution), kept aside by the site (InfoCaution,
  with the code), refused (Negative, with the code), not sent and why (imported, abandoned, private lobby, format,
  mode, unknown result or class, a field the site would not read), not sent yet (a backfill sends it). While signed out
  or switched off only sent and refused games keep a marker. The state comes from the queue (`StateOf`: waiting,
  parked, the settled outcome from `profile-upload.json.settled`) of the signed-in account only.
- Each request is bound to the account and sign-in generation that started the send pass. The token, account and
  switch are checked again before every batch and individual retry, and after each response. A new sign-in (even to
  the same account) or an off/on toggle ends the old pass; a request already sent cannot be recalled.
- "Send past games" (only when switched on) starts a backfill: the history is read 1 000 rows at a time
  (`PageForUpload`, by row id, with the card columns `mulligan`, `opponent_cards` and `opponent_archetype`, not the
  draws and plays) whenever fewer than 1 000 events wait,
  so the queue never holds the whole history. Its cursor (the last row queued) is saved with the queue and survives a
  restart; Arena runs are built from all Arena games on the first page. Games the site already settled are skipped.
- Each game is sent once, after it ends. The site keeps the first copy of an id forever, so:
  - every event passes `ProfileEventSchema` (the site's checks: fields, ranges, free text, `occurredAt` from 2014 to a
    day ahead, 32 KiB) before it is queued; one that fails is logged (`not sent, the site would not read its <field>`)
    and not sent, so a fixed mapping can still send it later under the same id;
  - a Battlegrounds game with a rating at its start and none after waits until 130 s after its end (`ended_at`, so the
    wait survives a restart; the session reads the rating for 120 s), then goes with or without it.

## Request

`POST {site}/api/v1/tracker/events/batch`, `Authorization: Bearer <access token>` from `AccountService`
(scope `tracker.write`), JSON `{"events": [...]}`. Each event: `eventId`, `type`, `schemaVersion: 2`, `occurredAt`
(UTC, `yyyy-MM-ddTHH:mm:ssZ`), `payload`.

- **Batches**: at most 50 events and 1 MiB of JSON per call (the site allows 5 MiB per request, 32 KiB per game event).
- **eventId**: UUID version 5 (SHA-1, fixed namespace) of the game's start second and game type taken from the history
  key, without the BattleTag. The same game always gets the same id, on any install, so a repeated send or a backfill
  after a reinstall is only acknowledged by the site. `arena_run`: UUID v5 of `runId` + number of games in the run (a
  new score is a new record; the site shows the newest one).
- **Answers**:
  - 202 `{accepted, rejected, warnings?}`: both lists are settled and leave the queue; every rejected event
    (`INVALID_EVENT`, `EVENT_LIMIT_EXCEEDED`, `QUOTA_EXCEEDED` past 100 000 events per account) is logged to
    `hearthpulse.log` (`profile upload: <type> <eventId> rejected: <code> (<field>)`) and never retried. An event in
    `warnings` (`INVALID_STATISTICS`: stored, but the statistics skip it) is logged as `stored without statistics` -
    a mapping bug to fix here; resending the same id changes nothing on the site. The status line counts both since
    the app started ("2 games sent without statistics, 1 game refused by the site; see hearthpulse.log"); the account
    center keeps them for good (`AccountActivity`, see below).
    An event absent from both lists stays queued, including during individual retries; a response naming none of
    the sent events triggers the normal retry delay.
  - 413 (too large): the batch is split in halves, recursively; 400 (bad envelope) and 422: sent again one event at a
    time. An event refused alone is **parked** (`parked` in the queue file, code `TOO_LARGE` or the site's code, at
    most 1 000, logged) instead of dropped: "Retry" queues it again under the same id.
  - 401: the uploader asks the account's `IAccessTokenProvider.ForceRefreshAsync(rejected)` once (at most every
    5 min). The refresh is single-flight: if one is already under way (another caller, a token near its expiry), the
    uploader waits for it instead of starting a second. The same batch then goes again once with the token it returns;
    still 401: the backoff below; no token back (the sign-in ended): `NO_TOKEN` backoff. The uploader never stores or
    refreshes tokens itself, and events are never dropped for a 401.
  - no connection, 408, 425, 429, 5xx, or a 2xx without the answer object (captive portal): the events stay and
    sending pauses 30 s, 60 s, 120 s ... up to 30 min, each up to 20 % longer at random (jitter), and never shorter
    than the answer's `Retry-After` (seconds or a date; capped at 6 h). A new game, sign-in or the switch tries again
    at once, but not before a `Retry-After`.
  - any other 4xx for the whole batch (403, 404, 410...): sending **stops** (`ProfileUploader.Halted`, the code in the
    journal); everything stays queued, new games too, until "Retry", another sign-in or a restart.
  - What the site really answers is under "Server behaviour (verified)" below; the handling above also covers answers
    this route does not give today (422, 404, 410, 503), so a proxy or a later site version cannot lose games.
- **Queue**: `profile-upload.json` in the data folder (waiting events, backfill cursor, owner), indexed by event id in
  memory and written atomically in batches: after a game is queued, after a backfill page, at the end of each send
  pass, and at once for a change of account or the switch turned off. Settled ids are appended to
  `profile-upload.json.settled` as they come (`id`, or `id<TAB>R:CODE` refused / `id<TAB>W:CODE` stored without
  statistics; at most 50 000 kept, rewritten past that). At most 5 000 waiting events: the oldest are dropped, logged
  and counted (`dropped` in the file) so the account center warns; "Send past games" sends them again from the history
  and clears the count. Writes go to `profile-upload.json.<guid>.tmp` then replace the file. On start: leftover temp
  files are removed, a torn settled line is skipped, a waiting event already settled (a crash between the two writes)
  leaves the queue, and an unreadable file is kept as `profile-upload.json.corrupt` (the queue starts empty; a backfill
  finds the games again). An entry replaced while it was being sent stays and is
  logged (the site keeps the copy it got first). Everything belongs to one site account (`owner` = user id from `/me`);
  when another account signs in it starts empty, so one player's games never reach another profile.

## Mapping from `GameRecord` (history.db `games`)

Common to all games:

| Payload | From | Notes |
|---|---|---|
| `occurredAt` | `started_at` | UTC; `arena_run`: the run's last game end |
| `durationSeconds` | `ended_at - started_at` | clamped to 0-14 400 |
| `turns` | `turns` | left out outside 0-200 |
| `result` | `result` | `Win/Loss/Tie` → `win/loss/tie`; Constructed and Arena games with `Unknown` are not sent; not sent for Battlegrounds (the site derives it from the place) |

Not sent at all: games dated before 2014-01-01 (a broken clock; the site ignores them), `Abandoned` games, Brawl, Practice, Friendly, Mercenaries, Other, and Constructed formats other than
`FT_STANDARD`/`FT_WILD` (Classic, Twist). Battlegrounds games outside public matchmaking (a friendly lobby, a game
against the AI: every `game_type` with `BATTLEGROUNDS` but `GT_BATTLEGROUNDS`, `GT_BATTLEGROUNDS_DUO` and
`GT_BATTLEGROUNDS_DUOS`, `GameRecords.IsPrivateBattlegrounds`) stay in History and My Stats only (owner, 2026-11-26),
and so do games brought over from HDT or Firestone (`docs/migration.md`).

### `battlegrounds_match` (modes Battlegrounds, Duos)

| Payload | From | Notes |
|---|---|---|
| `heroCardId` | `hero` | skin → base hero (`CardDb.BaseHeroId`); game skipped without a valid id |
| `placement` | `placement` | 1-8 (Duos 1-4), game skipped otherwise |
| `duos` | `mode == "Duos"` | |
| `ratingBefore`, `ratingAfter` | `rating_before`, `rating_after` | null outside 0-30 000 |
| `anomalyCardId` | `anomaly` | |
| `races` | `races` (`"BEAST,DEMON,..."`) | up to 6 distinct uppercase lobby tribes, including `ABERRATION` since site commit `a8a3c8dc`. Unknown tribes are omitted. Event IDs and settled uploads stay unchanged |
| `tavernTier` | `tavern_tier` | left out outside 1-7 |
| `finalBoard.minions` | `final_board` `[{id, atk, hp, gold}]` | `{cardId, attack, health, golden}`, first 7, stats clamped to 0-100 000 |
| `combats` | `combat_results` `[{turn, result, opponent, taken, dealt}]` | `{turn, result, damageDealt, damageTaken, opponentHeroCardId}`, turns 1-60, damage clamped to 0-200, at most 60 |
| `heroOptions` | `offered_heroes` (comma list) | base heroes, the pick always included; rerolls append to the list, so more than 4 keep the last three plus the pick |
| `offers` | the live game's `BgGameDetails.Choices` (`GameOutcome.Details`) | `[{turn, kind, offered, picked}]`: every pick the player was offered after the hero (Discover, triple rewards, trinkets, quests and their rewards, other choices), `kind` `discover`/`trinket`/`quest`/`reward`, the tracker's unclassed `choice` → `other`; `offered` the card ids shown to the player, `picked` the first card taken or null (the game ended first). An offer with a turn outside 0-60, more than 8 cards or an id the site would not read is left out; at most 80; dropped whole when the game would pass 32 KiB with them. The card that caused the pick is not sent |

`offers` exist only for a game the app watched live: the history row has no picks, so a backfill or a game recovered
from the log after a restart goes without them (the site keeps the first copy of an id, so a game sent without them
never gets them).

### `constructed_match` (modes Ranked, Casual)

| Payload | From | Notes |
|---|---|---|
| `format` | `format` | `FT_STANDARD` → `standard`, `FT_WILD` → `wild` |
| `ranked` | `mode == "Ranked"` | |
| `playerClass`, `opponentClass` | `player_class`, `opponent_class` | one of the 11 classes, game skipped otherwise |
| `heroCardId`, `opponentHeroCardId` | `hero`, `opponent_hero` | the opponent's hero is on the board for everyone |
| `deckCode` | `deck_code` | only if it matches `^[A-Za-z0-9+/=_-]{4,256}$` |
| `deckName` | `deck_name` | control and bidi characters removed, trimmed, at most 80 characters; left out (the game still goes) when the raw or the cleaned text holds something shaped like a BattleTag (`#` + 3-6 digits), which the site refuses |
| `archetype` | `deck_archetype` | the archetype the own deck matched in the community stats of the game's format when the game was saved (`ConstructedStats.ArchetypeOf`, a deck of the game's class only), as its English HSGuru name (`MetaArchetype.Key`, the name the site compares every player's games by), never the interface-language name; same text rules as `deckName` |
| `opponentArchetype` | `opponent_archetype` | only a clear call from the opponent's played cards (`ArchetypeGuess`), as its English HSGuru name like `archetype`; a game saved before 2026-11-30 under Russian community stats holds the Russian label and sends the name it stands for (`ArchetypeNames.KeyOf`), none when it stands for several or none; only the site's and the built-in labels are read, so a label the downloaded dictionary `api.decks.hs-manacost.ru` gave an archetype of a past meta, the same as a listed archetype's, sends the listed one (as `oarch`, docs/game-stats.md); same text rules as `deckName` |
| `wentFirst` | `went_first` | `false` = the coin, null when unknown |
| `rankBefore` | `rank_star_level`, `rank_legend`, else `rank` text | Ranked only: `{starLevel}` (Legend: 51 + `legendRank`). Games saved before the numbers were (only the text "Gold 5", "Legend 1,204") and Legend games saved with the Legend rank only go with it too (`ConstructedStats.RankOf`, as My Stats reads them; added 2026-12) |
| `playerMulligan` | `mulligan` `{offered, replaced, received}` | `{initial, kept, replaced, after}`: the deck cards offered (not the coin), the ones that stayed (`MulliganFacts.Kept`, copies counted), the ones sent back, and the hand after it (kept + received). Only when the mulligan was seen (a game picked up mid-way has none); left out whole when a stage holds more than 10 cards or an id the site would not read |
| `opponentDeck` | `opponent_cards` `[{id, turn}]` | `{observedCards}`: the opponent's starting-deck cards they played face up, in play order with copies, the first 64; ids the site would not read are left out. The column never holds a card the opponent did not show (created, stolen and unplayed cards are not in it) |

`archetype` is left out when the game had no deck, no community stats of its format were loaded, or the deck matched
no archetype. Games saved before `deck_archetype` existed (2026-11-26) have none, and games the site already has never
get one: it keeps the first copy of an event.

Not sent: `rankBefore.stars` and `rankAfter` (see "Left for later" below), the Constructed MMR (the site has no field
for it, see "Server needs"). The own draws and plays (`cards_drawn`, `cards_played`) stay on this PC: the site has no
field for them.

### `arena_match` and `arena_run` (mode Arena)

Runs are split as My Stats splits them (`ArenaStats.Runs`: by Decks.log deck id, else same class until the win or loss
limit), from the app's own games only: games brought over from HDT or Firestone are left out before the split, so a
run begun there starts on the site with its first game recorded by Hearthpulse (`docs/migration.md`). When an Arena
game ends, its `arena_match` and the run's new `arena_run` go together.

| Payload | From | Notes |
|---|---|---|
| `runId` | first game of the run | `arena-<start UTC yyyyMMddTHHmmssZ>`, stable while games are added |
| `gameNumber` | place in the run | 1-20 |
| `winsBefore`, `lossesBefore` | earlier games of the run | |
| `underground` | `game_type` contains `UNDERGROUND` | |
| `playerClass`, `opponentClass`, `wentFirst`, `deckCode` | as in Constructed | |
| `arena_run.wins`, `losses`, `complete` | the run's games | `complete` = the win or loss limit |
| `arena_run.finalDeckCardIds` | `deck_code` of the run's last game that has one | the deck's cards as card ids (`CardDb` by dbf id, `ProfileUploader.CardIdOfDbf`), copies repeated, ordered by dbf id; the last game's code because Underground Arena changes the deck during the run. Left out when no code decodes, card data does not know a card, or the deck has more than 40 cards |

[Patch 32.4](https://hearthstone.blizzard.com/en-us/news/24208800) closed all runs on June 2, 2025.
From that date regular Arena ends at 5 wins or 2 losses. Underground and older runs end at 12 wins or
3 losses. With no deck ID, the next match after a limit starts a new run even for the same class. The
event ID format and the settled list are unchanged.

Not sent: `arena_match.playerMulligan` (the history keeps card facts for deck games only, `GameRecords`: an Arena
game has no saved mulligan), the draft picks (see "Server needs"). A run score sent before 2026-12 has no deck; the
next game of a run sends a new score (a new id) with it.

## Payload completeness (audit 2026-12, card lists filled 2026-12-17)

| Mode | Filled | Missing, and why |
|---|---|---|
| Battlegrounds / Duos | every field the history stores; `heroOptions`; `offers` for games watched live | `result` (the site derives it from the place); `offers` of past games (not stored) |
| Ranked / Casual | every field the history stores; `rankBefore` also from the saved rank text; `playerMulligan`, `opponentDeck` | `rankAfter`, `rankBefore.stars` (not read); MMR (not known, no site field) |
| Arena | every field the history stores; `arena_run.finalDeckCardIds` | `arena_match.playerMulligan` (not stored); draft picks (not stored, no v2 site field) |

### Left for later (the site accepts it, the app does not know it)

- `constructed_match.rankAfter` `{starLevel, stars?, legendRank?}`: the app reads the medal only at the game's start
  (`HearthstoneMemory.Players.cs`), so the rank after it is not known. Reading it after the game (or from the next
  game's start) would fill it.
- `rankBefore.stars` (0-3): `RankInfo` has no stars within a level; the memory reader would need the earned stars.
- `arena_match.playerMulligan`: `GameRecords` keeps the mulligan for Ranked, Casual, Friendly and Practice only.
- `offers` of games the app did not watch live: the picks are not stored in the history.

### Server needs (fields the app could send, with no place on the site yet)

The site keeps only the documented fields of a v2 game (anything else is dropped, `gameSchema.ts`), so these wait for
the site. Shapes as the app would send them:

- **Constructed MMR.** No field in `constructed_match`, and the app does not know it today (Hearthstone shows no
  Constructed MMR; the app reads Battlegrounds ratings only). Proposed if the site ever wants it:
  `constructed_match.mmrBefore`, `mmrAfter`: integers 0-30 000 or null, like `ratingBefore`/`ratingAfter`.
- **Arena draft picks.** `arena_draft_pick` is accepted but stored unchecked (v1, only `offeredCardIds` ≤ 8 is
  bounded) and no page reads it; the app also does not keep picks yet (`ArenaDraftTracker` is live only). Shape for a
  v2 `arena_draft_pick`, one event per pick, id UUID v5 of `runId` + `pickNumber`:
  `{runId: "arena-<start UTC>", pickNumber: integer from 1, offeredCardIds: [card id] (1-8), pickedCardId: card id,
  underground: bool}`, `occurredAt` the pick's time, `runId` the same as `arena_match`/`arena_run`.

## Server behaviour (verified against HeartPulse 679f078e, 2026-12-17)

`POST /api/v1/tracker/events/batch` (`trackerIngestion/routes.ts`, `model.ts`, `jsonBody.ts`, the express error
handler and the rate limiter):

- **401** `{error: {code: "INVALID_ACCESS_TOKEN"}}` with `WWW-Authenticate`: no token, or one expired or revoked. A
  refreshed token can work (the client's single refresh is right).
- **403** `{error: {code: "INSUFFICIENT_SCOPE"}}`: the token lacks `tracker.write`. Only a new sign-in with the scope
  helps, so the client stops until "Retry" or a new sign-in (right).
- **400**: `INVALID_BATCH` (not 1-50 events, or no `events` array), `INVALID_EVENT_ID` (an event without a UUID
  `eventId`: the whole batch), or unreadable JSON (the body parser, an HTML body without a code). Nothing of the batch
  is stored, so sending again one at a time is safe (right).
- **413**: only from the body parser, for a request over 5 MiB (`TRACKER_MAX_BATCH_BYTES`), with an HTML body. The
  client's batches stop at 1 MiB, so it should not happen; the split in halves stays as a guard.
- **429**: 120 requests per 15 minutes per IP address on this route, `RateLimit-*` headers and `Retry-After` in
  seconds, a plain-text body. The client waits at least `Retry-After` (right). A backfill of more
  than 6 000 games meets it and goes on after the wait.
- **202** `{accepted, rejected, warnings?}`, ids in lower case (the client compares without case). `rejected` items
  `{eventId, code, field?}`: `INVALID_EVENT` (envelope: type, schema version, `occurredAt`, payload not an object),
  `EVENT_LIMIT_EXCEEDED` (a v2 game over 32 KiB, a structure too deep or wide, a string over 8 192 characters, or a
  card list over its limit: `playerMulligan.*` 10, `opponentDeck.observedCards` 64, `finalDeckCardIds` 40,
  `offeredCardIds` 8, `finalBoard.minions` 7; a list that is not an array, or a card id over 64 characters, counts as
  over),
  `QUOTA_EXCEEDED` (100 000 events per account). `warnings` `{eventId, code: "INVALID_STATISTICS", field}`, only when
  not empty: the event is stored without statistics. An event already stored is acknowledged in `accepted`.
- **Not answered by this route**: 422, 404 and 410 (only if the route is gone), 503. The client keeps handling them.
- The client's `ProfileEventSchema` checks every limit above before queuing, the card lists included, so the site
  neither refuses nor marks an event the app sends.

## Privacy

Never in a payload: the player's and the opponent's BattleTags (`player_name`, `opponent_name`), not even hashed into
the event id; log lines; anything the player did not see (the opponent's hand, deck or secrets). The opponent's
archetype is only the history's guess from cards the opponent played face up, and `opponentDeck.observedCards` is
those cards; the own mulligan, the Arena deck and the Battlegrounds offers are the player's own cards and choices, as
shown to the player. Card lists are card ids only (the site keeps nothing else of them, `v1Lists.ts`). The full list
in the switch's tooltip (`Upload.What`, en and ru) names each of them. Tokens go only in the `Authorization` header
and are never logged.

## Checking by hand

1. Run the site locally (HeartPulse, see its `docs/specs/player-game-stats.md` "Development data") and point the app
   at it: `HEARTHPULSE_SITE_API=http://localhost:<port>/api/v1/`, `HEARTHPULSE_DATA` = a copy of the data folder.
2. Sign in from Settings (sending is on by default; check the switch is on), press "Send past games".
3. The status line under the switch counts down ("... More past games follow." while the backfill reads); `hearthpulse.log`
   names any rejected or statistics-less event; `/profile/` shows the games.
