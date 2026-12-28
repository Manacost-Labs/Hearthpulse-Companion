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

Match WPF in `src/Hearthpulse.App` and Avalonia in `src/Hearthpulse.UI`. No page has a banner or a header hero
(owner, 2026-12-25 and 2026-12-28).

- Home, the modes, a match, Collection, Achievements, Recap and card and deck details open with a stage
  (`StageFill` under `StageLight`). History opens with filters, Settings with its title over the page's light.
- Groups have no frames: space and an `H2`/`h2` head separate them. Headline numbers are `StatFigure`s,
  choices are quiet segments. Keep the level-one heading and the busy line in the top bar.
- Check a narrow window (Avalonia 420 px, WPF at its minimum) and widening it again.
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
