"""python -m tools.balancelab run|report|presets|verify|restore|vanilla-copy|bench|equiv ..."""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

from . import deploy, safety
from .env import REPO_ROOT, Env
from .report import build_report


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(prog="python -m tools.balancelab", description="WorldBox Suite Balance Lab")
    ap.add_argument("--game-dir")
    ap.add_argument("--user-dir", help="WorldBox's data folder (LocalLow/mkarpenko/WorldBox on Windows)")
    ap.add_argument("--lock-dir", help="game lock folder (default: $WB_GAME_LOCK or local/GAME_LOCK)")
    sub = ap.add_subparsers(dest="cmd", required=True)

    r = sub.add_parser("run", help="run one session (a profile + preset, one or more worlds)")
    r.add_argument("session", type=Path, help="session JSON (see sessions/example.json)")
    r.add_argument("--out", type=Path, default=REPO_ROOT / "local" / "balancelab")
    r.add_argument("--wait-lock", type=float, default=0, help="minutes to wait for the game lock")
    r.add_argument("--no-deploy", action="store_true", help="test the installed mods instead of the repo's")
    r.add_argument("--after", type=Path, action="append", default=[], help="wait until this file exists before queueing for the lock (repeatable)")

    rep = sub.add_parser("report", help="summarize result folders")
    rep.add_argument("dirs", type=Path, nargs="+")
    rep.add_argument("--html", type=Path)
    rep.add_argument("--md", type=Path)
    rep.add_argument("--title", default="Balance Lab")

    sub.add_parser("presets", help="list the presets the lab and the app share")

    vc = sub.add_parser("vanilla-copy", help="copy a world so the game loads it without the suite (Wardens -> humans, suite traits dropped)")
    vc.add_argument("src", type=Path)
    vc.add_argument("dst", type=Path)
    b = sub.add_parser("bench", help="steady vs scene frame times per world, scene and launch (sessions run with frame_log)")
    b.add_argument("dirs", type=Path, nargs="+")
    b.add_argument("--json", type=Path)
    eq = sub.add_parser("equiv", help="what happened in the worlds, per variant, with the run-to-run spread")
    eq.add_argument("dirs", type=Path, nargs="+")

    v = sub.add_parser("verify", help="compare the live game files with a backup folder")
    v.add_argument("backup", type=Path)
    rs = sub.add_parser("restore", help="emergency: put the game files back from a backup folder")
    rs.add_argument("backup", type=Path)

    a = ap.parse_args(argv)
    try:
        sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[attr-defined]
    except Exception:
        pass
    env = Env.detect(a.game_dir, a.user_dir, a.lock_dir)

    if a.cmd == "run":
        from .session import run_session

        session = json.loads(a.session.read_text(encoding="utf-8"))
        out = run_session(session, env, a.out, wait_lock_minutes=a.wait_lock, deploy_from_repo=not a.no_deploy, after=a.after)
        print(out)
        return 0
    if a.cmd == "report":
        runs = build_report(a.dirs, a.html, a.md, a.title)
        if not a.html and not a.md:
            from .report import to_markdown

            sys.stdout.write(to_markdown(runs))
        return 0
    if a.cmd == "presets":
        for pid, p in deploy.load_presets().items():
            print(f"{pid:18} {p['name']}: {p['tagline']}")
        return 0
    if a.cmd == "vanilla-copy":
        from .bench import vanilla_copy

        print(json.dumps(vanilla_copy(a.src, a.dst)))
        return 0
    if a.cmd == "bench":
        from .bench import summarize, summary_markdown

        rows = summarize(a.dirs)
        if a.json:
            a.json.write_text(json.dumps(rows, indent=1), encoding="utf-8")
        sys.stdout.write(summary_markdown(rows))
        return 0
    if a.cmd == "equiv":
        from .bench import equivalence, equivalence_markdown

        sys.stdout.write(equivalence_markdown(equivalence(a.dirs)))
        return 0
    if a.cmd in ("verify", "restore"):
        b = safety.Backup.load(a.backup)
        if a.cmd == "restore":
            if safety.game_running():
                print("WorldBox is running; close it first", file=sys.stderr)
                return 2
            for line in safety.restore(env, b):
                print(line)
        diffs = safety.differences(env, b)
        print("\n".join(diffs) or "identical")
        return 1 if diffs else 0
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
