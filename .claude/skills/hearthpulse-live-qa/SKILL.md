---
name: hearthpulse-live-qa
description: Verify real Hearthstone matches, deck tracker behavior, Battlegrounds forecasts and overlays. Use for live QA and replay comparisons.
---

# Live game and replay acceptance

Follow [tracking rules](../hearthpulse-tracking/SKILL.md). Use consented, local game data. Record patch, app SHA, OS, mode, reproducible steps and redacted observations. Separate simulated tests, recorded logs and live sessions. Deduplicate matches and report reconnects separately.

For constructed play, compare visible hand, deck and secrets before and after mulligan, draws, shuffles, generation, disconnect and replay. For BG, record probabilities before combat, both visible boards, unsupported effects, duration and outcome. Check calibration by probability ranges and sample size. A single upset cannot establish an error. Verify approximate labels and distinguish unsupported effects from parser defects.

Count sessions and crash-free sessions separately from matches. Use [the beta criteria](../../../BETA_ROADMAP.md). Do not publish raw logs, account names or screenshots without permission.
