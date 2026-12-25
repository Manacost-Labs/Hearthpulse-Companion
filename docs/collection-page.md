# Collection page

The player's own collection as a page of the main window in both apps (task `TASK-2026-11-19-collection-achievements-wrapped`,
package P2): every card with the copies owned (the card browser, since 2026-12-21), how full each expansion is and the
dust to complete it, the hero skins by class, the coins and the card backs. It sits in the sidebar's "Library" group
under History, with Achievements and Recap after it; the three library pages have no Ctrl+digit
(`MainViewModel.NavDigitPages`: Ctrl+1…8 stay as they were, Ctrl+8 is Settings).

Data: the collection read from the game client (`docs/collection.md`, `GameSession.Collection`) and the card backs and
coins (`GameSession.Cosmetics`, `docs/collection-cosmetics.md`), both kept only on this machine. The page sends nothing
about them anywhere; the card browser downloads only public card data (names of the other language, card renders).

The page is laid out as Home is ([home-table.md](home-table.md)), on its own light: the tabs, then what is owned of the
shown tab as large figures with one thin bar, then the status line; below the light the tab's search, filters and content
with no frames round them (`CollectionStage`, `CollectionBody` in WPF).

## Tabs

| Tab | Source | What it shows |
|---|---|---|
| Cards (`Cards`), first and opened by default | collection + card data | The card browser (below): every collectible card of the format with the copies owned, its filters and the sum of the selection. |
| Expansions (`Sets`) | collection + card data | The filter's sum (playable %, unique, dust to complete; golden once verified), a wide bar, then one tile per set, newest first: name (`CardSets.DisplayName`), percent of the playable copies (rounded down: 100 % only for a complete set), its bar, "Playable x/y", "Unique x/y", the dust line ("N dust to complete" with the "estimate" mark when the game hands out some missing cards; "Set complete"; "Only cards you can't craft are left"), "N copies can't be crafted", and Common/Rare/Epic/Legendary with name, colour, bar and "x/y" (FREE cards count in the sums, without a cell). Filter: Standard (default), Wild (Standard + Wild), All (Classic too); the group's name shows on a tile only under Wild and All. |
| Hero skins (`Skins`) | collection + card data | Chips "Class · owned/all" in the game's order (Death Knight first), "Owned: x of y" over all classes, then one class at a time: its hero's portrait, name, "x of y", bar, and its skins (owned first, then by name), each with its art by the card data's id (never an id from the collection; the full card on hover) and "Not owned" under a missing one. |
| Coins (`Coins`) | cosmetics + card data | "Owned: x of y" with a bar and every coin: favourites, the other owned, the rest. Art comes from the coin's card (`CardDb.Get(CardDbfId)`); its name only where it tells the coin apart (most coin cards are named just "The Coin"), else the client's name of the cosmetic; without that card the client's name and a placeholder circle. |
| Card backs (`Backs`) | cosmetics | "Owned: x of y" with a bar, chips by `CardBackCategory` in its order (None and unknown numbers together as "Other", last; empty groups left out), one group at a time. A back has no art in any open source: the tile is a double frame over the theme's motif with a medallion (80 px, a gold edge of its own shape) whose lobes (9, 4, 12, 6, 5, 8 by id mod 6) and turn (id mod 8 × 11.25°) come from its id, the motif behind it turned four times as far, and the group's glyph; the lock or heart badge stays at full strength over a dimmed frame; name and description in the tip and the accessible name. |

A missing tile shows its art at 40 % with a lock badge and says "Not owned" in words; a favourite has a heart badge and
"Favourite" in the tip and the accessible name. Names from the client (card backs, coins without a card) show in the
client's language as read.

