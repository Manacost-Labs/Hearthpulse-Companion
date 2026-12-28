## Hearthpulse 0.16.3

### Что изменилось
- При запуске Hearthpulse быстрее читает базу карт и расходует меньше памяти на повторяющиеся названия классов, рас и механик.
- Главная показывает последние матчи и полные результаты трёх последних колод. Расчёт статистики по режимам начинается при открытии нужного раздела. В первый раз данные могут появиться с небольшой задержкой.
- Пока Hearthstone работает, а оверлей скрыт, приложение реже проверяет, пора ли его показать. Частота обновления видимого оверлея осталась прежней.

У приложения нет платной подписи издателя для Windows и нотариализации Apple. Загружайте пакеты с официальной страницы релиза. Встроенное обновление проверяет подписанный список контрольных сумм.

### Faster
- Hearthpulse reads the card database in a single pass and shares repeated names of classes, tribes and mechanics.
- The dashboard keeps the full results of your three most recent decks. Each game mode calculates its stats in the background when you first open it, so there may be a short wait on the first visit.
- With Hearthstone running, the hidden overlay checks for focus less often. The visible overlay keeps the same refresh interval.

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
