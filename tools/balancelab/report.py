"""Turn lab results into numbers you can compare: one row per run, balance flags, and a
Catppuccin Mocha HTML page with small charts (plus the same summary as Markdown)."""

from __future__ import annotations

import csv
import html
import json
import statistics
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

CLASSIC = {"human", "elf", "orc", "dwarf"}


def _f(v: Any, default: float = 0.0) -> float:
    try:
        return float(v)
    except (TypeError, ValueError):
        return default


@dataclass
class RunSummary:
    session: str
    preset: str
    profile: str
    name: str
    years: int = 0
    samples: list[dict] = field(default_factory=list)
    kingdoms_start: int = 0
    kingdoms_end: int = 0
    kingdoms_peak: int = 0
    classic_end: int = 0
    creature_end: int = 0
    warden_end: int = 0
    creature_share_max: float = 0.0
    creature_share_end: float = 0.0
    top_share_max: float = 0.0
    top_kingdom_end: str = ""
    wars_started: int = 0
    wars_ended: int = 0
    war_years_median: float = 0.0
    war_outcomes: dict[str, int] = field(default_factory=dict)
    wars_per_century: float = 0.0
    longest_peace_years: int = 0
    coups: int = 0
    takeovers: int = 0
    spies: int = 0
    living_founded: int = 0
    kingdoms_founded: int = 0
    kingdoms_fallen: int = 0
    creature_kingdoms_founded: int = 0
    warden_wars: int = 0
    warden_wars_lost: int = 0
    tier_end: list[int] = field(default_factory=lambda: [0, 0, 0, 0])
    vehicles_max: int = 0
    eras_end: list[int] = field(default_factory=lambda: [0, 0, 0, 0, 0])
    units_max: int = 0
    fps_mean: float = 0.0
    worst_frame_ms: float = 0.0
    errors: int = 0
    alien_threat_share: float = 0.0
    perf: dict = field(default_factory=dict)  # the harness's steady-state frame summary (after warm-up)
    flags: list[str] = field(default_factory=list)

    @property
    def key(self) -> str:
        return f"{self.session} / {self.name}"


def _read_csv(p: Path) -> list[dict]:
    with p.open(newline="", encoding="utf-8") as f:
        return list(csv.DictReader(f))


def summarize_dir(d: Path) -> list[RunSummary]:
    session = json.loads((d / "session.json").read_text(encoding="utf-8")) if (d / "session.json").is_file() else {}
    res_p = d / "lab_result.json"
    result = json.loads(res_p.read_text(encoding="utf-8")) if res_p.is_file() else {"runs": []}
    errors = len(result.get("errors", []))
    out = []
    for run in result.get("runs", []):
        name = run.get("name", "?")
        csv_name = Path(str(run.get("csv", ""))).name or f"lab_{name}.csv"
        rows = _read_csv(d / csv_name) if (d / csv_name).is_file() else []
        s = RunSummary(session=session.get("label", d.name), preset=session.get("preset", "classic"), profile=session.get("profile", "classic"), name=name)
        s.errors = errors
        fill(s, rows, run)
        out.append(s)
    return out


