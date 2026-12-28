# 3D replay (match page → "3D replay")

The match page's "3D replay" button plays the game's replay file in the Prometeusz player: the Hearthstone
board, card frames and models, right in the Replay tab or in a window of its own, starting from the step on screen.
Both UIs have it. The window
shows the player's page in the system web view. "Open in browser" shows the same page in the default browser.

## Pieces

| Piece | Where | Shipped |
|---|---|---|
| The player (page, scripts, three.js) | Prometeusz `packages/player/dist`, copied to `replay-player\` next to the app | yes, in every build that had the dist |
| The asset pack (board, frames, models) | built from the player's own Hearthstone files | never |
| Card art | HearthstoneJSON CDN, loaded by the page | no |
| The local server | `Core/Replay3D/ReplayPlayerServer*.cs` | yes |
| The windows | `App/Main/Match/ReplayPlayerWindow.xaml`, `UI/Main/Match/ReplayPlayerWindow.axaml` | yes |
| View models | Presentation `Main/Match/Replay3DViewModel.cs`, `MatchViewModel.Replay3D.cs`, `MainViewModel.Replay3D.cs` | yes |

## Build

`src/ReplayPlayer.targets` (imported by Hearthpulse.App and Hearthpulse.Desktop) copies the player's dist into
`replay-player\` on build and on publish. An explicit `-p:HpReplayPlayerDist=<folder>` or the matching environment variable wins.
Otherwise MSBuild looks for `packages/player/dist` in the sibling checkout `Prometeusz`.
Local development without the player still supports the table.

A release uses the exact Prometeusz commit in the read-only `player` job of `release.yml`.
The checkout can use a read-only `PROMETEUSZ_TOKEN` for a private repository.
The job runs Node 22 and `npm ci --ignore-scripts`, builds once, launches the built page
in Chromium and checks that its worker decodes an image before sharing the files with installers. No signing key is needed for this job.
A missing build fails the workflow. Each installer runs `installer/check_player.py`
against the published directory. It checks the page, its modules, preload, styles, decoder, logo
and fonts (the ones its stylesheet names, by their hashes, with their licence),
rejects unexpected files or links, and compares the bytes to the selected build. Windows setup records
the four hashed bundle names (boot, app, stylesheet and decoder) in the delta uninstaller list. A newer uninstaller can then remove
the previous version’s files without matching unrelated names.
When the pin moves, add the bundle names of the last release that are not in the new build to
`installer/windows/retired_files.txt`: a full setup then deletes them on upgrade (a delta update does so by itself).
For local installers build Prometeusz first (`npm ci`, `npm run build -w @hearthpulse/player`).
Set `HpReplayPlayerDist` to the absolute path of its `packages/player/dist` in a separate worktree.

## Folders

- Player: `HEARTHPULSE_REPLAY_PLAYER`, else `replay-player` next to the app. The folder must have `app.html`.
- Pack: the folder chosen in Settings → Data → 3D replay (`AppSettings.ReplayAssetsDir`), else `HP_ASSETS_DIR`, else
  `replay-assets` in the data folder. The first of these with a `current.json` is used. All of them are looked up again
  on every request, so a pack built or chosen while the app runs works at once ("Check again" in the window).
- With none of these, the site's pack (below): nothing needs building, and a pack on disk always wins.

### The site's pack

The player can request a missing image by card ID from `cdn.hearthpulse.net` or
`api.hs-manacost.ru`. The local page sends no referrer. Opening a local replay never
publishes the match. The library asks separately before sharing a game or a selection.

By default the board's pack comes from `https://hearthpulse.net/replay-assets/` through the app's own cache
(`ReplaySitePack`, `<data>\replay-cache`). The page still asks only the local server for `replay-assets/…`; the server
answers from the pack on disk when there is one, else from the cache, fetching a missing file from the site first.

- `current.json` names the build folder (`37.2.2.260747` or `37.2.2.260747-847d2684`: a letter or digit, then up to 63
  letters, digits, dots, underscores and hyphens, not ending in a dot; anything else is not a pack). A build the site
  named is trusted for 5 minutes, then asked again. After a failed ask the site is not asked again for 30 seconds, unless
  "Retry" asks.
- A file the build's `manifest.json` lists is kept only when its SHA-256 matches. Only the build's folder is asked for;
  the cache's own files (`.tmp`) are never served.
