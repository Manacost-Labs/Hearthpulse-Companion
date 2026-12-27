## Hearthpulse 0.16.1

### Что нового
- В настройках, коллекции, достижениях, итогах, на страницах карт и колод заголовки стали компактнее. Разделы теперь разделены тонкими линиями.
- В узком окне название колоды и свойства карты занимают всю ширину. Иллюстрация в заголовке возвращается при расширении окна. Если отключить иллюстрации или убрать яркость до нуля, место под них освобождается сразу.
- Длинные результаты поиска в настройках и сравнение с прошлым периодом переносятся по строкам. Кнопка сброса фильтра матчей остаётся на экране.

### What's new
- Smaller headers and fine dividers leave more room for content in Settings, Collection, Achievements, Recap, card details and deck details.
- In narrow windows, deck names and card facts use the full width. Header art returns when you widen the window. Turning art off or setting brightness to zero also frees the space immediately.

### Fixes
- Long settings search results and period comparisons wrap. The clear button stays within reach when a matchup filter has a long name.
- Card images are centered above their description in the compact layout.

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
