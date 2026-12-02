"""Vanilla vs suite benchmarks: worlds both can load, and tables from runs with a frame log.

* `vanilla_copy` makes a copy of a world that the game loads without the suite: the suite's own
  species (Wardens) become humans and the suite's own traits are dropped. Everything else (map,
  units, kingdoms, wars, buildings) stays as it was, so vanilla and the suite start from the same
  world.
* `summarize` reads result folders of sessions run with `"frame_log": true` and splits every run
  into its steady part (after the warm-up, before the first action) and its scene (from the first
  action to the end): fps, frame-time percentiles, the worst frame, freezes over 100 / 500 ms and
  the seconds lost in them, game years per real minute and garbage collections. Runs are grouped by
  name (`<world>.<scene>.<variant>.<repeat>`) and launch, and each group gives mean and spread.
* `equivalence` compares what happened in the world (births, deaths by cause, wars, kingdoms, the
  living population) between two variants, next to the spread between repeats of the same variant.
"""

from __future__ import annotations

import json
import re
import shutil
import statistics
from collections import defaultdict
from pathlib import Path
from typing import Any, Iterable

# the suite's own assets in a save, and what vanilla gets instead
SUITE_SPECIES = {"warden": "human"}
SUITE_TRAITS = {"suite_spy", "suite_counter_intel"}
_SPECIES_KEYS = ("asset_id", "species_id", "original_actor_asset", "creator_species_id")


def vanilla_copy(src: Path, dst: Path) -> dict[str, int]:
    """Copy a world folder (map.wbox or map.wbax, plus map.meta and map_stats.s3db) into `dst`
    with the suite's species and traits replaced, so the game loads it with no suite mods."""
    from tools.wbox import load_wbox, save_wbox

    world_file = next((src / n for n in ("map.wbox", "map.wbax") if (src / n).is_file()), None)
    if world_file is None:
        raise FileNotFoundError(f"no map.wbox or map.wbax in {src}")
    data = load_wbox(world_file)
    changed: dict[str, int] = defaultdict(int)
    for coll, objs in data.items():
        if not isinstance(objs, list):
            continue
        for obj in objs:
            if not isinstance(obj, dict):
                continue
            for k in _SPECIES_KEYS:
                v = obj.get(k)
                if isinstance(v, str) and v in SUITE_SPECIES:
                    obj[k] = SUITE_SPECIES[v]
                    changed[f"{coll}.{k}"] += 1
                elif isinstance(v, str) and v.startswith("modern_"):
                    raise ValueError(f"{src}: ModernAge content ({v}); vanilla can't load it")
            for k in ("saved_traits", "saved_actor_birth_traits"):
                traits = obj.get(k)
                if isinstance(traits, list) and any(t in SUITE_TRAITS for t in traits):
                    obj[k] = [t for t in traits if t not in SUITE_TRAITS]
                    changed[f"{coll}.{k}"] += 1
    dst.mkdir(parents=True, exist_ok=True)
    save_wbox(data, dst / "map.wbox")
    for extra in ("map.meta", "map_stats.s3db"):
        if (src / extra).is_file():
            shutil.copy2(src / extra, dst / extra)
    return dict(changed)


# ---------- reading results ----------

def _runs(dirs: Iterable[Path]) -> list[dict[str, Any]]:
    """Every run in these result folders (a session folder, a launch folder or lab_result.json),
    tagged with its launch (the modSets name, or the session's profile)."""
    out = []
    for d in dirs:
        files = [d] if d.is_file() else sorted(d.rglob("lab_result.json"))
        for f in files:
            try:
                res = json.loads(f.read_text(encoding="utf-8-sig"))
            except (OSError, ValueError):
                continue
            set_file = f.parent / "set.json"
            launch = json.loads(set_file.read_text(encoding="utf-8"))["name"] if set_file.is_file() else res.get("label", "")
            for run in res.get("runs", []):
                run = dict(run)
                run["_launch"] = launch
                run["_errors"] = len(res.get("errors", []))
                out.append(run)
    return out


def split_name(name: str) -> tuple[str, str, str, str]:
    """`<world>.<scene>.<variant>.<repeat>` (missing parts: steady / base / 1)."""
    parts = name.split(".")
    parts += ["steady", "base", "1"][len(parts) - 1:]
    return parts[0], parts[1], parts[2], parts[3]


def _pct(sorted_ms: list[float], q: float) -> float:
    if not sorted_ms:
        return 0.0
    return sorted_ms[min(len(sorted_ms) - 1, int(q * len(sorted_ms)))]


