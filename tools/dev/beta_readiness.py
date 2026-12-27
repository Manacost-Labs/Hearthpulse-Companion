"""Check an aggregate QA report locally. Never publish or upload anything."""
import argparse
import json
from pathlib import Path


def blockers(report):
    if not isinstance(report, dict):
        return ["expected a JSON object"]
    missing = []
    for key in ("install_upgrade_restore", "onboarding", "constructed_accuracy",
                "bg_accuracy", "diagnostics_consent", "update_channels",
                "graphite", "download_page", "update_integrity", "unsigned_install_notice"):
        if report.get(key) is not True:
            missing.append(key)

    def count(key):
        value = report.get(key)
        return value if type(value) is int and value >= 0 else None

    constructed, bg = count("constructed_games"), count("bg_games")
    if not constructed or not bg or constructed + bg < 100:
        missing.append("100 real games including both modes")
    sessions, clean = count("sessions"), count("crash_free_sessions")
    if not sessions or clean is None or clean > sessions or clean * 1000 < sessions * 995:
        missing.append("99.5% crash-free sessions")
    if count("open_critical") != 0:
        missing.append("zero critical issues")
    for key, limit in (("cold_seconds", 3), ("idle_cpu_percent", 1), ("idle_rss_mib", 300)):
        value = report.get(key)
        if type(value) not in (int, float) or not 0 <= value < limit or (value == 0 and key != "idle_cpu_percent"):
            missing.append(f"{key} < {limit}")
    return missing


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    args = parser.parse_args()
    failures = blockers(json.loads(args.report.read_text(encoding="utf-8")))
    for failure in failures:
        print("BLOCKED", failure)
    if not failures:
        print("Reported thresholds met. Review the evidence before publication.")
    raise SystemExit(int(bool(failures)))