def fill(s: RunSummary, rows: list[dict], run: dict) -> None:
    s.samples = rows
    if rows:
        first, last = rows[0], rows[-1]
        s.years = int(_f(last["year"]) - _f(first["year"]))
        ks = [int(_f(r["kingdoms"])) for r in rows]
        s.kingdoms_start, s.kingdoms_end, s.kingdoms_peak = ks[0], ks[-1], max(ks)
        s.classic_end = int(_f(last["kingdoms_classic"]))
        s.creature_end = int(_f(last["kingdoms_creature"]))
        s.warden_end = int(_f(last["kingdoms_warden"]))
        s.creature_share_max = max(_f(r["creature_pop_share"]) for r in rows)
        s.creature_share_end = _f(last["creature_pop_share"])
        # ignore the first sample: a seeded fresh world starts with one-city realms
        s.top_share_max = max((_f(r["top_kingdom_share"]) for r in rows[1:] or rows), default=0.0)
        s.top_kingdom_end = last.get("top_kingdom", "")
        s.coups = int(_f(last.get("coups")) - _f(first.get("coups")))
        s.takeovers = int(_f(last.get("peaceful_takeovers")) - _f(first.get("peaceful_takeovers")))
        s.spies = int(_f(last.get("spies_dispatched")) - _f(first.get("spies_dispatched")))
        s.living_founded = int(_f(last.get("living_founded")) - _f(first.get("living_founded")))
        s.tier_end = [int(_f(last.get(f"ma_tier{i}"))) for i in range(4)]
        s.vehicles_max = max(int(_f(r.get("ma_vehicles"))) for r in rows)
        s.eras_end = [int(_f(last.get(f"era{i}"))) for i in range(1, 6)]
        s.units_max = max(int(_f(r["units"])) for r in rows)
        fps = [_f(r["fps_avg"]) for r in rows if _f(r["fps_avg"]) > 0]
        s.fps_mean = round(statistics.mean(fps), 1) if fps else 0.0
        s.worst_frame_ms = max(_f(r["frame_worst_ms"]) for r in rows)
        threat = [str(r.get("alien_threat", "")).lower() == "true" for r in rows if "alien_threat" in r]
        s.alien_threat_share = round(sum(threat) / len(threat), 2) if threat else 0.0

    s.perf = run.get("perf") or {}
    wars = run.get("wars", [])
    start_year = int(run.get("start_year", 0) or 0)
    end_year = int(run.get("end_year", start_year) or start_year)
    new_wars = [w for w in wars if int(w.get("start_year", 0)) >= start_year]
    s.wars_started = len(new_wars)
    ended = [w for w in wars if int(w.get("end_year", -1)) >= 0]
    s.wars_ended = len(ended)
    durations = [int(w["end_year"]) - int(w["start_year"]) for w in ended]
    s.war_years_median = float(statistics.median(durations)) if durations else 0.0
    for w in ended:
        k = w.get("winner") or "Unknown"
        s.war_outcomes[k] = s.war_outcomes.get(k, 0) + 1
    span = max(1, end_year - start_year)
    s.wars_per_century = round(s.wars_started * 100 / span, 1)
    s.warden_wars = sum(1 for w in wars if w.get("warden_involved"))
    s.warden_wars_lost = sum(1 for w in ended if w.get("warden_involved") and _warden_lost(w, run))
    s.longest_peace_years = _longest_peace(wars, start_year, end_year)

    kingdoms = run.get("kingdoms", [])
    born = [k for k in kingdoms if int(k.get("born_year", 0)) > start_year]
    s.kingdoms_founded = len(born)
    s.creature_kingdoms_founded = sum(1 for k in born if not k.get("warden") and str(k.get("species", "")).lower() not in CLASSIC)
    s.kingdoms_fallen = sum(1 for k in kingdoms if int(k.get("died_year", -1)) >= 0)
    s.flags = flags(s)


def _warden_lost(w: dict, run: dict) -> bool:
    wardens = {k.get("name") for k in run.get("kingdoms", []) if k.get("warden")}
    winner = w.get("winner", "")
    if w.get("attacker") in wardens:
        return winner == "Defenders"
    if w.get("defender") in wardens:
        return winner == "Attackers"
    return False


def _longest_peace(wars: list[dict], start: int, end: int) -> int:
    """Longest stretch of years with no war running at all."""
    if end <= start:
        return 0
    busy = [False] * (end - start + 1)
    for w in wars:
        a = max(start, int(w.get("start_year", start)))
        b = int(w.get("end_year", -1))
        b = end if b < 0 else min(end, b)
        for y in range(a, b + 1):
            busy[y - start] = True
    best = cur = 0
    for x in busy:
        cur = 0 if x else cur + 1
        best = max(best, cur)
    return best


