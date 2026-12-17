# Games to the hearthpulse.net profile ("My statistics")

The app sends finished games to the player's profile on hearthpulse.net, where `/profile/` shows Battlegrounds,
Standard, Wild and Arena statistics built from them. Code: `src/Hearthpulse.Core/Accounts/ProfileEvents.cs` (mapping),
`ProfileEventSchema.cs` (the site's check, ported), `ProfileUploadQueue.cs` (queue), `ProfileUploader.cs` and
`ProfileUploader.Send.cs` (sending and the answers), `ProfileUploadClient.cs` (HTTP, reads `Retry-After`),
`ProfileGameSync.cs` (one game's state for its marker), `HistoryStore.PageForUpload` (backfill reads). Tests:
`tests/Hearthpulse.Tests/ProfileEventsContractTests.cs` (contract, fixture `Fixtures/ProfileUpload/`),
`ProfileUploadTests.cs` and `ProfileUploadTests.Reliability.cs` (a fake `HttpMessageHandler`, no network).

Site contract (HeartPulse repo, branch `claude/profile-game-stats-e88af0`, commit 0ac2bcf):
`docs/specs/player-game-stats.md`, `docs/specs/tracker-ingestion.md`, strict check
`server/modules/playerGames/schema/gameSchema.ts`.

## When games are sent

- **Opt-in (legal review L-M1, 2026-12).** `AppSettings.UploadGamesToProfile` is off by default. After the first
  sign-in Settings → Account shows one short card, "Send games to your profile?" (`Upload.Consent.*`, the list of what
  goes, "Send games" / "Not now"); either answer, or the switch itself, sets `AppSettings.ProfileUploadAsked` and the
  card never comes back. Nothing is sent without a signed-in account.
- **Migration** (`AppSettings.MigrateProfileUpload`, once per settings file, `ProfileUploadConsentVersion` 0 → 1):
  - switch on and a saved sign-in beside settings.json (`account.dat` exists): the player was sending; it stays on and
    counts as asked (no card);
  - switch off: the player turned it off; it stays off and counts as asked;
  - switch on (the old default) and never signed in: off; the card asks after the first sign-in;
  - a new install starts at version 1, off and not asked.
  Each branch logs one `settings:` line. Only the existence of `account.dat` is read, never its content.
- The switch "Send games to my profile" (Settings → Hearthpulse account, both apps) turns it on or off. Under it:
  the same list (string `Upload.What`; every text of the feature is in `Localization/Strings/{en,ru}/upload.json`), links "Privacy policy" (`{site}/privacy/`) and "See, download or delete
  your data on the site" (`{profile}#account-tracker-data`, the account page's «Данные приложения»: export and
  deletion of everything the tracker stored), the "Send past games" button and the queue status.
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
  (`PageForUpload`, by row id, with only the `opponent_archetype` card column) whenever fewer than 1 000 events wait,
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
  - 413 (too large): the batch is split in halves, recursively; 400/422 (bad envelope): sent again one event at a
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
| `races` | `races` (`"BEAST,DEMON,..."`) | upper case, only the site's ten tribes (ABERRATION is left out until the site adds it), at most 6 |
| `tavernTier` | `tavern_tier` | left out outside 1-7 |
| `finalBoard.minions` | `final_board` `[{id, atk, hp, gold}]` | `{cardId, attack, health, golden}`, first 7, stats clamped to 0-100 000 |
| `combats` | `combat_results` `[{turn, result, opponent, taken, dealt}]` | `{turn, result, damageDealt, damageTaken, opponentHeroCardId}`, turns 1-60, damage clamped to 0-200, at most 60 |
| `heroOptions` | `offered_heroes` (comma list) | base heroes, the pick always included; rerolls append to the list, so more than 4 keep the last three plus the pick |

Not sent (not stored): `offers` (Discover, trinket and quest choices).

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
| `opponentArchetype` | `opponent_archetype` | only a clear call from the opponent's played cards (`ArchetypeGuess`), as its English HSGuru name like `archetype`; a game saved before 2026-11-30 under Russian community stats holds the Russian label and sends the name it stands for (`ArchetypeNames.KeyOf`), none when it stands for several or none; only the site's and the built-in labels are read, so a label the downloaded dictionary `api.blizzcore.ru` gave an archetype of a past meta, the same as a listed archetype's, sends the listed one (as `oarch`, docs/game-stats.md); same text rules as `deckName` |
| `wentFirst` | `went_first` | `false` = the coin, null when unknown |
| `rankBefore` | `rank_star_level`, `rank_legend`, else `rank` text | Ranked only: `{starLevel}` (Legend: 51 + `legendRank`). Games saved before the numbers were (only the text "Gold 5", "Legend 1,204") and Legend games saved with the Legend rank only go with it too (`ConstructedStats.RankOf`, as My Stats reads them; added 2026-12) |

`archetype` is left out when the game had no deck, no community stats of its format were loaded, or the deck matched
no archetype. Games saved before `deck_archetype` existed (2026-11-26) have none, and games the site already has never
get one: it keeps the first copy of an event.

Not sent: `rankBefore.stars` (stars within a level are not read), `rankAfter` (the rank is read only during a game),
`playerMulligan` and `opponentDeck` (v1 lists, not used by the statistics), the Constructed MMR (not stored).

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
| `arena_run.wins`, `losses`, `complete` | the run's games | `complete` = 12 wins or the loss limit |

The site accepts at most 3 losses; Underground Arena runs with more (the app assumes 5, unverified) are capped at 3 in
`losses` and `lossesBefore`.

Not sent: `arena_run.finalDeckCardIds` (the run's deck list is not kept per run), the draft picks.

## Payload completeness (audit 2026-12)

| Mode | Filled | Missing, and why |
|---|---|---|
| Battlegrounds / Duos | every field the history stores | `result` (the site derives it from the place), `offers` (not stored) |
| Ranked / Casual | every field the history stores; `rankBefore` now also from the saved rank text | `rankAfter`, `rankBefore.stars` (not read), `playerMulligan`, `opponentDeck`, MMR (not stored) |
| Arena | every field the history stores | `arena_run.finalDeckCardIds`, picks (not stored per run) |

## Server behaviour assumed, not verified against the site

- `Retry-After` comes with 429 and 503 (seconds or an HTTP date) and means "not before".
- 401 means the token was not taken (revoked, expired early, clock skew), not a missing scope; a renewed token can work.
- 413 means the request body is too large, so a smaller batch can pass; a single event over the limit never will.
- An event in a batch refused whole with 400/422 is not stored, so sending it again under the same id is safe.
- 403/404/410 for the whole batch are permanent until something changes on the account (scope, the route), so the
  sender stops rather than backs off.
- `rejected` and `warnings` keep the shape `{eventId, code, field?}`; an event in neither list was not stored.

## Privacy

Never in a payload: the player's and the opponent's BattleTags (`player_name`, `opponent_name`), not even hashed into
the event id; log lines; anything the player did not see (the opponent's hand, deck or secrets). The opponent's
archetype is only the history's guess from cards the opponent played face up; the own deck's archetype is the community
stats' name for a list the deck code already carries. Tokens go only in the `Authorization` header and are never
logged.

## Checking by hand

1. Run the site locally (HeartPulse, see its `docs/specs/player-game-stats.md` "Development data") and point the app
   at it: `HEARTHPULSE_SITE_API=http://localhost:<port>/api/v1/`, `HEARTHPULSE_DATA` = a copy of the data folder.
2. Sign in from Settings, answer "Send games" on the card (or turn the switch on), press "Send past games".
3. The status line under the switch counts down ("... More past games follow." while the backfill reads); `hearthpulse.log`
   names any rejected or statistics-less event; `/profile/` shows the games.
