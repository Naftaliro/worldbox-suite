"""Keeping the player's game exactly as it was: the game lock, backups with a sha256 manifest,
an exact restore, the old scheduled updater, and starting/stopping WorldBox."""

from __future__ import annotations

import csv
import hashlib
import os
import platform
import shutil
import subprocess
import time
from dataclasses import dataclass, field
from datetime import datetime
from pathlib import Path

from .env import GAME_EXE, STEAM_APP_ID, UPDATER_TASK, Env

# ---------- the game lock (one session on the PC at a time) ----------


class LockBusy(RuntimeError):
    pass


def acquire_lock(env: Env, owner: str, wait_minutes: float = 0, poll_seconds: float = 30) -> None:
    deadline = time.monotonic() + wait_minutes * 60
    env.lock_dir.parent.mkdir(parents=True, exist_ok=True)
    while True:
        try:
            env.lock_dir.mkdir()
            (env.lock_dir / "owner.txt").write_text(f"{owner} started {datetime.now().astimezone().isoformat(timespec='seconds')}\n", encoding="utf-8")
            return
        except FileExistsError:
            if time.monotonic() >= deadline:
                holder = ""
                try:
                    holder = (env.lock_dir / "owner.txt").read_text(encoding="utf-8").strip()
                except OSError:
                    pass
                raise LockBusy(f"the game lock is held: {holder or env.lock_dir}")
            time.sleep(poll_seconds)


def release_lock(env: Env) -> None:
    shutil.rmtree(env.lock_dir, ignore_errors=True)


# ---------- backup / restore with a manifest ----------

# what a session can touch, as (name in the backup, live path)
def tracked(env: Env) -> list[tuple[str, Path]]:
    return [
        ("saves", env.user_dir / "saves"),
        ("autosaves", env.user_dir / "autosaves"),
        ("Player.log", env.user_dir / "Player.log"),
        ("Player-prev.log", env.user_dir / "Player-prev.log"),
        # the suite mods' settings and saved data (1.2+): mods_config/<UID>/, also NML's BasicMod configs
        ("mods_config", env.mods_config_dir),
        ("Mods", env.mods_dir),
        ("mod_compile_records.json", env.records_file),
        ("CompiledMods", env.compiled_dir),
    ]


def sha256_file(p: Path) -> str:
    h = hashlib.sha256()
    with p.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def _walk(root: Path) -> list[Path]:
    if root.is_file():
        return [root]
    if not root.is_dir():
        return []
    return sorted(p for p in root.rglob("*") if p.is_file())