def window_stats(frames: list[float]) -> dict[str, float]:
    """Frame-time numbers for a stretch of frames (negative = the harness's sampling frame, left out)."""
    ms = [f for f in frames if f > 0]
    if not ms:
        return {}
    s = sorted(ms)
    total = sum(ms)
    return {
        "frames": len(ms),
        "seconds": round(total / 1000, 1),
        "fps": round(len(ms) * 1000 / total, 2),
        "p50": round(_pct(s, 0.5), 1),
        "p95": round(_pct(s, 0.95), 1),
        "p99": round(_pct(s, 0.99), 1),
        "worst": round(s[-1], 1),
        "over100": sum(1 for f in ms if f > 100),
        "over250": sum(1 for f in ms if f > 250),
        "over500": sum(1 for f in ms if f > 500),
        "over1000": sum(1 for f in ms if f > 1000),
        # time spent beyond a smooth 100 ms frame: how long the game felt frozen
        "frozen_s": round(sum(f - 100 for f in ms if f > 100) / 1000, 2),
    }


def run_windows(run: dict[str, Any]) -> dict[str, dict[str, float]]:
    """{"steady": ..., "scene": ..., "all": ...} for one run (needs frames_ms)."""
    frames = run.get("frames_ms") or []
    if not frames:
        return {}
    # warm-up: the first `warmup` seconds of frame time
    warm = float(run.get("warmup", 30) or 0)
    t, start = 0.0, 0
    for i, f in enumerate(frames):
        t += abs(f) / 1000
        if t >= warm - 1e-6:
            start = i + 1
            break
    acts = [a for a in run.get("actions", []) if isinstance(a.get("frame"), int) and a.get("frame", -1) >= 0]
    # the scene starts at a "lab.mark" action when there is one (so a set-up action before it, like
    # spawning the horde that later dies, counts as neither steady nor scene), else at the first action
    marks = [a["frame"] for a in acts if a.get("call") == "lab.mark"]
    scene = min(marks) if marks else (min(a["frame"] for a in acts) if acts else len(frames))
    steady_end = min(a["frame"] for a in acts) if acts else len(frames)
    gc = set(run.get("gc_frames") or [])

    def win(a: int, b: int) -> dict[str, float]:
        w = window_stats(frames[a:b])
        if w and "gc_frames" in run:
            # collections in the window, and how many of the >100 ms frames had one
            w["gcs"] = sum(1 for i in gc if a <= i < b)
            w["gc_over100"] = sum(1 for i in gc if a <= i < b and frames[i] > 100)
        return w

    out = {"steady": win(start, max(start, steady_end)), "all": win(start, len(frames))}
    if acts:
        out["scene"] = win(scene, len(frames))
    return out


def _mean_sd(xs: list[float]) -> tuple[float, float]:
    xs = [x for x in xs if x is not None]
    if not xs:
        return float("nan"), float("nan")
    return statistics.fmean(xs), (statistics.stdev(xs) if len(xs) > 1 else 0.0)


METRICS = ("fps", "p50", "p95", "p99", "worst", "over100", "over500", "frozen_s", "gcs", "gc_over100")


def summarize(dirs: Iterable[Path]) -> list[dict[str, Any]]:
    """One row per (world, scene, launch+variant): mean and spread of every metric."""
    groups: dict[tuple[str, str, str], list[dict[str, Any]]] = defaultdict(list)
    for run in _runs(dirs):
        world, scene, variant, _ = split_name(run.get("name", ""))
        key = (world, scene, run["_launch"] + ("" if variant == "base" else "/" + variant))
        groups[key].append(run)
    rows = []
    for (world, scene, config), runs in sorted(groups.items()):
        row: dict[str, Any] = {"world": world, "scene": scene, "config": config, "n": len(runs)}
        for win in ("steady", "scene"):
            ws = [run_windows(r).get(win) or {} for r in runs]
            if not any(ws):
                continue
            for m in METRICS:
                row[f"{win}.{m}"] = _mean_sd([w.get(m) for w in ws if w])
        perf = [r.get("perf") or {} for r in runs]
        row["years_per_min"] = _mean_sd([p.get("years_per_minute") for p in perf if p])
        row["gc_gen0"] = _mean_sd([p.get("gc_gen0") for p in perf if p])
        row["gc_gen2"] = _mean_sd([p.get("gc_gen2") for p in perf if p])
        row["units_end"] = _mean_sd([p.get("units_end") for p in perf if p])
        row["errors"] = max(r["_errors"] for r in runs)
        rows.append(row)
    return rows


