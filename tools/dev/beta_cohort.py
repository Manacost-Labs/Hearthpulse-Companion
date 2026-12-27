"""Summarize anonymous, consented live QA records locally, without reading game logs."""
import argparse
import json
import re
from pathlib import Path


def summarize(rows, sha, patch):
    if not re.fullmatch(r"[a-f0-9]{40}", sha) or not patch.strip():
        raise ValueError("Provide a full candidate SHA and game patch")
    sessions, matches = {}, {}
    duplicates = 0
    for number, row in enumerate(rows, 1):
        def invalid():
            return ValueError(f"Invalid or conflicting record at line {number}")

        if (not isinstance(row, dict) or row.get("sha") != sha or row.get("patch") != patch
                or row.get("live") is not True or row.get("consent") is not True):
            raise invalid()
        common = {"sha", "patch", "live", "consent", "session"}
        session = row.get("session")
        if not isinstance(session, str) or not re.fullmatch(r"[a-f0-9]{32}", session):
            raise invalid()
        if set(row) == common | {"crashed"}:
            crashed = row["crashed"]
            if type(crashed) is not bool:
                raise invalid()
            if session in sessions:
                if sessions[session] != crashed:
                    raise invalid()
                duplicates += 1
            sessions[session] = crashed
        elif set(row) == common | {"match", "mode", "verified"}:
            match, mode = row["match"], row["mode"]
            if (not isinstance(match, str) or not re.fullmatch(r"[a-f0-9]{32}", match)
                    or mode not in ("constructed", "bg") or row["verified"] is not True):
                raise invalid()
            if match in matches:
                if matches[match][0] != mode:
                    raise invalid()
                duplicates += 1
            matches.setdefault(match, (mode, set()))[1].add(session)
        else:
            raise invalid()
    if not sessions or any(not ids.issubset(sessions) for _, ids in matches.values()):
        raise ValueError("Missing session outcomes")
    return {
        "constructed_games": sum(mode == "constructed" for mode, _ in matches.values()),
        "bg_games": sum(mode == "bg" for mode, _ in matches.values()),
        "sessions": len(sessions),
        "crash_free_sessions": len(sessions) - sum(sessions.values()),
    }, duplicates


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("records", type=Path)
    parser.add_argument("--sha", required=True)
    parser.add_argument("--patch", required=True)
    args = parser.parse_args()
    with args.records.open(encoding="utf-8") as source:
        counts, repeated = summarize(map(json.loads, source), args.sha, args.patch)
    print(json.dumps({"sha": args.sha, "patch": args.patch, "duplicates": repeated, **counts}, indent=2))
