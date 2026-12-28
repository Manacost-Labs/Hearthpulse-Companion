"""Summarize anonymous, consented live QA records locally, without reading game logs."""
import argparse
import json
import re
import uuid
from pathlib import Path


def _read(rows, sha, patch):
    if not re.fullmatch(r"[a-f0-9]{40}", sha) or not patch.strip():
        raise ValueError("Provide a full candidate SHA and game patch")
    sessions, matches, started = {}, {}, set()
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
        if set(row) == common | {"started"}:
            if row["started"] is not True:
                raise invalid()
            if session in started:
                duplicates += 1
            started.add(session)
        elif set(row) == common | {"crashed"}:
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
    return sessions, matches, started - sessions.keys(), duplicates


def summarize(rows, sha, patch):
    sessions, matches, open_sessions, duplicates = _read(rows, sha, patch)
    if open_sessions or not sessions or any(not ids.issubset(sessions) for _, ids in matches.values()):
        raise ValueError("Missing session outcomes")
    return {
        "constructed_games": sum(mode == "constructed" for mode, _ in matches.values()),
        "bg_games": sum(mode == "bg" for mode, _ in matches.values()),
        "sessions": len(sessions),
        "crash_free_sessions": len(sessions) - sum(sessions.values()),
    }, duplicates


def record(path, sha, patch, *, start=False, consent=False, verified=None, reconnect=None, finish=None):
    """Append one manual observation. One tester writes to each file, even after a crash."""
    if sum(bool(x) for x in (start, verified, finish)) != 1 or consent != start or (reconnect is not None and not verified):
        raise ValueError("Choose --start --consent, --verified MODE [--reconnect ID] or --finish OUTCOME")
    if not path.exists() and not start:
        raise ValueError("Start a live session first")
    with path.open("a+", encoding="utf-8") as file:
        file.seek(0)
        data = file.read()
        rows = [json.loads(line) for line in data.splitlines()]
        sessions, matches, active, _ = _read(rows, sha, patch)
        if any(not ids.issubset(sessions.keys() | active) for _, ids in matches.values()):
            raise ValueError("Missing session start or outcome")
        if start:
            if active:
                raise ValueError("Record the previous session outcome first")
            session = uuid.uuid4().hex
            entry = {"started": True}
        else:
            if len(active) != 1:
                raise ValueError("Expected one unfinished live session in this file")
            session, = active
            if verified:
                if reconnect is not None and (reconnect not in matches or matches[reconnect][0] != verified):
                    raise ValueError("Use the existing match ID and mode after a reconnect")
                entry = {"match": reconnect or uuid.uuid4().hex, "mode": verified, "verified": True}
            elif finish in ("clean", "crashed"):
                entry = {"crashed": finish == "crashed"}
            else:
                raise ValueError("Choose clean or crashed")
        row = dict(sha=sha, patch=patch, consent=True, live=True, session=session, **entry)
        _read([row], sha, patch)
        prefix = "\n" if data and not data.endswith("\n") else ""
        file.write(prefix + json.dumps(row) + "\n")
        return row


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("records", type=Path)
    parser.add_argument("--sha", required=True)
    parser.add_argument("--patch", required=True)
    actions = parser.add_mutually_exclusive_group()
    actions.add_argument("--start", action="store_true", help="Begin a real session before opening the app")
    actions.add_argument("--verified", choices=("constructed", "bg"), help="Record a live game checked by hand")
    actions.add_argument("--finish", choices=("clean", "crashed"), help="Record how the app session ended")
    parser.add_argument("--consent", action="store_true", help="Confirm informed consent for this live session")
    parser.add_argument("--reconnect", metavar="MATCH_ID", help="Reuse a previously recorded match after reconnect")
    args = parser.parse_args()
    try:
        if args.start or args.verified or args.finish or args.consent or args.reconnect is not None:
            result = record(args.records, args.sha, args.patch, start=args.start, consent=args.consent,
                            verified=args.verified, reconnect=args.reconnect, finish=args.finish)
        else:
            with args.records.open(encoding="utf-8") as source:
                counts, repeated = summarize(map(json.loads, source), args.sha, args.patch)
            result = {"sha": args.sha, "patch": args.patch, "duplicates": repeated, **counts}
    except (ValueError, OSError) as exc:
        parser.error(str(exc))
    print(json.dumps(result, indent=2))
