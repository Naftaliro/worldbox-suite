"""Setting the game up for one lab session: the repo's suite mods, a profile (ModernAge on or
off through NeoModLoader's own switch), a preset's settings, the harness mod and its request.
Everything here is undone by safety.restore() afterwards."""

from __future__ import annotations

import json
import re
import shutil
from pathlib import Path
from typing import Any

from .env import MANAGED_ITEMS, PRESETS_FILE, QA_MOD_DIR, SUITE_FOLDERS, Env

# ---------- NeoModLoader's records (its on/off switch) ----------


def mod_uid(mod_json: Path) -> str:
    """NML's id for a mod: its GUID (or author.name), punctuation -> '_', upper case."""
    d = json.loads(mod_json.read_text(encoding="utf-8-sig"))
    raw = d.get("GUID") or f"{d.get('author', '')}.{d.get('name', '')}"
    return re.sub(r"[^A-Za-z0-9]", "_", str(raw)).upper()


def set_records(env: Env, disabled: dict[str, bool], recompile: list[str]) -> None:
    """Flip NML's disabled flag per mod uid and zero the compile timestamps of `recompile`.
    Python ints keep the .NET tick values exact."""
    p = env.records_file
    records: dict[str, Any] = json.loads(p.read_text(encoding="utf-8-sig")) if p.is_file() else {}
    for uid, off in disabled.items():
        rec = records.setdefault(uid, {"dependencies": [], "disabled": False, "mod_id": uid, "optional_dependencies": [], "timestamp": 0, "compile_timestamp": 0})
        rec["disabled"] = bool(off)
    for uid in recompile:
        if uid in records:
            records[uid]["timestamp"] = 0
            records[uid]["compile_timestamp"] = 0
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(json.dumps(records, indent=2), encoding="utf-8")


# ---------- mods ----------


def deploy_suite(env: Env, folders: list[str], root: Path | None = None) -> list[str]:
    """Copy the repo's code for these suite mods over the installed ones (player configs stay).
    `root`: another checkout (its mods/ and expansions/) to take them from instead."""
    done = []
    for folder in folders:
        src = SUITE_FOLDERS.get(folder)
        if root is not None:
            src = next((p for p in (root / "mods" / folder, root / "expansions" / folder) if (p / "mod.json").is_file()), None)
        if src is None:
            raise ValueError(f"not a suite mod: {folder}")
        dst = env.mods_dir / folder
        dst.mkdir(parents=True, exist_ok=True)
        for item in MANAGED_ITEMS:
            s, d = src / item, dst / item
            if d.is_dir():
                shutil.rmtree(d)
            elif d.exists():
                d.unlink()
            if s.is_dir():
                shutil.copytree(s, d)
            elif s.is_file():
                shutil.copyfile(s, d)  # fresh timestamps, so NML recompiles
        done.append(folder)
    return done


def deploy_harness(env: Env, request: dict) -> None:
    if env.qa_dir.exists():
        shutil.rmtree(env.qa_dir)
    shutil.copytree(QA_MOD_DIR, env.qa_dir)
    (env.qa_dir / "lab_request.json").write_text(json.dumps(request, indent=2), encoding="utf-8")


# ---------- presets ----------


def load_presets(path: Path = PRESETS_FILE) -> dict[str, dict]:
    data = json.loads(path.read_text(encoding="utf-8"))
    return {p["id"]: p for p in data["presets"]}


def data_dir(env: Env, mod_dir: Path) -> Path:
    """Where a suite mod (1.2+) keeps its settings: <user data>/mods_config/<UID>/."""
    return env.mods_config_dir / mod_uid(mod_dir / "mod.json")


def reset_settings(env: Env, folders: list[str]) -> list[str]:
    """Start every listed suite mod from its default settings: remove its settings files (the
    *config.json files in its data folder, and an old copy in the mod folder) so the mod writes
    fresh defaults, and a session measures the mods as they ship instead of the player's own
    choices (Turbo Mode on, say). Chronicles and markers stay. The backup puts it all back."""
    removed = []
    for folder in folders:
        mod_dir = env.mods_dir / folder
        if not (mod_dir / "mod.json").is_file():
            continue
        for d in (data_dir(env, mod_dir), mod_dir):
            for p in d.glob("*config.json") if d.is_dir() else []:
                if p.is_file():
                    p.unlink()
                    removed.append(f"{folder}/{p.name}")
    return removed