def flags(s: RunSummary) -> list[str]:
    out = []
    if s.years < 30:
        out.append("short run (<30 years): trends are weak")
    if s.top_share_max > 0.6:
        out.append(f"dominance: one kingdom held {s.top_share_max:.0%} of all people")
    if s.creature_share_max > 0.6:
        out.append(f"creature takeover: creature realms held {s.creature_share_max:.0%} of people")
    if s.kingdoms_end <= 2 and s.kingdoms_start > 4:
        out.append(f"collapse: {s.kingdoms_start} kingdoms down to {s.kingdoms_end}")
    if s.years >= 60 and s.longest_peace_years >= max(60, s.years * 0.6):
        out.append(f"quiet: {s.longest_peace_years} years without any war")
    if s.years >= 50 and s.wars_per_century > 60:
        out.append(f"war spam: {s.wars_per_century} wars per century")
    if s.coups + s.takeovers >= max(4, s.kingdoms_start // 2):
        out.append(f"espionage merges {s.coups + s.takeovers} realms (coups {s.coups}, peaceful {s.takeovers})")
    if sum(s.tier_end) and s.tier_end[3] / max(1, sum(s.tier_end)) > 0.5:
        out.append(f"tier 3 sweep: {s.tier_end[3]} of {sum(s.tier_end)} kingdoms at tier 3")
    if s.warden_wars >= 3 and s.warden_wars_lost / max(1, s.warden_wars) > 0.5:
        out.append(f"Wardens lose {s.warden_wars_lost} of {s.warden_wars} wars")
    if s.alien_threat_share >= 0.5:
        out.append(f"alien coalition active {s.alien_threat_share:.0%} of the time (no wars between non-alien realms)")
    if s.fps_mean and s.fps_mean < 20:
        out.append(f"slow: {s.fps_mean} fps on average")
    if s.errors:
        out.append(f"{s.errors} errors logged")
    return out


# ---------- output ----------

COLUMNS = [
    ("run", lambda s: s.key), ("preset", lambda s: s.preset), ("profile", lambda s: s.profile), ("years", lambda s: s.years),
    ("kingdoms start→end (peak)", lambda s: f"{s.kingdoms_start}→{s.kingdoms_end} ({s.kingdoms_peak})"),
    ("classic/creature/warden at end", lambda s: f"{s.classic_end}/{s.creature_end}/{s.warden_end}"),
    ("founded / fallen", lambda s: f"{s.kingdoms_founded} / {s.kingdoms_fallen}"),
    ("creature people max", lambda s: f"{s.creature_share_max:.0%}"),
    ("top kingdom max", lambda s: f"{s.top_share_max:.0%}"),
    ("wars (per century)", lambda s: f"{s.wars_started} ({s.wars_per_century})"),
    ("median war years", lambda s: s.war_years_median),
    ("longest peace", lambda s: s.longest_peace_years),
    ("coups / peaceful", lambda s: f"{s.coups} / {s.takeovers}"),
    ("ModernAge tiers 0-3", lambda s: "-".join(map(str, s.tier_end))),
    ("fps", lambda s: s.fps_mean),
    ("worst frame ms", lambda s: int(s.worst_frame_ms)),
    ("steady fps / p99 ms", lambda s: f"{s.perf.get('fps', '')} / {s.perf.get('frame_ms_p99', '')}" if s.perf else ""),
    ("years per minute", lambda s: s.perf.get("years_per_minute", "") if s.perf else ""),
]


def to_markdown(runs: list[RunSummary]) -> str:
    lines = ["| " + " | ".join(c for c, _ in COLUMNS) + " |", "|" + "---|" * len(COLUMNS)]
    for s in runs:
        lines.append("| " + " | ".join(str(f(s)) for _, f in COLUMNS) + " |")
    lines.append("")
    for s in runs:
        if s.flags:
            lines.append(f"- **{s.key}**: " + "; ".join(s.flags))
    return "\n".join(lines) + "\n"


MOCHA = {"base": "#1e1e2e", "mantle": "#181825", "crust": "#11111b", "surface0": "#313244", "surface1": "#45475a", "text": "#cdd6f4", "subtext0": "#a6adc8", "overlay1": "#7f849c", "mauve": "#cba6f7", "peach": "#fab387", "green": "#a6e3a1", "red": "#f38ba8", "blue": "#89b4fa", "yellow": "#f9e2af"}


def _spark(values: list[float], color: str, w: int = 160, h: int = 36, vmax: float | None = None) -> str:
    if len(values) < 2:
        return ""
    top = vmax if vmax is not None else (max(values) or 1)
    pts = " ".join(f"{i * w / (len(values) - 1):.1f},{h - 2 - (v / top) * (h - 4):.1f}" for i, v in enumerate(values))
    return f'<svg width="{w}" height="{h}" viewBox="0 0 {w} {h}" role="img"><polyline fill="none" stroke="{color}" stroke-width="1.6" points="{pts}"/></svg>'


def to_html(runs: list[RunSummary], title: str = "Balance Lab") -> str:
    m = MOCHA
    head = "".join(f"<th>{html.escape(c)}</th>" for c, _ in COLUMNS)
    body = ""
    for s in runs:
        body += "<tr>" + "".join(f"<td>{html.escape(str(f(s)))}</td>" for _, f in COLUMNS) + "</tr>"
    cards = ""
    for s in runs:
        ks = [_f(r["kingdoms"]) for r in s.samples]
        cs = [_f(r["creature_pop_share"]) for r in s.samples]
        wars = [_f(r["active_wars"]) for r in s.samples]
        top = [_f(r["top_kingdom_share"]) for r in s.samples]
        fl = "".join(f"<li>{html.escape(x)}</li>" for x in s.flags) or f'<li style="color:{m["green"]}">no balance flags</li>'
        cards += f"""<section class="card"><h3>{html.escape(s.key)}</h3><div class="meta">{html.escape(s.preset)} · {html.escape(s.profile)} · {s.years} years</div>
<div class="charts"><div><span>kingdoms</span>{_spark(ks, m['mauve'])}</div><div><span>active wars</span>{_spark(wars, m['red'])}</div>
<div><span>creature share of people</span>{_spark(cs, m['peach'], vmax=1)}</div><div><span>largest kingdom share</span>{_spark(top, m['blue'], vmax=1)}</div></div>
<ul>{fl}</ul></section>"""
    return f"""<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{html.escape(title)}</title>
<style>:root{{color-scheme:dark}}body{{background:{m['base']};color:{m['text']};font:14px/1.45 system-ui,sans-serif;margin:0;padding:24px}}
h1{{font-size:20px;margin:0 0 16px}}h3{{margin:0;font-size:15px}}.meta{{color:{m['subtext0']};font-size:12px;margin:2px 0 8px}}
.wrap{{overflow-x:auto;border:1px solid {m['surface1']};border-radius:8px;background:{m['mantle']}}}
table{{border-collapse:collapse;width:100%;font-size:12px}}th,td{{padding:6px 8px;border-bottom:1px solid {m['surface0']};text-align:left;white-space:nowrap}}
th{{color:{m['subtext0']};font-weight:600;background:{m['crust']}}}.grid{{display:grid;grid-template-columns:repeat(auto-fill,minmax(360px,1fr));gap:12px;margin-top:16px}}
.card{{background:{m['mantle']};border:1px solid {m['surface1']};border-radius:8px;padding:12px}}.charts{{display:grid;grid-template-columns:1fr 1fr;gap:6px}}
.charts span{{display:block;color:{m['overlay1']};font-size:11px}}ul{{margin:8px 0 0;padding-left:18px;color:{m['yellow']};font-size:12px}}</style></head>
<body><h1>{html.escape(title)}</h1><div class="wrap"><table><thead><tr>{head}</tr></thead><tbody>{body}</tbody></table></div><div class="grid">{cards}</div></body></html>"""


def build_report(dirs: list[Path], out_html: Path | None, out_md: Path | None, title: str = "Balance Lab") -> list[RunSummary]:
    runs: list[RunSummary] = []
    for d in dirs:
        runs.extend(summarize_dir(d))
    if out_html:
        out_html.write_text(to_html(runs, title), encoding="utf-8")
    if out_md:
        out_md.write_text(to_markdown(runs), encoding="utf-8")
    return runs
