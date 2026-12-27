# Feedback and "Report a problem" (roadmap E1, E2, M2)

Two ways to reach the developers from the app:

- **Feedback**: a short message typed in the app. It goes to hearthpulse.net when the player presses "Send" and never
  before ("Feedback" below).
- **Report a problem**: the player puts together a diagnostics archive, saves it where they choose and attaches it to
  a GitHub issue by hand. The app sends nothing: no request leaves the machine on this path.

Security problems go a different way: [SECURITY.md](../SECURITY.md).

## Where

- **The sidebar's foot**, the row "Feedback" (`FeedbackButton`, always there, also in Avalonia's compact sidebar), and
  **the BETA flag** under the logo (its tip says what it is for, `Main.BetaTip`): both open the Feedback dialog
  (`Main/Feedback/FeedbackWindow.xaml|.axaml`, not modal, one per main window: a second click brings it forward).
- **The Feedback dialog**, "Make a diagnostics archive…", and **Settings → About**, card "Diagnostics archive"
  (`FeedbackCard`), the button "Report a problem" (`AboutSettings.xaml|.axaml`): both open the window "Report a problem"
  (`Main/Report/ReportProblemWindow.xaml|.axaml`, not modal) on a fresh `ReportProblemViewModel`
  (`src/Hearthpulse.Presentation/Main/Report/`).

## Feedback

`FeedbackViewModel` (`src/Hearthpulse.Presentation/Main/Feedback/`), one for the whole run (`MainViewModel.Feedback`):
a closed dialog opens again with its unsent text; all of it is in memory only.

1. **What it is about**: Bug, Wrong data or Idea. The choice changes the example shown in the empty text box.
2. **Message**: required, at most 4000 characters; the count of what is left shows over the last 200. "Send" is off
   while the box is empty, and its tip says why. Enter adds a line: only the button sends.
3. **Contact for a reply**: optional, an e-mail, Discord or Telegram name, at most 200 characters.
4. **Attach technical data** (on until the player turns it off): the page that was open and the last 200 lines of
   `hearthpulse.log`. Under it: what that is and what is replaced in it. Below: what goes with every message.
5. **Send**: one request per press. While it runs: "Sending…", the form locked. Stored by the site: the form gives way
   to a check mark, the thanks and "Write another". Failed: the text stays, the line says in the error colour what
   happened and what to do, and "Open the form on GitHub" appears next to the archive button.

### What is sent

`POST https://hearthpulse.net/api/v1/feedback` (`AccountClient.ResolveBaseUri`, so `HEARTHPULSE_SITE_API` moves it with
the rest of the site's API), JSON, no `Authorization` header and no account id (`Core/Diagnostics/FeedbackMessage.cs`):

| Field | What | Limit |
|---|---|---|
| `v`, `app` | `1`, `hearthpulse` | |
| `id` | UUID v4 made by the app for this message; the same content sent again carries the same id, so the site stores it once even when only the answer was lost | |
| `version`, `ui`, `os`, `language` | the app's version, `wpf` / `avalonia`, the OS and its architecture, the interface language | `os` 120 characters |
| `kind` | `bug`, `data`, `idea` | |
| `message` | the player's text, trimmed | 4000 characters |
| `contact` | what the player typed, or `null` | 200 characters |
| `page` | only with "Attach technical data": the open page's name (`MainViewModel.NavPages`: `Overview`, `Battlegrounds`, `Settings`…), else `null` | `^[A-Za-z0-9._-]{1,40}$` |
| `diagnostics` | only with "Attach technical data": the last 200 lines of `hearthpulse.log`, cleaned with the archive's `ArchiveScrubber.Own` (below, "Text cleaning": tokens, e-mails, BattleTags, the home folder, the account name); `null` when there is no log, it cannot be read or the cleaning did not finish, never uncleaned | 48 KB; the oldest lines go first until the whole body fits 64 KB |
| `at` | UTC, seconds | |

The player's own text and contact go as typed: the dialog says so before "Send". Nothing else is read: no settings, no
history, no game logs, no account. The log's lines are Hearthpulse's own notes on its work; one of them may name a
collection read by its number of cards (`docs/collection.md`, "Privacy").

### Answers

`Core/Diagnostics/FeedbackClient.cs`, 20 s for one attempt; nothing is queued and nothing is sent again by itself.

| The site | The dialog |
|---|---|
| 201 or 200 with `{"data":{"id":"<the sent id>"}}` | sent: the text is cleared |
| 2xx without that id (a proxy's page) | failed, "the site answered with an error" |
| 404 (the site has no route yet) | "the site does not take messages from the app yet": the GitHub form |
| 429 (10 an hour per address) | "too many messages": later, or the GitHub form |
| 413 | "too large": turn "Attach technical data" off and send again |
| 400, 422 | "the site did not take the message": the GitHub form |
| no network, no answer in 20 s | "no connection": check it and send again |

Every result goes to the account center's journal as the service `Feedback` (`AccountActivity`, like crash reports;
no row in Settings → Account shows it yet) and to `Diag`: `feedback: sent`, `feedback: not sent (<exception type>)`,
`feedback: the site answered <status> (<code>)`, `feedback: the log is not attached (<exception type>)`. No text of the
message, no contact.

How long the site keeps a message, and whether it keeps the address it came from, is the site's side (HeartPulse,
built from the same contract): not verified here.