- Only `https://hearthpulse.net` on its own port is followed: a redirect anywhere else is not taken into the cache.
- The cache holds at most 1 GB (a game's board and cards are a few hundred MB). Past that, the least recently used
  files go first. `current.json` and each build's `manifest.json` and `files.json` never go by the limit: without
  its manifest every other file of the build would be refused until it is fetched again.
- Nothing from the game client is in the app or its repository; the site's pack is fetched at run time like card art.

### Downloaded ahead

So that a replay opens without waiting (and, once downloaded, without the network), the app downloads the board's base
of the site's build ahead (`ReplaySitePack.PreloadAsync`, `MainViewModel.ReplayPreload`; the player's docs/player.md,
"Preload: files.json"):

- `current.json`, then `<build>/files.json` (schema 1, its own build, `manifestSha256`, and for each file its path,
  size, SHA-256 and group). One entry out of the contract refuses the whole list: a path must be `/`-separated plain
  segments (no `..`, no backslash, no leading dot, no empty segment), a size up to 64 MB, a hash of 64 hex digits.
- Only the `core` group (the board, its models and shaders, about 75 MB) is downloaded; card art stays on demand.
- Each file is checked by size and SHA-256 (a file already in the cache that matches is kept), written to a temporary
  name and then moved into place. `manifest.json` is checked against `manifestSha256`.
