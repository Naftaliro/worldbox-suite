"""One lab session, start to finish: lock -> backup -> deploy -> play -> collect -> restore ->
verify -> unlock. If anything goes wrong after the backup, the restore still runs; if the restore
itself can't be verified the lock is kept so nobody else starts the game on top of a mess.

A session can also list `modSets`: several game launches under one lock and one backup, each with
only some suite mods on (the rest switched off with NeoModLoader's own flag). That's how each mod
is checked on its own without backing up the autosaves eleven times."""

from __future__ import annotations

import json
import re
import shutil
import time
from datetime import datetime
from pathlib import Path

from . import deploy, safety
from .env import SUITE_FOLDERS, Env

LOAD_ALLOWANCE_S = 240  # loading a big world copy + NML compiling the mods


def _log(msg: str) -> None:
    print(f"[{datetime.now():%H:%M:%S}] {msg}", flush=True)


def mod_sets(session: dict) -> list[dict] | None:
    """The launches a `modSets` session asks for: [{"name", "mods": [folders]}], or None."""
    raw = session.get("modSets")
    if raw is None:
        return None
    if not isinstance(raw, list) or not raw:
        raise ValueError("modSets must be a non-empty list")
    out = []
    for i, entry in enumerate(raw):
        mods = entry.get("mods") if isinstance(entry, dict) else entry
        if isinstance(mods, str):
            mods = [mods]
        if not isinstance(mods, list) or not all(isinstance(m, str) for m in mods):
            raise ValueError(f"modSets[{i}] must be a folder name, a list of them, or {{\"name\", \"mods\"}}")
        unknown = [m for m in mods if m not in SUITE_FOLDERS]
        if unknown:
            raise ValueError(f"modSets[{i}]: not suite mods: {', '.join(unknown)}")
        name = entry.get("name") if isinstance(entry, dict) else None
        item = {"name": re.sub(r"[^\w-]", "_", name or "+".join(mods) or "none"), "mods": mods}
        if isinstance(entry, dict):
            # "root": deploy these mods from another checkout (e.g. an older release) instead of the repo;
            # "overrides": settings on top of the preset for this launch only
            if entry.get("root"):
                root = Path(entry["root"]).resolve()
                if not (root / "mods").is_dir():
                    raise ValueError(f"modSets[{i}]: no mods/ folder in {root}")
                item["root"] = str(root)
            if entry.get("overrides"):
                item["overrides"] = entry["overrides"]
        out.append(item)
    return out


def prepare_mods(env: Env, profile: str, deploy_from_repo: bool, only: list[str] | None = None, root: str | None = None) -> list[str]:
    """Deploy the repo's mods and set NML's on/off flags. `only`: just these suite mods are on
    (and only they are deployed); the other installed suite mods are switched off. Returns the
    folders that are on."""
    if only is not None:
        if deploy_from_repo:
            deploy.deploy_suite(env, only, Path(root) if root else None)
            _log(f"deployed {', '.join(only) or 'no suite mods'} from {root or 'the repo'}")
        uids = {f: deploy.mod_uid(env.mods_dir / f / "mod.json") for f in SUITE_FOLDERS if (env.mods_dir / f / "mod.json").is_file()}
        deploy.set_records(env, {uid: f not in only for f, uid in uids.items()}, recompile=[uids[f] for f in only if f in uids] if deploy_from_repo else [])
        return [f for f in only if f in uids]
    if deploy_from_repo:
        folders = [f for f in SUITE_FOLDERS if f != "ModernAge" or profile == "modern" or (env.mods_dir / f).is_dir()]
        deploy.deploy_suite(env, folders)
        _log(f"deployed {len(folders)} suite mods from the repo")
    uids = {f: deploy.mod_uid(env.mods_dir / f / "mod.json") for f in SUITE_FOLDERS if (env.mods_dir / f / "mod.json").is_file()}
    # vanilla: every suite mod off (only the harness runs), the baseline the suite is measured against
    disabled = {uid: profile == "vanilla" for f, uid in uids.items()}
    if "ModernAge" in uids:
        disabled[uids["ModernAge"]] = profile != "modern"
    deploy.set_records(env, disabled, recompile=list(uids.values()) if deploy_from_repo else [])
    return [f for f, uid in uids.items() if not disabled[uid]]