Set symbols (2026-12-17, owner's request): each set tile shows the game's expansion symbol, 24 units at 90 %, left of
its name (dimmed with saved data like the bars). They are Blizzard artwork as hs-manacost.ru publishes it, supplied by
the owner and bundled like the mode icons (`Assets/SetSymbols` in both UIs, 64 px, hs-manacost's names kept;
`THIRD-PARTY-NOTICES.txt`, `docs/data-permissions.md`): `SetSymbols` (Core/Cards) maps the card data's set code to the
name (`GVG` → `gvgicon`) and each UI's `Infrastructure/SetSymbol` reads the picture once and keeps it. Nothing is
downloaded. Without a symbol (BRM and WONDERS have none, an unknown code) the image stays hidden and the tile shows its
name alone, as before. The page has no set header, so there is no larger symbol.

## Card browser

Owner's request 2026-12-21: "I can't see which cards I have and which I don't". `CollectionCards.Build` (Core) counts
every collectible card of the card data once per collection and card data, with the sets on the pool thread: hero skins
and the hidden old Core printings are left out as on the sets tab; the printings the card data joins
(`CardDb.Printings`, `countAsCopyOfDbfId`) count together, as a deck counts them (`DeckCost`), each printing still shown
as a card of its own set. Order: class in the game's order (Death Knight first), neutral last, then cost, then name.

- Tile: the card render 172 x 244 (148 x 208 in the compact window; `CardRender`, the loader used as it is) over a plain tile with the card's name until it loads,
  and under it a pill "×1" / "×2": the copies a deck can use, any finish (a legendary at most ×1). A card not owned has
  no pill and is drawn at 40 % (`NotOwnedOpacity`), times the saved-data dim. The tooltip and the large card on hover
  are the other pages' (`CardPreview`): "2 of 2 owned", or "Not owned · craft for 400 dust" / "· can't be crafted".
- Filters: All / Owned / Missing (fewer copies than a deck holds: none, or one of two, so a card owned once of two is
  in both; owner, 2026-12-21); the page's format (Standard, Wild, All - the same choice as the sets tab's filter);
  class (a multi-class card is found under each of its classes, from the card data's `classes`); expansion (the format's
  sets, newest first, with their symbols); mana 0-6 and 7+; rarity; name words. A search word must be found in one of
  the card's names: the card data's own and, once loaded, the other of English and Russian
  (`CardNames.LoadAsync`: HearthstoneJSON `v1/latest/{locale}/cards.collectible.json`, kept as
  `cache/card-names.{locale}.json` and asked again after two days; without it only the card data's names are searched).
  Case, "ё"/"е" and punctuation do not matter. "Reset filters" clears the browser's own filters; the format stays.
- Sum of the selection (the ownership filter aside): "In your collection x of y" with the cards missing, and the dust
  for the missing copies (cards that share printings count once; the "estimate" mark when the game also hands out one of
  them; "N copies can't be crafted" for the rest), a bar, then "N cards" shown. Filters that leave nothing say so under
  the filters, which stay usable.
- Without a collection the tab says where the cards come from: `Cards.Empty.None` (start Hearthstone while Hearthpulse
  runs and open the Collection) or, with Hearthstone running, `Cards.Empty.NotRead`; the other states are the page's.
- The grid (`CardGridPanel`, one per UI) has as many columns as 188 px fit (five at 1260, four at 1040; 164 in the compact window) and keeps the height of every row, so the page
  scrolls as with the whole grid; it builds the rows in sight and one more each side in the layout pass, a screen more
  each side in 12 ms slices at background priority, and lets go of the cells more than two screens away. A cell asks for
  its render only after 120 ms on screen (`CardGridPanel.Card`), so a fast scroll through thousands of cards downloads
  nothing for the cells it passes. The list given to the grid is replaced only when the cards shown change.

Golden copies: shown only once the split by finish is checked against the game (`CollectionFinish.GoldenVerified`,
`docs/collection.md`). The render scene turns them on for its `-golden` frame through the internal
`MainViewModel.CollectionGoldenShown`, never a setting.

## States

Each tab has the status line of its source under the tabs (`LibraryStatus`, template `LibraryStatusLine` in
`Main/Pages/LibraryLook`): "Read from the game today at 14:05." for data from the running client; a saved copy names
its full date in the line (no separate mark since 2026-12-08: it repeated the line) and dims the pictures (bars, art, medallions) to
`DeckBuildView.SavedOpacity`, never the words. With no data there is no line, only the tab's empty state; no tab ever
shows "0 of 0".

| State | Expansions / Hero skins | Coins / Card backs |
|---|---|---|
| No data, Hearthstone not running | `Empty.None` | `Empty.NoCosmetics` |
| No data, Hearthstone running | `Empty.NotRead` | `Empty.CosmeticsNotRead` |
| No data, Hearthstone running, its reads keep giving nothing (`GameSession.CollectionReadFailing` / `CosmeticsReadFailing`) | `Empty.ReadFailing` | `Empty.CosmeticsReadFailing` |
| No data, a system without the read | `Empty.Unsupported` | `Empty.CosmeticsUnsupported` |
| No data, reading the client turned off (Settings → Data) | `Empty.Off` | `Empty.CosmeticsOff` |
| Saved (not running / running / no read) | `Status.Saved` / `Status.SavedNotRead` / `Status.SavedUnsupported` | `Status.Saved` / `Status.CosmeticsSavedNotRead` / `Status.SavedUnsupported` |
| Saved, reading the client turned off | `Status.SavedOff` | `Status.SavedOff` |
| Saved, Hearthstone running, its reads keep giving nothing | `Status.SavedReadFailing` | `Status.SavedReadFailing` |
| Confirmed | `Status.Confirmed` | `Status.Confirmed` |
| Card data not loaded (or without hero skins) | `Empty.NoCards` | coins: client names, no art |
| First count running | `Loading` | - |
| Count failed (logged) | `Failed`; the next change counts again | - |
| Filter without sets | `Empty.Filter` (the filter stays to pick All) | - |

The Cards tab follows the Expansions column, except its own words for the first two states (`Cards.Empty.None`,
`Cards.Empty.NotRead`) and filters that leave no card (`Cards.None`, under the filters).

Hearthstone starting or closing changes the texts at once (`RaiseCollectionStatus`).

## Behaviour and load

- The cards, sets and skins are counted on a pool thread (`CollectionCards.Build`, `ExpansionCompletion.Build`,
  `HeroSkins.Build`) once per collection and card data, when the page is shown; a newer count replaces an older one by
  its number, and the old numbers stay on screen until then. A change while the page is hidden waits for its next
  showing. Names of the other language that arrive later are keyed on the pool thread too.
- Only the shown tab's rows are built; skins and card backs one class or group at a time; the card grid only near what
  the page shows.
- Measured 2026-12-21 (WPF, `Hearthpulse.Bench pages` with `HP_BENCH_LIBRARY_ONLY=1`, Release, the owner's collection,
  three runs on the 16-core PC while other sessions built): the Cards tab opens on Standard (1 328 cards, the count
  included) in 229-313 ms until input is handled; All (about 6 900 cards, a grid 285 547 px tall) 91-111 ms; Missing
  38-43 ms; a search 48-66 ms; Reset 42-57 ms; to the end of All and back 30-40 ms. Input never waited, and the window
  kept 1 300-1 400 visuals whatever the list.
- A language switch rebuilds the set names, groups, captions and states (hook `RebuildCollectionPage`); card names
  follow after a restart, as everywhere.
- The tab views reveal themselves on show (`Motion.RevealOnShow`); nothing else moves.

## Code

| Part | Where |
|---|---|
| Core | `Core/Collection/CollectionCards.cs` (the cards with their copies, query, sum, search keys), `Core/Cards/CardNames.cs` (names of another language) |
| View model | `src/Hearthpulse.Presentation/Main/MainViewModel.CollectionPage.cs` (frame, states, sets, skins), `MainViewModel.CollectionCards.cs` (card browser), `MainViewModel.CollectionCosmetics.cs` (coins, card backs), rows `CollectionPageRows.cs`, `CollectionCardRows.cs`; hooks `MainViewModel.LibraryPages.cs` |
| Views | `Main/Pages/CollectionPage.xaml(.cs)` (WPF), `Main/Pages/CollectionPage.axaml(.cs)` (Avalonia), the grid `Controls/CardGridPanel.cs` in each UI; common look `Main/Pages/LibraryLook.xaml` / `.axaml` |
| Hosts | `App.Cosmetics.cs`, `AppHost.Cosmetics.cs` (`GameSession.CosmeticsChanged` → `MainViewModel.SetCosmetics`); `MainViewModel.LoadCardNames` set in `App.xaml.cs` / `AppHost.cs` |
| Texts | `Localization/Strings/{en,ru}/collectionpage.json` (`CollectionPage.*`), `collection-browser.json` (`CollectionPage.Cards.*`), set names `cardsets.json` |
| Set symbols | `Core/Cards/SetSymbols.cs` (codes → names and asset paths), `Assets/SetSymbols/*.png` and `Infrastructure/SetSymbol.cs` (load, attached property) in each UI |
| Tests | `SetSymbolsTests`, `CollectionCardsTests`, `CardNamesTests`, `CollectionPageViewModelTests`, `CollectionCardBrowserTests`, `CollectionPageLayoutTests` (Headless), `CardGridPanelAvaloniaTests`, `CollectionPageContractTests` (both VMs, the WPF page), `CardGridPanelTests` |
| Render | `HEARTHPULSE_RENDER_ONLY=collectionpage` (`DevRender.CollectionPage.cs`, `OffscreenRenderer.CollectionPage.cs`): the data copy's own files for the tabs (the card browser in window frames `main-collection-cards*`), made-up `CosmeticsScene` for the states; not in the baseline loop |
| Bench | `Hearthpulse.Bench pages` with `HP_BENCH_LIBRARY_ONLY=1`: steps `Collection/Cards/*` (open, format, missing, search, reset, scroll to the end and back) |
