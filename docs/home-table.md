# Home, Battlegrounds and a match: a table on the stage

Direction A "Table" of the December 2026 design refresh. Home opens with the board the last game ended on, not with a
banner; Battlegrounds opens with the player's strongest one ([below](#battlegrounds)), Standard and Wild with the deck
played most ([below](#standard-and-wild)), Arena with the best run ([below](#arena)), Tavern Brawl with this week's
Brawl ([below](#tavern-brawl)). A match opens on its own table ([below](#match)). History shows its games in the same
rows ([replay-library.md](replay-library.md), "Screens"). Both UIs draw the same tree: `Main/Pages/OverviewPage`, `Main/Home/BoardStage`,
`Main/Home/HomeRows`; the models are shared (`src/Hearthpulse.Presentation/Main/Home`, `MainViewModel.Home.cs`).

| Block | Content |
|---|---|
| Stage (`HomeStage`, `StageFill`) | The board, the place or the result, the hero or the deck, when and how long, the rating it left, one main button |
| Band (`HomeBand`) | The rating with its line of up to 200 games, two figures of the last 7 days (30 after a break) |
| Games (`HomeDay`, `HomeGameRow`) | The seven games before the last one by day, each with its board or cards; a day's summary counts all its games |
| Decks (`HomeDeck`) | The three decks played last, each with six cards |

## What the stage shows

| Last game | Stage |
|---|---|
| Battlegrounds | The final board (`GameRecord.FinalBoard`), up to seven tokens; the place green in the top half |
| Duos | The same, "Duos" in the caption, the top half is 1st and 2nd; the band shows the Duos rating |
| Ranked, Arena, another mode | "Win" or "Loss", the deck (Arena: the class) and the first six different cards the player played, "+N" for the rest |
| No board or no cards saved | One line that says so, never empty frames |
| No games yet | Seven waiting frames and, under them, whether the logs and the overlay are ready, the layout and the import |

The band follows the mode of the last Battlegrounds game. A player without a Battlegrounds rating whose last game was
another one sees the rank before the last ranked game.

## The main button

"Watch in 3D" when the build has the player and the game kept its replay ([replay-3d.md](replay-3d.md)). While the board
pack is not downloaded the button reads "Set up 3D": it starts the download and opens Settings, Data at the pack's card.
Without a replay the main button is "Open the game".

## Sizes

The page's own width decides: under 950 a row's caption and time share one line, under 720 (the smallest
window at 120 %, Avalonia's compact one) the table goes under the name and the stage's buttons under the hero. A board
with too little room is drawn smaller, never cut (`StripLayout`). `NarrowWindowTests` and `NarrowWindowAvaloniaTests`
read Home in each of its states (`HomeScenes`) at 1040 x 660, 100 % and 120 %, and allow no cut text.

## Keyboard

A strip is one element: it draws its tokens itself and finds the one under the pointer for the card preview. For the
keyboard it is one Tab stop (`HoverStrip.Keyboard.cs`): a small element lies over the current token, carries the focus
ring and says "Murloc, attack 4, health 3" with its place in the row. Left, Right, Home and End move it, the card opens
beside it, Esc puts the card away, Enter or Space on a row's token opens the row.

A match opened on Home goes back to Home (`MainViewModel.LeaveMatch`; the Back button says so), to the row it was opened
from, also when the games were read again meanwhile. A deck opened on Home still goes back to its Standard or Wild list.

The token whose card is open, by the pointer or the keyboard, stands 4 px above its row (`HoverStrip.Lift.cs`,
`Motion.Fast` up, `Motion.Settle` down); nothing moves with motion off, and no frame is asked for at rest.

## Battlegrounds

`Main/Pages/BattlegroundsPage`, `Main/Stats/BattlegroundsStatsView`, `BattlegroundsRows`. The mode and the period stand on
top; everything under them follows both. The model of a stage is shared with Home (`StageViewModel`: `HomeBoard`,
`BgBoard`).

| Block | Content |
|---|---|
| Stage | The board with the most attack and health together (`BattlegroundsStats.StrongestBoard`, the later of two equal ones), its game, "Watch in 3D", "Share", "Open the game". Without one it says why: no games yet, none in the period, no board kept |
| Rating (`BgOverview.Rating`) | The rating after the last of the games, its record (in a period: its highest), what the games changed, the line with a card for each game |
| Places (`BgOverview.Place`, `PlaceLane`) | The average place and the share of the top half; a lane for each place |
| Heroes (`BgHeroPerf`) | A cell a hero: games, rating won, average place and the difference to the community's; "All columns" shows the table with fights, places and pick rate |

A place's lane is a bar as long as its share of the games, the heroes of its latest games standing on it
(`PlaceLaneGeometry`): while the most common place fits a portrait a game, every game has one; past that the length keeps
the share and the newest games stand on it. A hero opens its game, and Back returns here. A lane is one Tab stop with
arrows inside, like a row of tokens; an empty one is none.

Under 720 of the page's own width the places go under the rating; a line holds 3 heroes, 2 under 950, 1 under 720.
Avalonia's compact window has no table of all columns.

Render group `battlegrounds` (both UIs): `main-battlegrounds`, `-full` (the whole page), `-columns` (the table), `-lane`
(the card of a hero on a lane).

## Standard and Wild

`Main/Pages/ConstructedPageView`, `Main/Stats/ConstructedStatsView`, one page for a format. The period stands on top;
everything under it follows it, the decks and their records too. A deck's own page shows all its games.

| Block | Content |
|---|---|
| Stage (`CtBoard`, `HomeDeck.StageOf`) | The deck with the most games of the period: its win rate, record and six cards, "Open the deck". Without one it says why: no decks yet, none in the period |
| Figures (`CtOverview.Figures`) | The rank and the best one, the win rate, a streak of two and more, the turns of a game. A figure the games do not tell is left out |
| Decks (`DecksShown`) | Home's deck rows, the last played first: five, the rest under "All decks" |
| Rank | The line of the rank over time, or the reason there is none |
| More | The win rate going first and on the coin; classes, opponents, archetypes, length in pairs of tables |

`DeckFamilies.In` cuts the decks to the period's games. Render group `mystats` has the whole page
(`main-constructed-full`), `pages` with `HEARTHPULSE_RENDER_PAGES=Standard,Wild` the window.

## Arena

`Main/Pages/ArenaPageView`, `Main/Stats/ArenaStatsView`; models `MainViewModel.ArenaPage.cs`, `Stats/ArenaOverview.cs`. The
two Arenas and the period stand on top, everything under them follows both ([arena-draft.md](arena-draft.md)).

| Block | Content |
|---|---|
| Stage (`ArenaBoard`) | The best run: most wins, then fewest losses, then the latest. Its score where a game has its place, the six cards its deck is known by. A run has no page, so there is no button (`HomeStage.CanOpen`) |
| Figures (`ArenaOverview`) | The runs, the wins of a run, the win rate, the rewards entered |
| Runs | Five at first, all of them by the button; a trophy at the win limit, winning runs and 7 or more in gold; the rewards chip opens its editor in the row |
| Deck score, class win rates | As before, without frames; the classes as cells (`ClassCells` / `ClassCell`) |
| "More" | Your classes and the opponents' |

## Tavern Brawl

`Main/Pages/BrawlPageView`, `Main/Stats/BrawlView`; what stands in it: [brawl.md](brawl.md). It has no game to put on the
stage: the week's name, its rules and the article's cover stand there, without an article the Brawl's own art. The decks
are Home's deck rows with a button that copies the code (the glyph alone under 950), so a row has no hover of its own. Your
classes and everyone's are cells like Arena's.

## A deck and a card

The deck page (`DeckDetailsView`, `DeckDetailsViewModel.Stage`) and the card page (`CardPageView`, [card-page.md](card-page.md))
stand in the window's own scrolling pages `PageDeck` and `PageCard`, so the window lays their light behind them, as a match's.

- The deck's stage: the cards the list is known by, the win rate as the place (muted under five games), the hero, the name,
  the class, format, versions and meta archetype, when it was last played, the games and the record. Its buttons: the
  pencil (rename, over the versions) and the deck's picture, the one main button.
- Under it the figures (turns of a game, against the meta archetype, going first, on the coin), a chosen matchup's name with its
  cross, "More" (win rate over time, results by length), the matchups that filter the page beside the list with its curve and
  the collection's block, the versions, the mulligan and card tables, the games. No frames and no lines between rows.
- The card: as the game draws it, 240 wide (200 on a narrow page), beside its name, facts and text; its numbers are figures.

## Match

`Main/Match/MatchView`, `MatchHead`, `MatchRibbon`, `MatchTabs`. What the replay may show and how it plays:
[match-replay.md](match-replay.md).

| Block | Content |
|---|---|
| Head | Back, the place or the result, the hero or the classes, when and how long; the star, "Share" (a menu), "Watch in 3D" |
| Tabs | Replay, Decks, Analysis; Battlegrounds Replay, Rounds, Lobby. On the Replay tab also the previous and the next game, and whose side is at the bottom |
| Table | The step on the page's own light, no card round it. Battlegrounds has the lobby in a row over it |
| Turns (`MatchRibbon`) | A portrait a turn: the hero fought, the result under it. Rows of equal length, 58 a turn at most and 40 at least (`MatchRibbonLayout`) |
| Player, events | The timeline, the buttons, bookmarks; then what happened, line by line |
| Other tabs | Headings and rows with a line between them, on the page itself; two blocks side by side from 760 |

At 1260 x 840 the table starts right under the tabs and is whole on the screen. By the page's own width: events stand
beside the table from 1240; between 720 and 950 "Share" keeps only its icon; under 720 the head's buttons get a line of
their own. A click on the table or a turn leaves the page scrolled where it was.

Render group `matchpage` (both UIs, at `HEARTHPULSE_RENDER_WIDTH` / `HEIGHT`): `main-match-page-ct`, `-ct-decks`,
`-ct-analysis`, `-bg-heroes`, `-bg-tavern`, `-bg-attack`, `-bg-death`, `-bg-duos`, `-bg-rounds`, `-bg-lobby`, `-nofile`.

## Cost

`tools/Hearthpulse.Bench`, Release, 3 runs each beside the Home before it (da8c2ac7), run in turns, 2026-12-22. `home`
(3000 games; WPF with `HP_BENCH_ONSCREEN=1`), milliseconds:

| | WPF before | WPF now | Avalonia before | Avalonia now |
|---|---|---|---|---|
| Rows with the history shown | 311-366 | 313-382 | 608-628 | 538-571 |
| Everything drawn, the boards too | 341-387 | 526-571 | 608-628 | 700-797 |
| Longest wait of input meanwhile | 124-198 | 149-222 | - | - |
| Battlegrounds opened next, with its stats | 553-662 | 539-624 | 952-1146 | 839-1063 |

`startup` and `ram`, WPF: first frame 1.41-1.58 s before, 1.45-1.50 s now; working set 187-214 MB and 179-183 MB; first
opening of History 252-278 ms and 185-198 ms; Home again 3-4 ms in both.

- The page comes first, the boards after it: a strip (`HoverStrip`) takes its room at once and draws at background
  priority, row by row, so nothing moves and input goes between the rows.
- Portraits are scaled and masked on a worker thread (`TokenPortraits.PrepareAsync`; WPF in plain pixels,
  `PixelScaler`, because every `RenderTargetBitmap` waits for the render thread).
- WPF draws the numbers from one outline per digit (`TokenPainter.GlyphOf`): laying out 92 numbers as text took 70-120 ms.
- About one WPF run in three draws the last boards 0.2-0.4 s later, with input waiting up to 0.3 s: a fade makes WPF wait for its
  render thread, which waits for the graphics card (`PresentWithD3D`). The old Home did it too, less often.
- `ram`'s "open Battlegrounds" depends on whether My stats, built on a background thread, arrive before the page's first
  layout: 0.1-0.2 s without them, 0.5-0.6 s with. `home` waits for them.
- Battlegrounds, `library` with `HP_BENCH_PAGE=battlegrounds`, 3 runs in turns, milliseconds (before the new page
  d44b8a8d / the new page a5d0b300 / with the pictures, 2026-12-25). Avalonia, a scrolled step: median 6.5-7.9 / 11.1-14.8 /
  7.2-8.4, 95th 11.8-12.8 / 18.7-21.0 / 8.6-15.9; opened 650-782 / 377-416 / 390-465. WPF, a step 0.6-0.9 / - / 0.3-0.4;
  opened 445-563 / - / 96-343, the spread is My stats arriving before or after the first layout, as above.
- Avalonia draws the whole window again for every scrolled step when there is no graphics card (and in the bench). So the
  Battlegrounds page keeps as pictures (`BitmapCache`) what is dear to draw: the stage's light, the strongest board (Home's
  too), the rating line, each hero's portrait. Not the text, which a picture smooths in grey. `KeptPicturesTests` compares
  the pictures with what they keep. A cached `BgPlaceLanes` brought nothing.
- A match, `library` with `HP_BENCH_PAGE=match`, 3 runs, milliseconds (93077424 / the new page, 2026-12-25).
  Battlegrounds opened: WPF 783-866 / 427-471, Avalonia 558-651 / 519-610. A step, median: WPF 3.7-4.1 / 3.1-3.5,
  Avalonia 13.8-16.3 / 17.1-19.5 (the whole table is on the screen now, half of it was under the fold). A Constructed or
  Arena step: WPF about 6 in both, Avalonia 38-40 / 15-16. Scrolled, median: WPF 0.4 / 0.3-1.1, Avalonia 10.8-13.9 /
  7.2-8.8. In Avalonia the portraits of the lobby and the turns and each minion are kept as pictures.
- Standard, `library` with `HP_BENCH_PAGE=Standard`, 3 runs in turns, milliseconds (93077424 / the new page, 2026-12-25).
  Opened: WPF 131-222 / 96-269, Avalonia 145-150 / 121-124. The period changed to 30 days: WPF 14-15 / 24-26, Avalonia
  51-52 / 65-74 (the decks and the stage follow the period now). A scrolled step, median: WPF 0.15 / 0.14, Avalonia
  8.8-9.1 / 10.2, its 95th 15.6-25.2 / 12.0-12.4. Private memory after it: WPF 227-242 / 231-241 MB, Avalonia
  194-196 / 202 MB. The bench takes no pointer input on the page: a tool tip opened under the real pointer cost 0.4 s.
- Arena and Tavern Brawl, `library` with `HP_BENCH_PAGE=Arena` / `Brawl`, 3 runs in turns, milliseconds (93077424 / the
  new pages, 2026-12-25). Arena opened: WPF 232-252 / 94-203, Avalonia 247-259 / 164-167; the period changed to 30 days:
  WPF 18-24 / 10-12, Avalonia 53-55 / 31-38. A scrolled step, median: WPF 0.14 in both, Avalonia 5.7-5.8 / 5.7-6.3, its
  95th 11.6-18.1 / 6.3-6.9. Brawl (the bench has no network, so no article and no decks) opened: WPF 52-170 / 28-253,
  the art's decoding in it or not, Avalonia 99-113 / 74-87. Private memory is the same within 10 MB.
- Before the cards of the stage and of the runs were kept as pictures, a scrolled Arena step took Avalonia 9.5-11.0 at the
  median and 15.9-29.1 at the 95th: each frame scaled the art down again.
- Tried and dropped: `PageRowsPanel` for the ten rows saves 0.2 s, but keeps the tallest row's height when the page turns
  narrow.
