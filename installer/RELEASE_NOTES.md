## Hearthpulse 0.16.2

### Что нового
- При первом запуске можно сразу выбрать язык и настроить панели оверлея. В настройках и истории стало больше места для содержимого.
- В разделе «Настройки → О приложении» можно включить уведомления о Beta или Nightly. Тестовые сборки устанавливаются вручную. По умолчанию остаётся стабильный канал.
- Быстрее обновляются история и статистика «Полей сражений», особенно при переключении между соло и «Дуэтами». При выборе сильнейшего стола приложение выделяет меньше памяти. Состав стола на графике загружается при наведении.
- На macOS оверлей надёжнее находит окно Hearthstone. На узких экранах длинные подписи в мастере запуска и настройках переносятся на следующую строку.

У приложения нет платной подписи издателя для Windows и нотариализации Apple. Загружайте пакеты с официальной страницы релиза. Встроенное обновление проверяет подписанный список контрольных сумм.

### What's new
- Choose a language and configure the overlay during setup. More of the available space now goes to your games and settings.
- Settings → About offers optional Beta and Nightly notifications. Preview builds require manual installation. Stable remains the default.

### Faster
- The dashboard reads recent ratings directly and skips redundant history scans. Switching between solo and Duos takes less work on long histories.
- Battlegrounds uses less temporary memory to find the strongest board. The chart prepares each board's minions when you hover over its rating point.

### Fixes
- On macOS, the overlay finds the Hearthstone window more reliably.
- Long setup and settings labels wrap in narrow windows.
- The desktop app can check for updates while community statistics are still loading.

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
