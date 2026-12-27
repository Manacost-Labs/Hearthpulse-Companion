---
name: hearthpulse-graphite
description: Use for Graphite redesigns and visual polish of the Hearthpulse main window across WPF and Avalonia, especially compact headers, section dividers, long localized text and visual regression checks. Triggers include «редизайн Graphite» and «полировка интерфейса». Overlay panels have their own skill.
---

# Graphite main window

Start with the affected screen and its nearest existing counterpart. Check the current
[page layout](../../../docs/design-identity.md) before following historical design notes.

## Choose the relevant instructions

- For page structure, navigation or localized labels, use [hearthpulse-main-page](../hearthpulse-main-page/SKILL.md).
- For brushes, typography, density or motion, use [hearthpulse-design](../hearthpulse-design/SKILL.md).
  New profiles select Graphite. Tavern is the source palette for token mapping. Preserve existing theme choices.
- For before and after frames, use [hearthpulse-visual-check](../hearthpulse-visual-check/SKILL.md).
  For an overlay request, follow [hearthpulse-overlay-panel](../hearthpulse-overlay-panel/SKILL.md).

## Preserve the layout

Match WPF in `src/Hearthpulse.App` and Avalonia in `src/Hearthpulse.UI`. Check shared sizing in
`src/Hearthpulse.Presentation/Controls/PageBannerLayout.cs` and both `Controls/PageBanner.cs` files.

- Home and mode pages have stages. History opens with filters. Keep those structures.
- Settings, Collection, Achievements, Recap and card and deck details use `PageBanner`. Keep the level-one
  heading, busy announcements, actions and custom content. The normal 112 px minimum can grow for wrapping.
- Measure the header itself. Below 640 px, actions move below the title and `HideArtWhenNarrow` gives
  cards and decks the full row. Test widening again, disabling art and moving brightness through zero.
- Use `PageSection` in WPF and `card pageSection` in Avalonia for groups with a top divider. Keep collection
  tiles independent and the deck KPI strip flush under its heading. Settings groups use their local styles.
- In rows with a trailing action, reserve its width with an Auto column. Give the wrapping label a star
  column. Check keyboard focus, a long Cyrillic name and the empty, loading and error states that apply.

## Verify the change

Exercise the relevant layout tests and run Windows presentation contracts for WPF. Check the affected
render groups (`achievements`, `wrapped`, `collectionpage`, `settings`, `card`, `decks`) on isolated data.
Use a populated test history for deck details and verify the requested frames actually exist.
Compare Russian and English at normal width and Avalonia at 420 px. Check WPF at its supported minimum.

For a deliberate baseline change, follow [the visual test procedure](../../../tests/visual/README.md).
Review each CI diff, restrict acceptance to the intended frames and verify the stored count for both UIs.
Settings currently has eight frames across Graphite, Tavern, Frost and Shadow. Check that the relevant
`PENDING` entry is cleared and rerun comparison. Keep release publication separate from UI work.