- The marker `<data>\replay-cache\.preload.json` is written last: that is the switch to the new build. The builds
  before it are removed only then (a file still open goes later with the cache's limit). The marker's files never
  leave the cache by its limit.
- Once per build: a build already downloaded is not fetched again. It starts after the app has been idle 60 s, never
  while Hearthstone is in a game, and a game that starts meanwhile pauses it between files until the game ends.
- The site out of reach: the build downloaded ahead is the pack (its `current.json` is written for it), so the board
  opens offline.
- The site without its pack yet (`current.json`: 404, before `/replay-assets/` is published): not a failure. The
  download is put off quietly and tried again after 2 hours; Settings → Data shows "not available yet" / "пока
  недоступна". The log says so once, and again only when the site's answer changes.
- The player's contract says to switch after the whole list; the app downloads the `core` group only, as asked for
  the app (cards on demand), and switches after it.

When there is no pack on disk and the site cannot be reached (offline, or the site has no pack), the Replay tab keeps
the table and the switch shows "3D-стол недоступен: нет связи с hearthpulse.net" / "3D board unavailable: can't reach
hearthpulse.net" and "Retry". When the site answered that it has no pack yet (404) the line says the board comes later
instead ("3D-стол появится позже…" / "The 3D board comes later…"); the table works as usual. Nothing asks the site
again by itself: "Retry", and choosing "3D board" again, ask the site at once. The window's notice keeps its build
command for both cases.

Build the pack in the Prometeusz checkout with Hearthstone and Battle.net closed:

```
uv run --project pipeline python -m hp_assets.build --game "<Hearthstone>" --out "<data>\replay-assets" --wiki-dir "<Hearthpulse>\src\Hearthpulse.App\Assets\BgKeywords"
```

The window's notice shows this command with the game folder the app knows and the default pack folder already filled
in (`ReplayPlayerFolders.BuildCommand`).

## Server

The server is a small HTTP/1.1 server on a loopback socket (`TcpListener` on 127.0.0.1, a free port), not
`HttpListener`. On Windows `HttpListener` goes through http.sys, which needs a URL reservation and can be blocked by
policy. The host creates the server at start-up when the player is there, but the server listens only from the first
address a window or the browser asks for. The host disposes it on exit.

- Every address starts with `/<token>/`, a random 128-bit token made per run. Another page in the browser cannot guess
  it.
- The `Host` header must be the loopback with this port. This refuses DNS rebinding: a name pointed at 127.0.0.1 gets
  nothing.
- Only GET and HEAD are served. A request head is at most 16 KB. Keep-alive is supported, and a connection idle
  for 30 seconds is closed.
- Routes (`ReplayPlayerRoutes`):
  - `/<token>/` and `app.html`: the page, `no-cache`.
  - `assets/…`: the hashed scripts and styles, `immutable`.
  - `ui/…`: one day.
  - `replay-assets/…`: the pack, one day. Its `current.json` is `no-cache`.
  - `replays/<file>.hpr` (Recent) and `saved/<file>.hpr` (Saved): `no-cache`.
- Path checks: a segment that is empty, starts with a dot (`..`, the pack's `.cache` / `.staging`), or has a separator,
  a colon, a control character or a trailing dot or space is refused before any path is built. The built path must
  still be inside its folder.
- A `.br` or `.gz` sibling is sent in place of a file when the client accepts that encoding.
- Imported replays are never served. The button does not show for them: the import shelf holds other people's files,
  and the server reads only the player's own Recent and Saved shelves.

The page's address is
`http://127.0.0.1:<port>/<token>/app.html?src=replays%2F<file>.hpr&lang=ru&step=12`. `lang` is the app's language
(en, else ru), `step` is the step on the match page (left out at 0), and the page finds the pack at its default
`replay-assets/` beside itself. The address works in a browser only while
the app runs.

## Windows

`ReplayPlayerWindow` is 1600 × 900 (at least 960 × 600) and dark (`#0B0D12`, the player's own background), so it does
not flash light while loading. The window is not owned by the main one: it gets its own taskbar entry and can go to
another screen. Each game gets one window: pressing the button again restores and activates it. Esc does not close
it, because the page uses its own keys.

- WPF: `Microsoft.Web.WebView2`, with its profile in `<data>\cache\webview2`. Dev tools, the status bar and the
  context menu are off.
- Avalonia: `Avalonia.Controls.WebView` `NativeWebView`: WebView2 on Windows (same profile folder), WKWebView on macOS,
  WebKitGTK on Linux (the system must have it installed).
- In both, a link that opens a new window goes to the default browser (http and https only).
- The native web view draws over everything in its place, so "Open in browser" is a small icon in a bar above the
  page, not a button on it.

### In the match page

The Replay tab has a "Table / 3D board" switch when the player can play the game. On "3D board" the same page
(`ReplayPlayerView`, the view the window uses) takes the place of the table of steps, opened at the step on screen.
The board fills the page's width at 16:9 with the player's compact bar under it: the view measures the page's own
chrome and board area (`ReplayEmbed.ChromeScript`) and sizes itself to that (`ReplayEmbed.InlineHeight`), so there are
no bars at the board's sides or above it. It reads them again after a resize, on each step and 1.5 s and 4 s after the
first one (the player's bar comes in after the board's first step). The choice stays for the next game opened. Until the board can play (the
site's pack being asked) the table stays with a short "Loading" line, never a blank pane.

Steps stay in step both ways:

- "Table" after "3D board": the table takes the board's step (the last `hp-replay-step`, or the `data-step` read off
  the page). The page of this game stays open behind the table, so switching back is instant.
- "3D board" after "Table": the open page is sent `hp-replay-goto` with the table's step
  (`Replay3DViewModel.GoTo` → `GoToRequested`). A page not loaded yet opens at that step; a player that does not answer
  is opened again at the step (`PageUrl`).
- "Open in a window" from the switch row: the table here at the board's step, the page here let go (one board
  drawing at a time), and the window opens at that step (`MatchViewModel.MoveInline3DToWindow`).
- Another game, or a game the player cannot play: the page goes, with its GPU work.

- WPF: the WebView2 is a native window, drawn over WPF. It is clipped to the page's scroll viewer by hand
  (`SetWindowRgn`), so it scrolls with the page and never covers the header.
- Avalonia: `NativeWebView` in the same place.
- The switch row has "Open in a window" for a second screen, and "Open in browser".
- Keys: with the page focused, the arrows, Home/End, Page Up/Down and Space are the player's (a step, a turn, the
  ends, play); the match page's scroll viewer does not take them (`PlayerWebView.IsPageKey`). Esc (outside the page's
  full screen), Alt+Left and Ctrl+Tab stay the app's. Avalonia's web view keeps every key, so a small script hands
  those three to the app as `hp-host-key` (`ReplayEmbed.HostKeysScript`, `HostKeyOf`).
- The table's attack arrow fades where it passes under the step caption, so the caption stays readable.

### In the app's colours