def play_once(env: Env, request: dict, out: Path) -> None:
    """Drop in the harness, start WorldBox, wait for it to quit (or close it), collect the results."""
    deploy.deploy_harness(env, request)
    budget = sum(r["seconds"] + LOAD_ALLOWANCE_S for r in request["runs"]) + 300
    _log(f"launching WorldBox ({len(request['runs'])} run(s), up to {budget / 60:.0f} min)")
    safety.launch_game()
    if not safety.wait_for(safety.game_running, 180):
        # Steam sometimes ignores a launch request for a while; ask once more before giving up
        _log("WorldBox didn't start; asking Steam again")
        safety.launch_game()
        if not safety.wait_for(safety.game_running, 240):
            raise RuntimeError("WorldBox didn't start within 7 minutes")
    started = time.monotonic()
    exited = safety.wait_for(lambda: not safety.game_running(), budget, poll=10)
    if not exited:
        _log("time budget exceeded; closing WorldBox")
        safety.kill_game()
        safety.wait_for(lambda: not safety.game_running(), 60)
    _log(f"WorldBox closed after {(time.monotonic() - started) / 60:.1f} min")
    time.sleep(3)
    out.mkdir(parents=True, exist_ok=True)
    for p in env.qa_dir.glob("lab_*"):
        if p.is_file():
            shutil.copy2(p, out / p.name)
    if (env.user_dir / "Player.log").is_file():
        shutil.copy2(env.user_dir / "Player.log", out / "Player.log")
    # what the mods did with their player files (names and sizes only; restore() undoes it all)
    lines = []
    for root in (env.mods_config_dir, env.mods_dir):
        for p in sorted(root.rglob("*")) if root.is_dir() else []:
            rel = p.relative_to(root).as_posix()
            if root == env.mods_dir and ".pre-1.2" not in rel and not rel.endswith("_config.json"):
                continue
            if p.is_file():
                lines.append(f"{root.name}/{rel}\t{p.stat().st_size}")
    (out / "player_files.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    for marker in env.mods_config_dir.glob("*/migrated.json") if env.mods_config_dir.is_dir() else []:
        shutil.copy2(marker, out / f"migrated-{marker.parent.name}.json")


def run_session(session: dict, env: Env, out_root: Path, wait_lock_minutes: float = 0, deploy_from_repo: bool = True, after: list[Path] | None = None) -> Path:
    label = session["label"]
    out_root = out_root.resolve()  # the game loads the world copies by this path, so it must be absolute
    profile = session.get("profile", "classic")
    if profile not in ("classic", "modern", "vanilla"):
        raise ValueError("profile must be 'classic', 'modern' or 'vanilla'")
    sets = mod_sets(session)
    # don't even queue for the lock until these files exist (e.g. another job's "done" marker)
    if after:
        _log("waiting for: " + ", ".join(str(p) for p in after))
        if not safety.wait_for(lambda: all(p.exists() for p in after), max(60.0, wait_lock_minutes * 60), poll=30):
            raise RuntimeError("gave up waiting for: " + ", ".join(str(p) for p in after if not p.exists()))
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    out = out_root / f"{stamp}-{label}"
    out.mkdir(parents=True, exist_ok=True)
    (out / "session.json").write_text(json.dumps(session, indent=2), encoding="utf-8")

    # wait for the lock first (another session may be using the game right now), then make sure
    # the game isn't running: with the lock free, a running game means the player is playing
    safety.acquire_lock(env, f"BALANCE-LAB {label}", wait_minutes=wait_lock_minutes)
    _log(f"lock taken: {env.lock_dir}")
    if safety.game_running() and not safety.wait_for(lambda: not safety.game_running(), 120, poll=5):
        safety.release_lock(env)
        raise RuntimeError("WorldBox is running (the player may be playing); not starting a session")
    keep_lock = False
    task_before = None
    b = None
    try:
        if safety.game_running():
            raise RuntimeError("WorldBox started while waiting for the lock; not starting a session")
        b = safety.backup(env, out_root / f"backup-{stamp}")
        _log(f"backed up {len(b.files)} files to {b.dir}")
        task_before = safety.updater_task_state()
        if task_before and task_before.lower() != "disabled":
            safety.set_updater_task(False)
            _log("old scheduled updater paused")

        # stage worlds (copies, never the player's files)
        staged = [(spec, deploy.stage_world(spec, out)) for spec in session["runs"]]
        request = deploy.build_request(session, staged)
        request["probePanels"] = bool(session.get("probePanels", False))
        request["suiteMods"] = list(SUITE_FOLDERS)

        if sets is None:
            on = prepare_mods(env, profile, deploy_from_repo)
            if session.get("defaultSettings", True):
                deploy.reset_settings(env, list(SUITE_FOLDERS))
            touched = [] if profile == "vanilla" else deploy.apply_preset(env, session.get("preset", "classic"), session.get("overrides"))
            _log(f"preset {session.get('preset', 'classic')} -> {len(touched)} settings files")
            play_once(env, {**request, "expectMods": on}, out)
        else:
            # launchPerRun: every run gets a freshly started game (vanilla can play a second world
            # loaded in one launch differently); launches go run by run, each mod set in turn, so
            # anything drifting over the session hits every set alike
            runs_all = request["runs"]
            per_run = bool(session.get("launchPerRun", False))
            launches = [(i, s, j) for j in range(len(runs_all)) for i, s in enumerate(sets, 1)] if per_run else [(i, s, None) for i, s in enumerate(sets, 1)]
            for n, (i, s, j) in enumerate(launches, 1):
                if safety.game_running():
                    raise RuntimeError("WorldBox is still running; stopping before the next launch")
                set_out = out / f"{i:02d}-{s['name']}"
                runs = runs_all
                if j is not None:
                    run_dir = re.sub(r'[^\w-]', '_', runs_all[j]['name'])
                    set_out = out / f"{j + 1:02d}-{run_dir}" / f"{i:02d}-{s['name']}"
                    runs = [runs_all[j]]
                _log(f"launch {n}/{len(launches)}: {', '.join(s['mods']) or 'no suite mods'} on" + (f", run {runs[0]['name']}" if j is not None else ""))
                on = prepare_mods(env, profile, deploy_from_repo, only=s["mods"], root=s.get("root"))
                # the mods as they ship (plus the preset and overrides), not the player's own settings
                if session.get("defaultSettings", True):
                    deploy.reset_settings(env, list(SUITE_FOLDERS))
                if session.get("preset"):
                    deploy.apply_preset(env, session["preset"], session.get("overrides"))
                if s.get("overrides"):
                    deploy.apply_settings(env, s["overrides"])
                set_out.mkdir(parents=True, exist_ok=True)
                (set_out / "set.json").write_text(json.dumps({**s, "on": on}, indent=2), encoding="utf-8")
                try:
                    play_once(env, {**request, "runs": runs, "label": f"{label} {s['name']}", "expectMods": on}, set_out)
                except RuntimeError as e:
                    # one launch failing shouldn't cost the others; the restore at the end still runs
                    _log(f"launch {n} failed: {e}")
                    (set_out / "launch_error.txt").write_text(repr(e), encoding="utf-8")
                    if safety.game_running():
                        safety.kill_game()
                        safety.wait_for(lambda: not safety.game_running(), 60)
    except BaseException as e:
        _log(f"session error: {e!r}")
        (out / "session_error.txt").write_text(repr(e), encoding="utf-8")
        if safety.game_running():
            safety.kill_game()
            safety.wait_for(lambda: not safety.game_running(), 60)
        if b is None:
            safety.release_lock(env)
            raise
    finally:
        if b is not None:
            if safety.game_running():
                safety.kill_game()
                safety.wait_for(lambda: not safety.game_running(), 60)
            changed = safety.restore(env, b)
            diffs = safety.differences(env, b)
            (out / "restore.txt").write_text("\n".join(changed + ["", f"differences after restore: {len(diffs)}"] + diffs), encoding="utf-8")
            _log(f"restored ({len(changed)} changes); differences after restore: {len(diffs)}")
            if task_before and task_before.lower() != "disabled":
                safety.set_updater_task(True)
                _log("old scheduled updater re-enabled")
            if diffs:
                keep_lock = True
                _log("RESTORE NOT CLEAN: keeping the game lock. Backup: " + str(b.dir))
            if not keep_lock:
                # identical to the backup, so the backup has done its job (autosaves are big)
                shutil.rmtree(b.dir, ignore_errors=True)
                safety.release_lock(env)
                _log("lock released")
    return out
