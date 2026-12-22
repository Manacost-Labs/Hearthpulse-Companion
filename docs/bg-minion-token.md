# Board minion token

One control, `MinionToken` (WPF `src/Hearthpulse.App/Overlay/MinionToken.cs`, Avalonia
`src/Hearthpulse.UI/Overlay/MinionToken.cs`), draws minions in Battlegrounds, Standard, Wild and Arena. It is bound
to a `MinionFace` (`src/Hearthpulse.Core/Battlegrounds/MinionFace.cs`): card id, attack, health, golden, base stats from
the card data, damaged, marks, tier. The opponent popup (`lobby-popup`) shows it at 88 x 120; the match page uses the
same control at other heights (TASK-2026-12-05-bg-board-tokens).

## Geometry

Everything is drawn in units of an 88 x 120 cell, scaled by `ActualHeight / 120`; the control takes any size with that
aspect. Boxes live in `src/Hearthpulse.Presentation/Overlay/TokenGeometry.cs` and are the numbers
`tools/bgtokens/cut_keyword_effects.py` prints for the pictures it cuts into `Assets/BgKeywords` of both UIs.

The portrait follows the owner's buildbgframe technique (rules only, none of its code, sprites or fonts):

- The mask is the frame's own slot: a 4-connected flood fill from the slot's middle (frame pixel 132, 186) over pixels
  with alpha 145 or less, grown 2 pixels each way so the art runs under the rim. `--masks` writes
  `portrait-mask.png` / `portrait-mask-golden.png` and prints the slot's bounds, which are `TokenGeometry.Aperture` /
  `GoldenAperture` (15.33, 23.33, 57.33 x 77.67 units). Re-run it after any new cut of the frames;
  `MinionTokenFrameTests` fails when the masks and the frames disagree.
- The art (CardArt's portrait, white margins already trimmed by `ArtTrim`) fills the slot plus `ApertureMargin` (1 unit)
  each side, scaled to fill, centred at 0.50 across and 0.46 down: `TokenGeometry.ArtSource`.

## Layers

Both renderers follow [Mino](https://github.com/Manacost-Labs/Mino/tree/d41c9cb3257bc541296fea0210f6d4a3365e287e)'s
layer order in `TokenGeometry.PartsOf`. Above Taunt come the portrait, normal or golden frame, Stealth, Windfury
or Mega-Windfury, Divine Shield, Reborn, legendary dragon, Frozen, Immune, Silence and Elusive. The lower rim fits
one icon. Poisonous or Venomous takes priority over Deathrattle, then the trigger lightning bolt. The Tavern tier
and stats go on top. The tooltip and accessible name retain the other keywords.

`MinionFaces.Build` reads rarity and printed Deathrattle, Trigger, Elusive and Immune from the card data.
Silence suppresses printed abilities. Live marks depend on the tags available in the board snapshot or replay.
Standard, Wild and Arena keep their attack and selection rings on the parent cell. Replays with sleep data can
also show Zzz, with a localized description for screen readers. Dormant has its own keyword.

## Numbers

- `StatNumber.Short`, one rule for the whole app (the replay library's board too): whole up to 999, then the language's suffix
  (English `k`, `M`, `B`; Russian Cyrillic `к`, `М`, `Б`, keys `Overlay.Stat.*`; owner, 2026-12-09), one decimal while
  the whole part is one digit, rounded to the nearest with halves up in decimal (1383 is "1,4к" in Russian and "1.4k" in
  English, 1950 "2k", 999 500 "1M"). The exact number stays in the
  accessible name and the tooltip.
- Colours by `StatTone`: `KeywordStatPlain` as printed (or a card missing from the data), `KeywordStatBuffed` above the
  card's base, `KeywordStatDamaged` for damaged health (stronger than buffed); outline `KeywordStatOutline`, never under
  2 screen pixels (`TokenGeometry.NumberOutlineAt`). The keys start with `Keyword`, so no theme recolours them.

## Portrait cache

`TokenPortraits` (one per UI) composes the masked portrait once per `(card id, golden)` on the UI thread, at 2 pixels a
unit over `TokenGeometry.PortraitBox` (the slot plus `ApertureMargin`, one unit each side, so the mask grown past the
slot is covered), from art CardArt already holds in memory; at most 128 are kept, the one used longest ago
goes first. Drawing a token never decodes art or builds a mask. Until the art is in memory the slot is filled with
`Surface4` through the same mask, and the token draws again when CardArt delivers it (posted to the dispatcher: art
already on disk ends the load inside the draw that asked for it). Avalonia disposes an evicted portrait's surface once
that pass is over.

## History

Each board fits seven 64 px tokens in 53 px slots. The smaller tokens enlarge the two crystals about their number
centres and scale the outlined text separately. Their exact values and recorded keywords remain available to screen
readers and on hover. A saved board fills in for a missing replay (see [Replay library](replay-library.md)).

WPF keeps the viewport only, so a hidden game does not request its seven portraits. The number cache holds a single
path per stat to avoid rebuilding figures as the list recycles rows. Avalonia keeps a bitmap of each visible strip
between scroll frames. A new board or arriving art invalidates it. Both lists are covered by `HistoryTokenScrollTests`.

For a repeatable comparison, close the game, set `HEARTHPULSE_DATA` to a data copy without `account.dat`, and run
`Hearthpulse.Bench.exe library --rounds 3` from the Release build, once per UI (`HP_BENCH_UI=wpf`, `avalonia`). It opens
History in the main window on the copy's own games: the cards built, the first opening, a mode filter, then the list
scrolled down and back in 48 px steps (timings, UI-thread allocations, peak rows) and the memory after each. Run it once
before measuring, so that the art is in the copy's cache.

## Assets

All in `src/Hearthpulse.{App,UI}/Assets/BgKeywords`, the same bytes in both UIs, sources and dates in
`THIRD-PARTY-NOTICES.txt` ("Battlegrounds minion tokens"). `deathrattle.png` is cut from the wiki's
`Loot_Hoarder_screenshot.jpg` (`--deathrattle <folder>`); the masks come from the frames. The client's own files (the
Belwe font, the wind textures) and HearthSim's Joust sprites are not used (owner, 2026-12-05).

The dragon in both finishes, two wind effects, ice, immunity, silence, Elusive and lightning are original
drawings. Run `python tools/bgtokens/draw_token_effects.py` with `resvg-py==0.5.0` to regenerate the nine PNGs
at three pixels per unit for both UIs. Reborn uses the existing wiki cut.

## Checks

`TokenGeometryTests`, `TokenPortraitCacheTests`, `MinionTokenFrameTests`, `LobbyPopupTests` (Presentation.Tests);
`StatNumberTests`, `LocBindingTests.BgBadges`, `BgBadgesMarkupTests`, `ThemeContrastTests` (Hearthpulse.Tests). Render
group `bgtokens` draws `bg-tokens.png`, the twenty-four cases at 120, 96 and 76 high; `lobbypopup` draws
`overlay-popup-tokens-*`.
