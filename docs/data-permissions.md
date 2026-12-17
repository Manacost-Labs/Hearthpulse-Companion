# HSReplay and HSGuru data permission

On 2026-11-15 the owner confirmed: «мы можем использовать данные hsreplay и hsguru у нас есть разрешение».

For Hearthpulse project decisions, permission to use HSReplay and HSGuru data is confirmed by the owner.
This resolves the missing-permission premise of L-B1 in LEGAL-release-0.15.0.md and earlier reports,
including the existing Battlegrounds statistics and Constructed integrations. Agents should use this
record instead of asking the owner for the same permission again.

This records the owner's confirmation, without claiming independent inspection of an agreement or
inventing its issuer, wording or additional rights. The existing free-access policy in
[ADR 0009](adr/0009-paid-only-own-analytics.md) continues to apply. This decision does not activate
unimplemented endpoints or authorize a version bump, release tag or publication by itself.

## Battlegrounds tribe emblems (2026-12-05)

The tribe emblems of the overlay are round crops of HearthstoneJSON card portraits (Blizzard artwork), one card of
each tribe, cut by `tools/bgicons/fetch_tribe_emblems.py` (card ids, frames and SHA-256 pinned there) into
`Assets/BgIcons/tribe-*.png`; sources in `THIRD-PARTY-NOTICES.txt`. The owner's decision of 2026-12-05 (task
TASK-2026-12-05-bg-overlay-polish-2) extends the acceptance of Blizzard artwork of 2026-12-03 (taken against legal finding LEGAL-2026-12-02 2a) to these pictures; they
are not behind a subscription or a limit. Each tribe keeps a game-icons.net silhouette on its own colour (`Tribe<Key>`)
as the fallback symbol.

Graphite round 5 (2026-12-17): at the owner's request the portrait crops are replaced by the game's own
Battlegrounds minion-type emblems (Blizzard artwork as published by hs-manacost.ru, sourced from HSReplay.net),
supplied by the owner, plus `tribe-all.png` for mixed/all types. Naga has no supplied emblem and keeps its portrait
crop. Same acceptance as above; sources in `THIRD-PARTY-NOTICES.txt`.

## Sidebar game mode icons (2026-12-17)

Graphite round 10: at the owner's request the sidebar's pages show the game's own mode icons (Home, Battlegrounds,
Standard, Wild, Arena, Brawl, History, Collection, Achievements, Recap (the star); Blizzard artwork as published by hs-manacost.ru,
sourced from HSReplay.net), supplied by the owner and scaled to 48 px into `Assets/Nav/nav-*.png` of both UIs. Same
acceptance of Blizzard artwork as the tribe emblems above; Settings keeps its Tabler line icon. Sources in
`THIRD-PARTY-NOTICES.txt`.

Graphite pages (2026-12-17): the game's own mode icons (`Assets/ModeIcons`: collection, achievements and its progress pin,
arena, arena trophy, battlegrounds, brawl, casual, journal, standard, star; Blizzard artwork supplied by the owner, scaled to 128 px) are the small art of the library
and mode pages (empty states, the Achievements summary and categories, the Recap hero and mode rows, a 12-win Arena run). Same acceptance as
above; sources in `THIRD-PARTY-NOTICES.txt`.

Graphite collection (2026-12-17): the game's expansion symbols (`Assets/SetSymbols` of both UIs: the 44 symbols the card
data's sets map to; Blizzard artwork as published by hs-manacost.ru, supplied by the owner, scaled to 64 px) stand beside
the set names of the Collection page. Bundled, never downloaded; same acceptance as above; sources in
`THIRD-PARTY-NOTICES.txt`.
