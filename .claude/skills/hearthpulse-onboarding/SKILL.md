---
name: hearthpulse-onboarding
description: Change first launch or troubleshoot the setup wizard, game log detection, language choice, history migration or overlay panel selection.
---

# First launch, language and overlay setup

Start in [the shared model](../../../src/Hearthpulse.Presentation/Main/MainViewModel.Setup.cs). Keep the step markers, Back, Esc, Skip, migration and the final Start action in sync across both SetupWizard views.

Use a separate HEARTHPULSE_DATA and HEARTHPULSE_ISOLATED=1 for renders. The real game log.config lives outside the profile. For write tests set SetupLogConfigFile to a scratch path. Exercise missing, unwritable and valid logs. Switch language while open and verify labels and the card restart hint. Check default Arena off, panel placement, return from Arrange and reopen after Skip.

Run SetupWizardTests and SetupWizardLayoutTests. Render the setup group in both languages with [visual checks](../hearthpulse-visual-check/SKILL.md).