## The window "Report a problem"

1. **In the archive**: one line per file with what it holds and its size before compression; the crash reports and the
   game logs are one line each. Below it, the count and the total.
2. **Attach game logs** (off every time the window opens). Under it: what they hold and that they name players, or why
   there are none (Hearthstone not found; no log session yet), in which case the switch is off and disabled.
3. **Save archive…**: the system's save dialog, `hearthpulse-diagnostics-<yyyy-MM-dd-HHmm>.zip`. The archive is built
   then, from the files as they are at that moment.
4. After the save: the file name and size, with "Open the form on GitHub" (`issues/new/choose` of
   `Manacost-Labs/Hearthpulse-Companion`) and "Open folder" (the file selected, where the system can). Over 25 MB (GitHub's
   limit for an attachment) the line says to turn the game logs off and save again. A failed save says so in the
   error colour and removes the partial file.

## What the archive holds

`Core/Diagnostics/DiagnosticsBundle.cs`:

| Entry | What | Changed on the way |
|---|---|---|
| `system.txt` | Created (UTC), version, `wpf`/`avalonia`, OS and architecture, .NET, interface language and cultures, portable or not, every monitor (pixels, scale, primary), the main window's scale, the newest Hearthstone log session's name and whether it is included, notes on what was cut or left out | written for the archive |
| `hearthpulse.log`, `hearthpulse.old.log` | Hearthpulse's own log and the one before the last rotation | the last 8 MB from a line start; text cleaned (below) |
| `settings.json` | A copy of the settings | only fields this version reads; every value whose field name says key, token, secret, password, credential, cookie, auth, pin, signature… is `<removed>` at any depth (a true/false switch stays); text cleaned. Not valid JSON: left out, `system.txt` says why |
| `crash-reports/*.json` | Crash reports waiting to be sent ([crash-reports.md](crash-reports.md)): there are some only with automatic reports on or after a send that failed | already scrubbed when written; text cleaned again |
| `game-logs/*.log` | Only with "Attach game logs": the logs Hearthpulse asks the game for (`LogConfig`: Power, LoadingScreen, Decks, Arena, FullScreenFX, Achievements) from the newest `Logs/Hearthstone_*` session | the last 32 MB of each from a line start; every player's name becomes a stand-in of the archive's one map: `Player1#1001` as a BattleTag (one number per BattleTag: `Alex#1234` and `Alex#5678` are two players), `Player1` where the game writes the name bare (the Battlegrounds and Duos opponent the stand-in player is renamed to before each combat, the lobby's and the teammate's names) with its BattleTag's number, or a number of its own when two BattleTags share the name; a bare name only where the log puts a player (`Entity=` of TAG_CHANGE and BLOCK_START, `PlayerName=`, the choices' `Player=`, `Source = `, a META_DATA's `Info[N] = `), never inside other words or a card's description; every Battle.net account number (`lo` of `GameAccountId`, not 0) and Achievements.log's `PlayerID` become 1, 2… in order of first sight, so the parser reads the same game (combats, opponents, places); the account's `hi` (region) and `lo=0` stay; folders, e-mails and tokens are cut, the account name is not (it could be part of a card's name); deck names in Decks.log stay |

Never in it: `account.dat` (the signed-in session), `history.db`, replays, the collection, achievements, combat
captures, the caches.

**Text cleaning** (`ArchiveScrubber` in `DiagnosticsBundle.Scrub.cs`, one per archive; lighter than
`CrashReport.Scrub` because a log must still say which folder and value broke): JSON Web Tokens and `Bearer …` values
become `<token>`; `user:password@` in an address and `?token=`, `key=`, `secret=`, `password=`, `code=`, `sig=` query
values become `<removed>`; e-mails `<email>`; every player's name the archive's stand-in (`Player1#1001`… per BattleTag, bare
`Player1` in a game log's player places) and every Battle.net account number its number (1, 2…), the same in every
file; the user's home folder `%USERPROFILE%` (`~` off
Windows; long and 8.3 forms, as written, with forward slashes and JSON-escaped, only the whole folder). In Hearthpulse's
own files also the account name as a word, `<user>`.

## Signals

- `Diag`: `Report a problem: archive saved, <n> file(s), <bytes> bytes, game logs included|not included`; a failed save
  with its exception; a game log gone between the list and the save. No paths, no names.
- The archive has no upload, queue or retry: nothing to watch on a server. Feedback: the `feedback:` lines and the
  journal entry above; one attempt per press, so there is no queue to watch either.

## GitHub

- `.github/ISSUE_TEMPLATE/`: `bug.yml` (version, mode, OS, steps, result, impact S1-S3 in words, archive, screenshots),
  `wrong-data.yml` (version, mode, OS, where, shown, expected and how known, steps, archive), `idea.yml` (idea, why,
  modes, version), `config.yml` (no blank issues; the private vulnerability report as a contact link). Labels used:
  `bug`, `wrong data`, `beta`, `enhancement`; GitHub applies only labels that exist in the repository.
- `SECURITY.md`: private vulnerability reporting, scope. The link works once private vulnerability reporting is on in
  the repository's settings (Settings → Code security).

## Tests

`DiagnosticsBundleTests` (contents with and without game logs, no token, key or password in any entry, the user's
folder and name cut, cut logs, unreadable settings, `system.txt`, the game log lookup, secret field names);
`ReportProblemContractTests` (both UIs' model: the list, the switch and its note, save by path and by stream, a failed
save, the folder and the form); `ReportProblemWindowXamlTests` (WPF: the BETA flag, the "Diagnostics archive" card,
the window's bindings) and `LocBindingTests.Report_a_problem_card_and_window_bind` (Avalonia, ru and en).

Feedback: `FeedbackTests` (the message's shape and limits, the log's tail and its cleaning, every answer of the site
through a fake `HttpMessageHandler`, the journal); `FeedbackContractTests` (both UIs' model: nothing goes without a
text, what a message carries with and without technical data, the form while a message is on its way, every failure
keeps the text, a resend keeps its id, one form between openings);
`FeedbackWindowXamlTests` (WPF) and `LocBindingTests.Feedback_dialog_shows_the_form_and_every_state_of_a_send`
(Avalonia, ru and en): the window empty, sending, failed and sent; `LocBindingTests.Feedback_row_and_beta_flag_open_one_dialog`
(Avalonia); `CollectionPrivacyTests` runs the sender with the log's tail among the usual senders.

Render group `report` (`hearthpulse-visual-check`): the card, both windows in their states and the sidebar's foot.
