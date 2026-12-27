## Hearthpulse 0.16.0

### Что нового
- На вкладке «Раунды» нажмите «Показать в реплее». Откроется начало боя в выбранном режиме. По умолчанию это «Таблица». Выберите «3D-стол», чтобы посмотреть бой на доске.
- В Дуо переключайтесь на доску напарника. Если сохранился только снимок до боя, плеер так и покажет. Передачи карт видны, когда их подтверждает запись.
- В библиотеке выберите фильтр и нажмите «На сайт». Проверьте число реплеев перед публикацией. Очередь можно остановить. Ссылки действуют до 180 дней. Каждый, у кого есть ссылка, увидит и записанную доску напарника.
- В новом интерфейсе появились темы, вход по коду и подробности обновления. Симулятор точнее учитывает магнетизм, перерождение и многослойные щиты.

### What's new
- Open a recorded fight from Rounds, switch between the 3D board and the table, or inspect a Duos partner's board and confirmed transfers. The label marks a pre-combat snapshot.
- Filter the replay library and choose Upload. Check the count before sharing. Anyone with a link can watch for up to 180 days, including the recorded partner board. Stop the queue at any time and remove links from your library or account.
- Try Graphite themes, sign in with a code and see update progress in Settings. Combat odds now account for more magnetic effects, Reborn and shield charges.

### Using replays
- After 60 seconds outside a game, the app can download the base board files in the background. Card art loads on demand. Viewing a local replay never publishes it. Without WebGL 2 or a supported web view, use the table. On Linux the embedded board needs WebKitGTK.
- The player uses available board and bartender skins from the recording. Economy lighting reduces GPU load. A snapshot cannot recover hidden cards or events that were never recorded.
- Close the installed copy when prompted by Windows setup. Silent setup stops if the executable is busy. A failed verification preserves the last verified installer.

### Account and settings
- Temporary outages keep your session. A delayed response cannot overwrite a different sign-in.
- **Your games in your profile.** Games go to your profile on hearthpulse.net reliably: they wait in a queue when you are offline and are sent later. Settings → Account shows how many were sent and has a switch to stop sending.
- **Licence.** From this release Hearthpulse comes with an end-user licence agreement: https://github.com/Manacost-Labs/Hearthpulse-Companion/blob/main/LICENSE (also LICENSE.txt next to the app and Settings → About → Licence agreement). It applies to 0.16.0 and later, also when the app updates itself. If you do not agree, turn off automatic updates and keep 0.15.0, or uninstall Hearthpulse.
- **Collection, Achievements and Recap.** New pages: sets and dust, hero skins, card backs and coins, your achievements and a recap of your month or year. On Windows and Linux they are read from the running game and stay on your computer.
- **Your fights, checked.** The Rounds tab of a Battlegrounds game shows each fight's forecast next to what happened, what the simulator could not model, "Recalculate" with today's simulator and the fight attack by attack; the Battlegrounds page says how often the forecast was right in your games.
- **More of Battlegrounds in the combat odds.** Spells, hero powers, trinkets, quests, buddies, Secrets, Timewarped minions and anomalies now act in simulated fights; Duos fights include your partner's board.
- **Your data.** Game statistics stay on by default, now without an in-app notice. Settings → Data has a switch for each kind of sending and says what each one sends; turning game records off asks the server to delete what was sent (Settings → Data shows when it is done). Battlegrounds fights are sent too, only to measure the simulator. New: "Read data from the game client" (Settings → Data) stops every read of the game's memory. Privacy policy: hearthpulse.net/privacy (in Russian)
- **Linux reads the game too.** Rating and MMR, ranks, the Battlegrounds lobby, collection, card backs, coins, achievements and the Arena cards on offer now come from Hearthstone running under Wine, read-only, as on Windows. "Read data from the game client" (Settings → Data) turns it off. If the system refuses the reads (kernel.yama.ptrace_scope), the app says how to allow them and what that costs.
- **Overlay.** Turn timers, the end-of-game toast and the Battlegrounds lobby list are now off, also after the update; turn them back on in Settings → Overlay.

### More
- Pages and tabs cross-fade, a theme changes without the window blinking, and content stays in place while it loads.
- The match page has "View in browser": it opens your game on hearthpulse.net and, when the game is not there yet, asks first and uploads it. A replay uploaded from the library opens its page too.
- Cleaner screens: overlay panels fit the screen at a large overlay size, counters sit lower, under the opponent's panel, and empty tiers are gone from the tier lists.

### Faster
- Windows updates use a package of changed files when it is smaller than the full setup. If a listed file has changed or the path of a new file is already in use, the app falls back to full setup.
- The combat simulator runs fights on several threads and warms up when a Battlegrounds game starts.
- The Arena, Tavern Brawl and Settings pages are built when you first open them; Settings shows its open tab first and builds the others in the background.
- Themes apply faster, and card art already in memory is not decoded again.

### Fixes
- Tracking no longer mixes up you and your opponent when the opponent's Start of Game card is shown from the deck.
- Battlegrounds now preserves the local hand in saved Duos fights when the partner goes first. Unknown crew choices and tavern tiers are flagged when they can affect the outcome.
- Achievements: when the page cannot be put together, it shows an error with "Try again" instead of loading forever.
- Replays: replay cards and the match header show the class hero and no format for Arena games; imported replays keep the order of Bob's offers.
- Overlay: trinket badges show their update delay in full, and counter names wrap.
- Windows app: the tray menu takes the theme's colours, and rounded shapes keep their corners at any size.
- Names cut short in tier lists, and on the deck page of the macOS and Linux app, show in full in a tooltip; in a narrow window that app gives hero names two lines.
- Many smaller layout fixes in both apps.

### Known issues
- Unsigned Windows builds may trigger SmartScreen. Get the installer from the official release page and check the published SHA-256 digest before running it.
- Windows installations on 0.14.0 or earlier use the full setup.
- macOS packages are not notarized: open the app with right-click → Open the first time.
- Linux packages do not update themselves: download the new package and install it as before.
- Updating the .deb from 0.15.0 still runs 0.15.0's removal script: it closes Hearthpulse and deletes the desktop shortcut, which comes back only when you install with sudo in a terminal (otherwise start Hearthpulse from the app menu). Updates from 0.16.0 on keep the shortcut as you left it.
- On macOS the app reads nothing from the game's memory: rating, collection, card backs, coins and achievements stay empty.
- When a board has a card whose effect the simulator does not model yet, or some of the opponent's values had to be estimated, the odds are approximate: they are marked "≈", and the overlay's tooltip, like each fight on a game's Rounds tab, says how many effects were not simulated.
- The Arena draft helper is still a beta and off by default.

### Other
- Data: Hearthpulse data, Manacost (card illustrations and Russian renders), HearthstoneJSON (card data and fallback pictures, including English renders), hsbg.cards (Battlegrounds card details), Blizzard's public Battlegrounds leaderboard (opponents' MMR, off by default), bg.hs-manacost.ru (the Battlegrounds tier tabs), hs-manacost.ru (the Brawl article), icons from game-icons.net (CC BY 3.0). Keyboard and focus behaviours are ported from UI SDK (Apache 2.0) and the update signature check from RFC 8032. Every data source is named in the setup's notice (README.txt on macOS and Linux); fonts and third-party code are in THIRD-PARTY-NOTICES.txt next to the app.
- Hearthpulse is proprietary software (All rights reserved).
- Hearthpulse is not affiliated with or endorsed by Blizzard Entertainment. Hearthstone is a trademark of Blizzard Entertainment, Inc. Use it at your own risk.
