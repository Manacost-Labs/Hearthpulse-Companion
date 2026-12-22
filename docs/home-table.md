# Home: the last game's table

Direction A "Table" of the December 2026 design refresh. Home opens with the board the last game ended on, not with a
banner; the other pages keep theirs. Both UIs draw the same tree: `Main/Pages/OverviewPage`, `Main/Home/BoardStage`,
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

The page's own width decides: under 950 a row's caption and time share one line, under 720 (Avalonia only) the table
goes under the name and the actions wrap. A board with too little room is drawn smaller, never cut (`StripLayout`).
A strip is one element: it draws its tokens itself, finds the one under the pointer for the card preview, and tells a
screen reader the row's names.
