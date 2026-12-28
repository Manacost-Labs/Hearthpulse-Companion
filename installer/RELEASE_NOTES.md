## Hearthpulse 0.16.6

### Что изменилось
- Просмотр повторов в 3D получил новый вид в стиле приложения: панель управления, шкала ходов, список ходов, настройки и справка.
- В повторе ваше заклинание уходит со стола со свечением и вспышкой, как в игре. У замороженного героя появились туман и осколки льда.
- После новой партии главная страница обновляется быстрее при большой истории матчей. Статистика загружается только для открытого раздела.

У приложения нет платной подписи издателя для Windows и нотариализации Apple. Загружайте пакеты с официальной страницы релиза. Встроенное обновление проверяет подписанный список контрольных сумм.

### What's new
- The 3D replay player has a new look that matches the app: the control bar, the timeline, the list of turns, settings and help.
- In replays, your spells now leave the table with the game's glow and burst, and a frozen hero has its mist and ice shards.

### Faster
- With a large history, the dashboard refreshes faster after a new match. Statistics load only for the section you open.

### Known issues
- Unsigned Windows builds may trigger SmartScreen. Get the installer from the official release page and check the published SHA-256 digest before running it.
- Windows installations on 0.14.0 or earlier use the full setup.
- macOS packages are not notarized by Apple. Gatekeeper may prevent the app from opening.
- Linux packages do not update themselves: download the new package and install it as before.
- Updating the .deb from 0.15.0 still runs 0.15.0's removal script: it closes Hearthpulse and deletes the desktop shortcut, which comes back only when you install with sudo in a terminal (otherwise start Hearthpulse from the app menu). Updates from 0.16.0 on keep the shortcut as you left it.
- On macOS the app reads nothing from the game's memory: rating, collection, card backs, coins and achievements stay empty.
- When a board has a card whose effect the simulator does not model yet, or some of the opponent's values had to be estimated, the odds are approximate: they are marked "≈", and the overlay's tooltip, like each fight on a game's Rounds tab, says how many effects were not simulated.
- The Arena draft helper is still a beta and off by default.

### Other
- Data: Hearthpulse data, Manacost (card illustrations and Russian renders), HearthstoneJSON (card data and fallback pictures, including English renders), hsbg.cards (Battlegrounds card details), Blizzard's public Battlegrounds leaderboard (opponents' MMR, off by default), bg.hs-manacost.ru (the Battlegrounds tier tabs), hs-manacost.ru (the Brawl article), icons from game-icons.net (CC BY 3.0). Keyboard and focus behaviours are ported from UI SDK (Apache 2.0) and the update signature check from RFC 8032. Every data source is named in the setup's notice (README.txt on macOS and Linux); fonts and third-party code are in THIRD-PARTY-NOTICES.txt next to the app.
- Hearthpulse is proprietary software (All rights reserved).
- Hearthpulse is not affiliated with or endorsed by Blizzard Entertainment. Hearthstone is a trademark of Blizzard Entertainment, Inc. Use it at your own risk.
