# 3D replay (match page → "3D replay")

The match page's "3D replay" button plays the game's replay file in the hearthpulse-replay player: the Hearthstone
board, card frames and models, right in the Replay tab or in a window of its own, starting from the step on screen.
Both UIs have it. The window
shows the player's page in the system web view. "Open in browser" shows the same page in the default browser.

## Pieces

| Piece | Where | Shipped |
|---|---|---|
| The player (page, scripts, three.js) | hearthpulse-replay `packages/player/dist`, copied to `replay-player\` next to the app | yes, in every build that had the dist |
| The asset pack (board, frames, models) | built from the player's own Hearthstone files | never |
| Card art | HearthstoneJSON CDN, loaded by the page | no |
| The local server | `Core/Replay3D/ReplayPlayerServer*.cs` | yes |
| The windows | `App/Main/Match/ReplayPlayerWindow.xaml`, `UI/Main/Match/ReplayPlayerWindow.axaml` | yes |
| View models | Presentation `Main/Match/Replay3DViewModel.cs`, `MatchViewModel.Replay3D.cs`, `MainViewModel.Replay3D.cs` | yes |

## Build

`src/ReplayPlayer.targets` (imported by Hearthpulse.App and Hearthpulse.Desktop) copies the player's dist into
`replay-player\` on build and on publish. By default the dist is the sibling checkout
`<repo>\..\hearthpulse-replay\packages\player\dist`; `-p:HpReplayPlayerDist=<folder>` names another one. Without an
`app.html` there, the app builds as before, without the player: the host does not start the server, the match page has
no button, and Settings has no card. The build logs this at low importance.

The installers pack the whole publish folder, so they carry `replay-player\` with no change of their own.
`release.yml` checks out the player's repository (`Manacost-Labs/Prometeusz`, its `main`; public now) with the run's
own token, or with the `PROMETEUSZ_TOKEN` secret when it is set (a fine-grained token, Contents: read on that
repository; needed only if the repository is made private), builds it with Node 22 and hands its dist to the build as
the `HpReplayPlayerDist` environment variable. When the repository cannot be read, the release is built without the
player and the run shows a warning. `ci.yml` does not build the player: its tests cover the app without it.

## Folders

- Player: `HEARTHPULSE_REPLAY_PLAYER`, else `replay-player` next to the app. The folder must have `app.html`.
- Pack: the folder chosen in Settings → Data → 3D replay (`AppSettings.ReplayAssetsDir`), else `HP_ASSETS_DIR`, else
  `replay-assets` in the data folder. The first of these with a `current.json` is used. All of them are looked up again
  on every request, so a pack built or chosen while the app runs works at once ("Check again" in the window).

Build the pack in the hearthpulse-replay checkout with Hearthstone and Battle.net closed:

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
(`ReplayPlayerView`, the view the window uses) takes the place of the table of steps, 16:9 at the page's width, opened
at the step on screen. The choice stays for the next game opened. Back on "Table", the view reads the player's
`data-step` before its web view goes (`Replay3DViewModel.ReportStep`), and the table opens at that step. The table
lets the page go, with its GPU work.

- WPF: the WebView2 is a native window, drawn over WPF. It is clipped to the page's scroll viewer by hand
  (`SetWindowRgn`), so it scrolls with the page and never covers the header.
- Avalonia: `NativeWebView` in the same place.
- The bar above the page has "Open in a window" for a second screen, and "Open in browser".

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

## Settings

Settings → Data → "3D replay" shows only when the app has the player. "Choose folder…" picks the pack (a folder
without `current.json` is refused with a line), "Find automatically" forgets the choice, and the line under them says
which pack is used or why none was found.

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

The player reads replay files of at most 512 KiB gzipped. It takes Constructed files and Battlegrounds files of format
4 and up (step by step). It refuses Battlegrounds formats 2 and 3 and unknown formats, and its page then says so. The
app shows the button only for files it can play itself.

## Checks

- `ReplayPlayerServerTests` (server, routes, folders), `Replay3DContractTests` (both view models, the WPF window's
  notice), `LocBindingTests.Replay3D` (the Avalonia window's notice).
- WPF render: `HEARTHPULSE_RENDER_ONLY=replay3d` with `--render-ui <folder>` on a data copy. It opens the newest
  replay's match page (`replay3d-match.png`) and its window (`replay3d-window.png`), and saves WebView2's own picture
  of the page (`replay3d-page.png`). `replay3d-server.txt` lists what the server answered for the page, the replay, the
  pack index and a wrong token.

## Third-party

The player bundles three.js (MIT). The WPF app ships the WebView2 SDK (BSD-3-Clause) and the Avalonia app ships
Avalonia.Controls.WebView (MIT). All three are in `THIRD-PARTY-NOTICES.txt`.