def apply_settings(env: Env, settings: dict[str, dict[str, dict[str, Any]]]) -> list[str]:
    """Write values into the installed mods' settings files, keeping every other key. Files go to
    the mod's data folder (what 1.2+ reads first); the current values come from there, or from the
    old copy in the mod folder that the mod hasn't moved over yet."""
    touched = []
    for folder, files in settings.items():
        mod_dir = env.mods_dir / folder
        if not (mod_dir / "mod.json").is_file():
            continue
        dest_dir = data_dir(env, mod_dir)
        for file_name, values in files.items():
            if not re.fullmatch(r"[\w.-]+\.json", file_name):
                raise ValueError(f"bad settings file name {file_name!r}")
            p = dest_dir / file_name
            src = p if p.is_file() else mod_dir / file_name
            current: dict[str, Any] = {}
            if src.is_file():
                try:
                    current = json.loads(src.read_text(encoding="utf-8-sig"))
                except ValueError:
                    current = {}
            current.update(values)
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_text(json.dumps(current, indent=2), encoding="utf-8")
            touched.append(f"{folder}/{file_name}")
    return touched


def apply_preset(env: Env, preset_id: str, overrides: dict | None = None) -> list[str]:
    presets = load_presets()
    if preset_id not in presets:
        raise ValueError(f"unknown preset {preset_id!r} (have: {', '.join(presets)})")
    touched = apply_settings(env, presets[preset_id]["settings"])
    if overrides:
        touched += apply_settings(env, overrides)
    return touched


# ---------- worlds ----------

DEFAULT_SEED = [
    {"asset": "human", "groups": 2, "count": 12},
    {"asset": "elf", "groups": 2, "count": 12},
    {"asset": "orc", "groups": 2, "count": 12},
    {"asset": "dwarf", "groups": 2, "count": 12},
    {"asset": "demon", "groups": 1, "count": 10, "found": False},
    {"asset": "cold_one", "groups": 1, "count": 10, "found": False},
    {"asset": "skeleton", "groups": 1, "count": 10, "found": False},
    {"asset": "bandit", "groups": 1, "count": 10, "found": False},
    {"asset": "evil_mage", "groups": 1, "count": 1, "found": False},
    {"asset": "white_mage", "groups": 1, "count": 1, "found": False},
    {"asset": "necromancer", "groups": 1, "count": 1, "found": False},
    {"asset": "wolf", "groups": 1, "count": 12, "found": False},
    {"asset": "bear", "groups": 1, "count": 12, "found": False},
    {"asset": "fire_elemental", "groups": 1, "count": 12, "found": False},
]


def stage_world(spec: dict, work: Path) -> Path:
    """Copy (or generate) the world a run loads into the lab's own folder. Returns that folder."""
    name = re.sub(r"[^\w-]", "_", spec["name"])
    dst = work / "worlds" / name
    if dst.exists():
        shutil.rmtree(dst)
    dst.mkdir(parents=True)
    if spec.get("template"):
        from tools.wbox import generate_template_world, save_wbox

        save_wbox(generate_template_world(spec["template"]), dst / "map.wbox")
        return dst
    src = Path(spec["world"])
    world_file = next((src / n for n in ("map.wbox", "map.wbax") if (src / n).is_file()), None)
    if world_file is None:
        raise FileNotFoundError(f"no map.wbox or map.wbax in {src}")
    shutil.copy2(world_file, dst / world_file.name)
    for extra in ("map.meta", "map_stats.s3db"):
        if (src / extra).is_file():
            shutil.copy2(src / extra, dst / extra)
    return dst


def build_request(session: dict, staged: list[tuple[dict, Path]]) -> dict:
    runs = []
    for spec, folder in staged:
        seed = spec.get("seed")
        if seed == "default":
            seed = DEFAULT_SEED
        runs.append({
            "name": spec["name"],
            "folder": str(folder).replace("\\", "/") + "/",
            "seconds": float(spec.get("minutes", 5)) * 60,
            "years": int(spec.get("years", 0)),
            "speed": spec.get("speed", "x40"),
            "seed": seed or [],
            "seedWardens": bool(spec.get("seedWardens", seed is not None and seed != [])),
            # per-run mod settings, camera and warm-up (frame-time summary leaves the first seconds out)
            "settings": spec.get("settings", {}),
            "zoom": spec.get("zoom", ""),
            "warmup": float(spec.get("warmup", 30)),
            # fire stress: set this many random burnable tiles alight every igniteSeconds (0 = off)
            "ignite": int(spec.get("ignite", 0)),
            "igniteSeconds": float(spec.get("igniteSeconds", 10)),
            # checks: calls into the mods at set times, values read at the end, trait counts, and
            # saving the lab's own copy and loading it back (never a save slot)
            "actions": list(spec.get("actions", [])),
            "probes": list(spec.get("probes", [])),
            "traits": list(spec.get("traits", [])),
            "saveReload": bool(spec.get("saveReload", False)),
        })
    return {"label": session["label"], "sampleSeconds": float(session.get("sampleSeconds", 20)), "quitWhenDone": True,
            "profile": bool(session.get("profile_timing", False)), "profileMethods": list(session.get("profile_methods", [])),
            "frameLog": bool(session.get("frame_log", False)), "pathStats": bool(session.get("path_stats", False)),
            "dirtyStats": bool(session.get("dirty_stats", False)), "runs": runs}
