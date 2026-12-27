---
name: hearthpulse-update-channels
description: Prepare or verify preview channels, signed manifests, manual portable updates and return to Stable. For an ordinary stable tag use hearthpulse-release.
---

# Stable, Beta and Nightly delivery

Read [release rules](../hearthpulse-release/SKILL.md). Stable checks use releases/latest. Preview checks run only after an up-to-date stable response. Keep preview notifications manual and verify the exact channel, tag, page and signed notes. Use an unused numeric X.Y.Z installer version below the next planned stable version.

Rehearse on a branch with gh workflow run release.yml --ref BRANCH -f version=0.16.90 -f channel=Beta -f publish=false -f sign_selftest=true. Confirm the SHA, test upgrade from the previous release, verify signatures and ensure Latest stayed unchanged. Run PreviewChannelTests, UpdateFallbackTests and UpdateLoopTests. Check stale results after switching channels.

For an authorized preview use manual dispatch. Pushing a v tag starts stable publication. GitHub prereleases are public. Use private artifacts for closed testing. Keep a separate Portable folder and return by closing it and opening the original stable copy.
