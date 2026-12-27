---
name: hearthpulse-diagnostics
description: Test or change in-app feedback, offline diagnostics or crash reports, including privacy and opt-in behavior.
---

# Crash reports, feedback and diagnostic archives

Read [report behavior](../../../docs/report-a-problem.md) and [privacy rules](../hearthpulse-privacy/SKILL.md). Trace the shared ReportProblemViewModel into DiagnosticsBundle and its scrubber. Keep the selected notification channel separate from the installed build version.

Build a local archive with synthetic paths, player names and fake credentials. Inspect the file list and text. Verify logs excluded by default, refusing a write, offline save, cancel and retry. A feedback message is a separate action. Use a fake handler and avoid live submissions. Run DiagnosticsBundle, CrashReport, Feedback and ReportProblem tests. Render the report group.