The app opens the player as `app.html?…&embed=app` (the player's embed mode, Prometeusz 6171a54 and later: no page
header, the board the page's width, a compact bar) with the active theme's tokens in the address
(`ReplayEmbed.Embedded`):

| Token | Theme key |
|---|---|
| `bg` | `BgColor` |
| `surface` | `SurfaceColor` |
| `border` | `BorderColor` |
| `text` | `TextColor` |
| `muted` | `MutedColor` |
| `accent` | `AccentColor` |
| `accentText` | `OnAccent` |
| `radius` | `RadiusMedium` (whole pixels, 0–16) |

Colours are `#rrggbb` (`#rrggbbaa` when not opaque), sent as `%23…` in the address. They come from the theme's
resources only (`ReplayPlayerView.ThemeOf`); the board itself is never recoloured.

Messages from the app to the page:

- `{"type":"hp-replay-theme","tokens":{…,"radius":6}}` on load and on every theme change.
- `{"type":"hp-replay-goto","step":12}`; sent before the page has loaded, it becomes the starting step.

WPF posts them with `CoreWebView2.PostWebMessageAsJson`. Avalonia's web view has no channel into the page, so it runs
`window.hpReplay.message(…)` (`ReplayEmbed.MessageScript`). What the app hears from the page is in "What the page
tells" below. WPF builds its views again on a theme change, so the inline page
is made again in the new colours at the board's step; an open window gets the theme message. A player without
`embed`, the tokens or the messages ignores them: it shows its own chrome in its own colours, and a step is reached by
opening the page again at it.

"Table" (and every app without the player or without a web view) is the native board, drawn by the app in an original
game-style design with theme colours only: minions as oval portraits with round attack and health gems (white numbers
with a dark outline; damaged health red on a dark gem), Taunt as a shield behind, Divine Shield as a ring, golden as a
lit rim; heroes under an arched frame with a health gem and an armor shield; mana crystals (`MatchTableSide.Crystals`);
hand cards with a mana gem, the art under an arch and a name banner (the opponent's face down); all on a lit table
(`BoardPlate`). Its only pictures are card art from the HearthstoneJSON CDN (cached); no game-client file is used.
Checks: `MatchNativeBoardTests`.

The window shows a notice in place of the page when the page cannot play:

- No pack: what the pack is, the build command (read-only, to copy), "Check again", and "Open in browser" is hidden
  (the browser would show the same missing pack).
- No player: the app was built without it. The button does not show then; this notice covers a folder removed while
  the app runs.
- No web view (no WebView2 Runtime, no WebKitGTK): how to get it, and "Open in browser".
- The player stopped on an error (`hp-replay-error`, below): the page goes and the notice takes its place (nothing can
  be drawn over a web view) with "Retry"; a broken pack or one of another version also gets "Скачать заново" /
  "Download again" when it is the site's pack (the cache is deleted and fetched anew), else it says to build the pack
  again.

## Settings

Settings → Data → "3D replay" shows only when the app has the player. "Choose folder…" picks the pack (a folder
without `current.json` is refused with a line), "Find automatically" forgets the choice, and the line under them says
which pack is used or why none was found.

When the board reads the site's pack (no pack on disk), the card also shows the board's base downloaded ahead: ready,
downloading N% with a thin bar, waiting for the game to end, not downloaded, or failed (tried again later); the
cache's size on disk; and "Скачать сейчас" / "Download now" (which still waits while Hearthstone is in a game).

## Steps

The player folds a replay into steps the same way the match page does: Battlegrounds as `BattlegroundsMatchReplay`,
Constructed as `MatchReplay`. So `step` opens the same moment. For Battlegrounds this was checked against the player's
fixtures. For Constructed the fold is the same code path, but there are no shared fixtures yet.

On every new step shown the page tells its web view `{ type: 'hp-replay-step', step, turn }` (`turn`: 0 for the start
and the mulligan; the player's docs/player.md, "In the Hearthpulse app"). WPF hears it on
`CoreWebView2.WebMessageReceived`, Avalonia on `NativeWebView.WebMessageReceived`. Only the player's own server is heard
(same scheme, host and port, `ReplayPlayerView.IsOurs`). `Replay3DViewModel.ReadPageMessage` takes only that type with
whole numbers in range and sets `Step` and `Turn`, which a view can bind to. When the page goes and the `data-step`
read fails, the last step told goes back to the table. A player built before this event tells nothing: `Step` stays -1,
and the table still gets the step read off the page.

The board's steps need not be the table's one for one. When the player tells its turns (`hp-replay-ready`, below) and
the counts differ, a step goes to the same share of the same turn (the n-th turn to the n-th turn, the start to the
mulligan, the end to the last step, via `ReplayBoardMap`). In Battlegrounds, an optional `combatStep` within the
turn pins the exact start of combat. Tavern and combat steps map separately in both directions. The table keeps
working while the host checks the pack. The board opens at the latest selected frame, including a round chosen
during the check or while the page is starting. The first ready message maps the most recent table selection
to the player's step numbers. A separate end step maps to the final frame in both views. Without the turn data
the step is taken as it is. A format error belongs to that file and clears
when another game opens. An unavailable pack still requires an explicit retry.

## What the page tells

`ReplayPageMessages.Read` reads the page's messages (the player's docs/player.md, "What the host hears"; Prometeusz
149a1eb and later). Each kind has its own length limit (a step or progress message 256 characters, a card 512, an error
4 KB, a ready message 256 KB), one JSON string around a message is unwrapped (Avalonia's bridge), and a field out of
range refuses the message. Every message but the step is optional: an older player sends none of them, and the tab is
then as before.

- `hp-replay-progress {loaded,total}` (the player's five parts): a thin bar under the switch row while the board loads,
  its tip "Загружаем 3D-стол: 2 из 5" / "Loading the 3D board: 2 of 5".
- `hp-replay-ready {mode,steps,turns}`: the turn list on the switch row ("Начало", "Ход 3 · вы", in Battlegrounds
  "Ход 3 · победа" from each combat's WIN/LOSS/TIE, "Конец"), which follows the board and sends it to a turn's first
  step; and the step sync above.
- `hp-replay-card {cardId,zone,side}`: the app's own card picture (the card preview's size; the Battlegrounds render in
  Battlegrounds) at the board's left edge, or its right edge for the leaderboard. A popup, its own window, since nothing
  drawn in the app's window shows over the web view. `{cardId:null}` hides it.
- `hp-replay-error {code,detail}`: the notice for `pack-missing`, `pack-broken`, `pack-version`, `other` (above).
  `replay-unsupported` and `webgl` in the Replay tab leave the table with a line and "Retry", as when the site cannot be
  reached. `detail` goes to the log only.

The player reads replay files of at most 512 KiB gzipped. It takes Constructed files and Battlegrounds files of format
4 and up (step by step). It refuses Battlegrounds formats 2 and 3 and unknown formats, and its page then says so. The
app shows the button only for files it can play itself.

## Checks

- `ReplayPlayerServerTests` (server, routes, folders), `ReplaySitePackTests` (the site's pack and its cache),
  `ReplaySitePackPreloadTests` (the download ahead), `ReplayPageMessagesTests` (the page's messages, the step map),
  `Replay3DPageTests` (the bar, the turn list, the card tooltip, the error notices, the table's fallback, Settings),
  `ReplayEmbedTests` (the address, the tokens, the messages, the chrome, the app's keys), `Replay3DContractTests` (both
  view models, step sync both ways, the offline line and "Retry", the board's keys, the WPF window's notice),
  `LocBindingTests.Replay3D` (the Avalonia window's notice).
- Replay tab render, both UIs: `HEARTHPULSE_RENDER_ONLY=replaytab` (the visual-check skill's `--only replaytab`, with
  `--theme`). At 1000 and 1400 px wide (or `HEARTHPULSE_RENDER_WIDTH`; WPF lowers the window's 1040 px minimum for
  the run) it saves the table on the game's first attack and the board at the same step (`replaytab-<w>-table.png`,
  `-3d.png`), then a step chosen on the table and the board chosen again (`replaytab-goto-3d.png`), the board stepped
  three times by its own → key and the table chosen (`replaytab-goto-table.png`). Then the page's messages, told to the
  model as the page tells them: the card tooltip for a card on the table (`replaytab-cardtip.png`, the popup drawn
  into the shot), the load bar (`replaytab-loading.png`) and the broken site pack's notice with "Download again"
  (`replaytab-pack-broken.png`). Last Settings → Data's 3D card (`replaytab-settings.png`) and the site pack's row,
  not downloaded and downloading (`replaytab-pack-idle.png`, `-downloading.png`; the render's board reads a pack of
  its own, so the row is set for the shot). The steps read back from the page go to `replaytab.txt` and the log. WPF lays WebView2's
  own picture (`CapturePreviewAsync`) into the window's. Avalonia's headless platform has no native web view, so the
  render drives a headless Edge over the DevTools protocol at the same address, tokens and messages, and lays its
  screenshot where the view is (`HEARTHPULSE_RENDER_EDGE` names another Edge or Chrome).
- WPF render: `HEARTHPULSE_RENDER_ONLY=replay3d` with `--render-ui <folder>` on a data copy. It opens the newest
  replay's match page (`replay3d-match.png`) and its window (`replay3d-window.png`), and saves WebView2's own picture
  of the page (`replay3d-page.png`). `replay3d-server.txt` lists what the server answered for the page, the replay, the
  pack index and a wrong token.

## Third-party

The player bundles three.js (MIT). The WPF app ships the WebView2 SDK (BSD-3-Clause) and the Avalonia app ships
Avalonia.Controls.WebView (MIT). All three are in `THIRD-PARTY-NOTICES.txt`.