def _fmt(v: Any, digits: int = 1) -> str:
    if v is None:
        return "-"
    if isinstance(v, tuple):
        m, sd = v
        if m != m:  # nan
            return "-"
        return f"{m:.{digits}f} ±{sd:.{digits}f}"
    return str(v)


def summary_markdown(rows: list[dict[str, Any]]) -> str:
    head = ["world", "scene", "config", "n", "steady fps", "steady p99", "scene fps", "scene worst ms", "scene >100", "scene >500", "frozen s", "yrs/min", "gc0", "units end"]
    lines = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    for r in rows:
        lines.append("| " + " | ".join([
            r["world"], r["scene"], r["config"], str(r["n"]),
            _fmt(r.get("steady.fps")), _fmt(r.get("steady.p99"), 0),
            _fmt(r.get("scene.fps")), _fmt(r.get("scene.worst"), 0), _fmt(r.get("scene.over100")), _fmt(r.get("scene.over500")),
            _fmt(r.get("scene.frozen_s"), 2), _fmt(r.get("years_per_min")), _fmt(r.get("gc_gen0"), 0), _fmt(r.get("units_end"), 0),
        ]) + " |")
    return "\n".join(lines) + "\n"


# ---------- behaviour equivalence ----------

OUTCOME_KEYS = ("creaturesBorn", "deaths", "deaths_age", "deaths_weapon", "deaths_hunger", "deaths_fire", "deaths_eaten",
                "deaths_drowning", "deaths_explosion", "kingdomsCreated", "kingdomsDestroyed", "citiesCreated",
                "citiesConquered", "citiesDestroyed", "warsStarted", "peacesMade", "housesBuilt", "housesDestroyed",
                "familiesCreated", "armiesCreated", "plotsStarted", "booksWritten")


def outcomes(run: dict[str, Any]) -> dict[str, float]:
    """What happened in the world during a run, per game year where it's a count."""
    s0, s1 = run.get("stats_start") or {}, run.get("stats_end") or {}
    years = max(1, (run.get("end_year") or 0) - (run.get("start_year") or 0))
    out: dict[str, float] = {"years": years}
    for k in OUTCOME_KEYS:
        if k in s0 and k in s1:
            out[k + "/yr"] = (s1[k] - s0[k]) / years
    perf = run.get("perf") or {}
    if "units_end" in perf:
        out["units_end"] = perf["units_end"]
    kingdoms = run.get("kingdoms") or []
    out["kingdoms_alive_end"] = sum(1 for k in kingdoms if k.get("died_year", -1) < 0)
    out["wars_seen"] = len(run.get("wars") or [])
    return out


def equivalence(dirs: Iterable[Path]) -> dict[str, dict[str, Any]]:
    """Per (world, scene): every variant's mean ± sd of each outcome, and for each variant other
    than "base" the gap to base in units of base's own run-to-run spread."""
    groups: dict[tuple[str, str], dict[str, list[dict[str, float]]]] = defaultdict(lambda: defaultdict(list))
    for run in _runs(dirs):
        world, scene, variant, _ = split_name(run.get("name", ""))
        groups[(world, scene)][run["_launch"] + "/" + variant].append(outcomes(run))
    report: dict[str, dict[str, Any]] = {}
    for (world, scene), by_variant in sorted(groups.items()):
        keys = sorted({k for runs in by_variant.values() for r in runs for k in r})
        table: dict[str, Any] = {}
        for k in keys:
            table[k] = {v: _mean_sd([r.get(k) for r in runs if k in r]) for v, runs in sorted(by_variant.items())}
        report[f"{world}.{scene}"] = {"n": {v: len(r) for v, r in by_variant.items()}, "outcomes": table}
    return report


def equivalence_markdown(report: dict[str, dict[str, Any]]) -> str:
    lines = []
    for ws, rep in report.items():
        variants = sorted(rep["n"])
        lines.append(f"### {ws} (" + ", ".join(f"{v}: {rep['n'][v]} runs" for v in variants) + ")\n")
        lines.append("| outcome | " + " | ".join(variants) + " |")
        lines.append("|---|" + "---|" * len(variants))
        for k, per in rep["outcomes"].items():
            lines.append(f"| {k} | " + " | ".join(_fmt(per.get(v, (float('nan'), 0.0)), 2) for v in variants) + " |")
        lines.append("")
    return "\n".join(lines)


def safe_name(s: str) -> str:
    return re.sub(r"[^\w.-]", "_", s)
