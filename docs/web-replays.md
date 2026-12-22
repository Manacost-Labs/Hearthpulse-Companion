# Web replays (hearthpulse.net/replay/{id})

Plan 2.2. A player puts one finished game on the site by pressing **Upload to the site** on its card in the replay
library (History), and confirming in the card. An explicit batch action is also available on Recent and Saved. Only the player's own games have the
button. A Saved copy must match a local History row by replay filename, even outside the last 400 games.
Starring an import or deleting its original cannot make it eligible. The site part lives in the HeartPulse repository
(`server/modules/replayShares`, page `apps/public-web/app/replay/[id]`, spec `docs/specs/web-replays.md`).

## What is uploaded

`ReplayUpload.Prepare`: the Share copy (`ReplayImport.Sanitize`, date only: no names, BattleTag, ranks, rating, time of
day), with the visible Duos combat table in HPR5 when present,
**without the post-game part of a Constructed game** (`N`/`K`: opponent cards the log revealed, which the player may
never have seen on screen). The site takes the play details since 2026-12-22 (`SECRET_LOCKED`, a secret's `EXHAUSTED`,
`LOCATION_ACTION_COOLDOWN`, `FATIGUE` and the summary's `playDetails`: match-replay.md, "Data for the 3D player"). It
does not take the client fields yet (match-replay.md, "What the client draws"): one unknown line would reject the whole
file, so `ReplayUpload.ForSite` leaves out the `t` and `r` lines, `CORPSES`, the tavern's prices and the summary's
`clientFields`. Once `sanitize.ts` and `replayHeader.ts` accept them, remove that step. A
public page shows the game as the player saw it; the full post-game reveal stays on the player's own match page. Gzip, base64, `POST {site}/api/v1/tracker/replays` `{"v":1,"hpr":"..."}` with the account's
sign-in (`tracker.write`, `AccountService.UploadReplayAsync`). The answer is `{id, url, deleteToken}`; the link goes to
the clipboard and the status line.

Plan 2.3: when the card is a History game the profile upload sends (the app's own record of a finished Ranked, Casual,
Battlegrounds, Duos or Arena game; not one brought over from HDT or Firestone, not a left game, not Brawl or Practice)
and games go to the profile (`AppSettings.UploadGamesToProfile`), the body also carries `gameId`, the game's profile
event id (`ProfileEvents.ProfileGameId`: start second and game type, no BattleTag), so the account's «Последние игры»
on the site links the game to its replay. Otherwise it is not sent: the id is derived from the start time, which the
site then does not have. The site never publishes it.

`replays\uploads.json` (`ReplayUploads`) remembers each upload by `ReplayUploads.KeyOf`: Recent and Saved share the key
(`games/<file>`, Saved is the starred copy of the same game). It is read once per library tab, off the UI thread, and
written through a temporary file, so a broken write never loses the delete tokens.

While an upload runs the card's button shows a cross and cancels it ("Uploading… click to cancel"); a second upload
of the game cannot start, from any card or the match page (`MainViewModel._siteUploads`, by the same key). A cancelled
upload the site had already taken stays on the site: it is in the account page's list.

After an upload the page also opens in the default browser (the link is still copied); "Open on the site" on the card
opens it again later. Both go through `AccountService.OpenSiteLink` (https on the site's own host only) and its
`openBrowser` seam, which tests replace, so no test starts a browser.

## Uploading several games

The upload button above the list asks once for the filtered list and shows the number of games and who can see them.
Changing the tab, mode or search before confirmation cancels both single and group questions in the list.
Cached cards cannot start a publication while the new list is loading. A running upload can still be cancelled.
Imported files, duplicate names, active uploads,
unavailable files and known links are skipped. The app checks recorded links again before sending. The queue sends one
game at a time for the sign-in that confirmed it. The list shows progress and Cancel. No browser tabs open and the
clipboard is untouched. Each success is saved at once, so a new selection after a restart skips acknowledged uploads.
If a local write fails after the site accepts a replay, the app keeps its
link and delete token in memory and stops the queue. The next local write
includes those changes unless another instance saved a different publication for the same file.
An empty local lock file serializes index writes. On a conflict, the unsaved link remains
available for removal in this session. Removing that link reveals the other instance's
publication and leaves its token intact. The app applies pending deletions before a
replacement upload, identifying each publication by id, URL and delete token, including
older records without a timestamp. An unreadable index blocks writes and shows the
last known links for this session. Without the matching token the app
leaves the link in place. There is no automatic upload on launch. Cancellation stops the request and all subsequent games.

The app retries a network or server error twice with one random `retryId` (UUID)
per game in the batch. It waits one second then two seconds or, if longer,
the remaining refresh backoff (initially five seconds). The site returns the same link for the same owner, id, profile association and sanitized payload,
renewing the delete token. A refused, unreadable or oversized game is counted and skipped. A quota, rate limit,
sign-in change or persistent service error stops the batch. A request accepted just before cancellation can still
appear on the account page.

## View in browser (match page)

The match page's header has "View in browser" next to the star and Share, for the same games (the player's own, with
its file, not Imported), on the game's library card (`MatchViewModel.Browser.cs`, `MainViewModel.ViewLibraryCardInBrowser`):

- on the site already (the card's link, else `uploads.json` read again: one record for the card and the page) - the page
  opens, nothing is sent;
- not uploaded - signed out, the header says to sign in (`Library.Site.SignIn`) and nothing is asked or sent; signed in,
  the same question as the card's ("the link will be public", "Upload and open") in the header, then the library's
  upload: recorded, link copied, page opened; the button is a cross that cancels while it runs;
- a site error - the card's texts (`Library.Site.Error.*`), nothing recorded or opened.

Nothing new leaves the PC: the same sanitized copy, after the same question.

## Deleting

The card's cloud button deletes by the upload's token (`DELETE …/tracker/replays/{id}`, `X-Delete-Token`,
`AccountService.DeleteReplayAsync`): deleted; already gone on the site (404, deleted on the account page or expired:
forgotten in the app too); or still there (offline, rate limited, server error: the link and token stay, the status says
which). On the site: the account page's "Реплеи на сайте" list, and with the account (cascade). The account's data
export includes the replays.

## What the site checks again

It does not trust the app and repeats its rules: the app's event grammar token for token, the opponent's hand and
secrets as card backs without their tag changes, Battlegrounds cards out of view dropped, the header rebuilt field by
field from fixed lists (mode, result, format, game type, classes), the date without the time, the opponent's archetype
only when the site knows it, the `G` line from the app's keys only. Limits: 512 KB gzip, 8 MB text, 100,000 lines;
300 uploads an hour per address, 60 account requests per minute, 2,000 replays per account, kept 180 days (pruned daily). The page shows a card only by its
known (Russian) name, never a raw id, and is `noindex`. Details: the site's `docs/specs/web-replays.md`.