@dataclass
class Backup:
    dir: Path
    files: dict[str, tuple[str, int]] = field(default_factory=dict)  # rel -> (sha256, size)
    present: set[str] = field(default_factory=set)  # tracked roots that existed

    def save_manifest(self) -> None:
        with (self.dir / "manifest.csv").open("w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["rel", "sha", "len"])
            for rel, (sha, size) in sorted(self.files.items()):
                w.writerow([rel, sha, size])
        (self.dir / "present.txt").write_text("\n".join(sorted(self.present)), encoding="utf-8")

    @classmethod
    def load(cls, d: Path) -> "Backup":
        b = cls(dir=d)
        with (d / "manifest.csv").open(newline="", encoding="utf-8") as f:
            for row in csv.DictReader(f):
                b.files[row["rel"]] = (row["sha"], int(row["len"]))
        b.present = {x for x in (d / "present.txt").read_text(encoding="utf-8").splitlines() if x}
        return b


def _rel(name: str, root: Path, p: Path) -> str:
    return name if p == root else name + "/" + p.relative_to(root).as_posix()


def backup(env: Env, dest: Path) -> Backup:
    dest.mkdir(parents=True, exist_ok=True)
    b = Backup(dir=dest)
    for name, live in tracked(env):
        if not live.exists():
            continue
        b.present.add(name)
        for p in _walk(live):
            rel = _rel(name, live, p)
            target = dest / "files" / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(p, target)
            b.files[rel] = (sha256_file(target), target.stat().st_size)
    b.save_manifest()
    # read every copy back once: a backup we can't trust is worse than none
    for rel, (sha, _) in b.files.items():
        if sha256_file(dest / "files" / rel) != sha:
            raise RuntimeError(f"backup copy of {rel} doesn't match")
    return b


def differences(env: Env, b: Backup) -> list[str]:
    """Every way the live files differ from the backup (empty = identical)."""
    out: list[str] = []
    for name, live in tracked(env):
        live_files = {_rel(name, live, p): p for p in _walk(live)} if live.exists() else {}
        backed = {rel for rel in b.files if rel == name or rel.startswith(name + "/")}
        for rel in sorted(backed):
            p = live_files.get(rel)
            if p is None:
                out.append(f"MISSING {rel}")
            elif sha256_file(p) != b.files[rel][0]:
                out.append(f"CHANGED {rel}")
        for rel in sorted(set(live_files) - backed):
            out.append(f"EXTRA {rel}")
        if name not in b.present and live.is_dir() and not live_files and any(live.iterdir()):
            out.append(f"EXTRA {name}/ (empty folders)")
    return out


def restore(env: Env, b: Backup) -> list[str]:
    """Make every tracked path exactly match the backup. Returns what had to be changed."""
    changed: list[str] = []
    for name, live in tracked(env):
        backed = {rel: v for rel, v in b.files.items() if rel == name or rel.startswith(name + "/")}
        if name not in b.present:
            if live.exists():
                changed.append(f"removed {name}")
                if live.is_dir():
                    shutil.rmtree(live)
                else:
                    live.unlink()
            continue
        if live.is_file() or name in backed:
            # a single file
            src = b.dir / "files" / name
            if not live.exists() or sha256_file(live) != backed[name][0]:
                live.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(src, live)
                changed.append(f"restored {name}")
            continue
        live.mkdir(parents=True, exist_ok=True)
        # remove extras
        for p in _walk(live):
            rel = _rel(name, live, p)
            if rel not in backed:
                p.unlink()
                changed.append(f"removed {rel}")
        for d in sorted((x for x in live.rglob("*") if x.is_dir()), key=lambda x: len(x.parts), reverse=True):
            rel = _rel(name, live, d)
            if not any(r.startswith(rel + "/") for r in backed):
                shutil.rmtree(d, ignore_errors=True)
        # put back missing / changed
        for rel, (sha, _) in backed.items():
            p = live / Path(*rel.split("/")[1:])
            if not p.exists() or sha256_file(p) != sha:
                p.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(b.dir / "files" / rel, p)
                changed.append(f"restored {rel}")
    return changed


# ---------- the old PowerShell install's scheduled updater ----------


def _run(args: list[str], timeout: float = 60) -> subprocess.CompletedProcess:
    return subprocess.run(args, capture_output=True, text=True, timeout=timeout, errors="replace")


def updater_task_state() -> str | None:
    """'Ready' / 'Disabled' / ... or None when the task doesn't exist (or not Windows)."""
    if platform.system() != "Windows":
        return None
    r = _run(["schtasks", "/Query", "/TN", UPDATER_TASK, "/FO", "CSV", "/NH"])
    if r.returncode != 0:
        return None
    row = next(csv.reader(r.stdout.splitlines()), None)
    return row[2] if row and len(row) >= 3 else None


def set_updater_task(enabled: bool) -> bool:
    if platform.system() != "Windows":
        return False
    r = _run(["schtasks", "/Change", "/TN", UPDATER_TASK, "/ENABLE" if enabled else "/DISABLE"])
    return r.returncode == 0


# ---------- WorldBox itself ----------


def game_running() -> bool:
    system = platform.system()
    if system == "Windows":
        r = _run(["tasklist", "/FI", f"IMAGENAME eq {GAME_EXE}", "/FO", "CSV", "/NH"])
        return GAME_EXE.lower() in r.stdout.lower()
    r = _run(["ps", "-A", "-o", "comm="])
    return any("worldbox" in line.lower() for line in r.stdout.splitlines())


def launch_game() -> None:
    url = f"steam://rungameid/{STEAM_APP_ID}"
    system = platform.system()
    if system == "Windows":
        os.startfile(url)  # type: ignore[attr-defined]
    elif system == "Darwin":
        subprocess.Popen(["open", url])
    else:
        subprocess.Popen(["xdg-open", url])


def kill_game() -> None:
    if platform.system() == "Windows":
        _run(["taskkill", "/IM", GAME_EXE, "/F"])
    else:
        _run(["pkill", "-f", "worldbox"])


def wait_for(cond, timeout: float, poll: float = 2.0) -> bool:
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if cond():
            return True
        time.sleep(poll)
    return cond()
