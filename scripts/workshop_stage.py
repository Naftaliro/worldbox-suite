#!/usr/bin/env python3
"""Get the suite mods ready for the Steam Workshop (Python 3 stdlib only).

    python scripts/workshop_stage.py stage <out dir> [--mods CoreScale,EraChronicle]
        Clean upload folders: only what a release ships (mod.json, the icon/preview, Code,
        Locales, GameResources, WebClient). No player data, no .suite_sha, no build output.
        Each one is checked the way Steam and NeoModLoader's uploader will see it.

    python scripts/workshop_stage.py check <folder> [<folder> ...]
        Check folders NeoModLoader would upload from, e.g. the game's Mods/<Folder>: lists every
        file its uploader would publish that isn't part of the release (settings, chronicles).

    python scripts/workshop_stage.py previews
        (Re)make each mod's preview.png (512x512, a pixel-exact upscale of icon.png).

    python scripts/workshop_stage.py harvest-ids <game Mods dir>
        After uploading: copy the Workshop ids NeoModLoader wrote into the installed mod.json
        files (steam_id) back into the repo's mod.json files.

NeoModLoader's uploader (services/ModWorkshopService.cs) uploads the folder the mod was loaded
from, skipping names that start with '.', bin/obj/Properties/packages* folders and folders the
mod's .gitignore lists. Its preview is the mod.json iconPath image with NML's disclosure badge
drawn on. See docs/WORKSHOP.md.
"""

from __future__ import annotations

import argparse
import json
import re
import shutil
import struct
import sys
import zlib
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent

# What a release of a suite mod is made of (the app's MANAGED_ITEMS)
MANAGED_ITEMS = ("mod.json", "icon.png", "preview.png", "Code", "Locales", "GameResources", "WebClient")
# Never part of an upload, wherever they turn up
PLAYER_FILE = re.compile(r"(^|/)([^/]*_config\.json|chronicles(/.*)?|portal_queue[^/]*|[^/]*\.migrated|[^/]*\.migrating|[^/]*\.tmp(-[^/]*)?|[^/]*\.corrupt-[^/]*)$", re.I)
BUILD_JUNK = {"bin", "obj", "Properties", "packages"}
JUNK_FILES = re.compile(r"(\.csproj|\.csproj\.user|\.sln|\.pdb|\.dll|Thumbs\.db|desktop\.ini)$", re.I)

# Steam's limits (ISteamUGC / k_cchPublishedDocument*)
TITLE_MAX = 128
DESCRIPTION_MAX = 8000
TAG_LIST_MAX = 1024
PREVIEW_MAX_BYTES = 1024 * 1024
PREVIEW_MIN_SIDE = 512
# NML's categories (CoreConstants.ModCategories) and the text its description adds
NML_CATEGORIES = {"Gameplay", "Traits", "Civilizations", "Items", "Creatures", "Buildings", "Visuals", "UI & QoL", "Worldgen", "Library / API"}
NML_DESCRIPTION_EXTRA = 420


def suite_mod_dirs() -> dict[str, Path]:
    out: dict[str, Path] = {}
    for parent in ("mods", "expansions"):
        for d in sorted((REPO_ROOT / parent).iterdir()):
            if d.is_dir() and (d / "mod.json").is_file():
                out[d.name] = d
    return out


def nml_uid(raw: str) -> str:
    return re.sub(r"[^A-Za-z0-9]", "_", raw).upper()


# ---------- PNG (8-bit, non-interlaced: what the icons are) ----------


def read_png(path: Path) -> tuple[int, int, list[bytes]]:
    """Width, height and rows of RGBA bytes."""
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    pos, idat, palette, trns = 8, b"", b"", b""
    width = height = bit_depth = color_type = interlace = 0
    while pos < len(data):
        length, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", body)
        elif kind == b"PLTE":
            palette = body
        elif kind == b"tRNS":
            trns = body
        elif kind == b"IDAT":
            idat += body
        elif kind == b"IEND":
            break
    if bit_depth != 8 or interlace or color_type not in (0, 2, 3, 4, 6):
        raise ValueError(f"unsupported PNG (bit depth {bit_depth}, color type {color_type}, interlace {interlace})")
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color_type]
    raw = zlib.decompress(idat)
    stride = width * channels
    rows: list[bytes] = []
    prev = bytearray(stride)
    i = 0
    for _ in range(height):
        f = raw[i]
        line = bytearray(raw[i + 1:i + 1 + stride])
        i += 1 + stride
        for x in range(stride):
            a = line[x - channels] if x >= channels else 0
            b = prev[x]
            c = prev[x - channels] if x >= channels else 0
            if f == 1:
                line[x] = (line[x] + a) & 255
            elif f == 2:
                line[x] = (line[x] + b) & 255
            elif f == 3:
                line[x] = (line[x] + ((a + b) >> 1)) & 255
            elif f == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        prev = line
        rgba = bytearray()
        for x in range(width):
            px = line[x * channels:(x + 1) * channels]
            if color_type == 6:
                rgba += px
            elif color_type == 2:
                rgba += px + b"\xff"
            elif color_type == 0:
                rgba += bytes((px[0], px[0], px[0], 255))
            elif color_type == 4:
                rgba += bytes((px[0], px[0], px[0], px[1]))
            else:
                idx = px[0]
                rgba += palette[idx * 3:idx * 3 + 3] + bytes((trns[idx] if idx < len(trns) else 255,))
        rows.append(bytes(rgba))
    return width, height, rows


def write_png(path: Path, width: int, height: int, rows: list[bytes]) -> None:
    def chunk(kind: bytes, body: bytes) -> bytes:
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + r for r in rows)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    path.write_bytes(png)


def upscale(rows: list[bytes], width: int, factor: int) -> list[bytes]:
    out = []
    for r in rows:
        line = b"".join(r[x * 4:(x + 1) * 4] * factor for x in range(width))
        out.extend([line] * factor)
    return out


def image_size(path: Path) -> tuple[str, int, int]:
    """(format, width, height) for PNG, JPEG or GIF; raises if it's none of those."""
    data = path.read_bytes()
    if data[:8] == b"\x89PNG\r\n\x1a\n":
        w, h = struct.unpack(">II", data[16:24])
        return "png", w, h
    if data[:6] in (b"GIF87a", b"GIF89a"):
        w, h = struct.unpack("<HH", data[6:10])
        return "gif", w, h
    if data[:2] == b"\xff\xd8":
        i = 2
        while i < len(data) - 9:
            if data[i] != 0xFF:
                i += 1
                continue
            marker = data[i + 1]
            if marker in (0xC0, 0xC1, 0xC2):
                h, w = struct.unpack(">HH", data[i + 5:i + 9])
                return "jpg", w, h
            i += 2 + struct.unpack(">H", data[i + 2:i + 4])[0]
        raise ValueError("JPEG without a size")
    raise ValueError("not a PNG, JPEG or GIF")


# ---------- what NML's uploader would publish ----------


def gitignored_dirs(folder: Path) -> list[str]:
    gi = folder / ".gitignore"
    if not gi.is_file():
        return []
    return [ln.strip().strip("/") for ln in gi.read_text(encoding="utf-8", errors="replace").splitlines() if ln.strip() and not ln.startswith("#")]


def nml_upload_files(folder: Path) -> list[str]:
    """Relative paths NML's CopyModFiles would copy from this folder (roughly: its .gitignore
    support is approximated by exact folder names/paths)."""
    ignored = gitignored_dirs(folder)
    out: list[str] = []

    def walk(d: Path, rel: str) -> None:
        for p in sorted(d.iterdir()):
            r = f"{rel}/{p.name}" if rel else p.name
            if p.is_dir():
                if p.name.startswith(".") or p.name in BUILD_JUNK or p.name.startswith("packages") or r in ignored or p.name in ignored:
                    continue
                walk(p, r)
            elif not p.name.startswith("."):
                out.append(r)

    walk(folder, "")
    return out


def release_files(folder: Path) -> list[str]:
    out = []
    for item in MANAGED_ITEMS:
        p = folder / item
        if p.is_file():
            out.append(item)
        elif p.is_dir():
            out += [f"{item}/{q.relative_to(p).as_posix()}" for q in sorted(p.rglob("*")) if q.is_file()]
    return out


def keep(rel: str) -> bool:
    parts = rel.split("/")
    if any(x.startswith(".") for x in parts) or any(x in BUILD_JUNK for x in parts[:-1]):
        return False
    return not PLAYER_FILE.search(rel) and not JUNK_FILES.search(parts[-1])


# ---------- checks ----------


def check_mod(folder: Path, label: str | None = None) -> tuple[list[str], list[str]]:
    """(errors, warnings) for one mod folder as NML would upload it."""
    label = label or folder.name
    errors: list[str] = []
    warnings: list[str] = []
    try:
        decl = json.loads((folder / "mod.json").read_text(encoding="utf-8-sig"))
    except Exception as e:  # noqa: BLE001
        return [f"{label}: mod.json can't be read ({e})"], []
    for key in ("name", "author", "version", "description", "GUID", "iconPath"):
        if not str(decl.get(key, "")).strip():
            errors.append(f"{label}: mod.json has no {key}")
    name = str(decl.get("name", ""))
    if len(name) > TITLE_MAX:
        errors.append(f"{label}: name is {len(name)} characters; a Workshop title can have {TITLE_MAX}")
    desc = str(decl.get("description", ""))
    if len(desc) + NML_DESCRIPTION_EXTRA > DESCRIPTION_MAX:
        errors.append(f"{label}: description is too long for the Workshop once NML adds its lines ({len(desc)} + ~{NML_DESCRIPTION_EXTRA} > {DESCRIPTION_MAX})")
    tags = decl.get("tags") or []
    if not isinstance(tags, list) or not all(isinstance(t, str) for t in tags):
        errors.append(f"{label}: tags must be a list of text")
    else:
        unknown = [t for t in tags if t not in NML_CATEGORIES]
        if unknown:
            warnings.append(f"{label}: tags NML doesn't list as categories: {', '.join(unknown)}")
        if len(",".join(["Mod", "Human Authored", *tags])) > TAG_LIST_MAX:
            errors.append(f"{label}: too many tags for Steam")
        if not tags:
            warnings.append(f"{label}: no tags; pick categories in NML's upload window or add \"tags\" to mod.json")
    for dep_key in ("Dependencies", "IncompatibleWith"):
        if decl.get(dep_key):
            warnings.append(f"{label}: mod.json {dep_key} = {decl[dep_key]} (the suite mods are meant to run alone)")
    if decl.get("steam_id"):
        warnings.append(f"{label}: steam_id {decl['steam_id']}: NML will offer Update for that item")

    icon = folder / str(decl.get("iconPath", ""))
    if not icon.is_file():
        errors.append(f"{label}: iconPath {decl.get('iconPath')!r} doesn't exist; NML would upload its own logo as the preview")
    else:
        try:
            fmt, w, h = image_size(icon)
            size = icon.stat().st_size
            if size >= PREVIEW_MAX_BYTES:
                errors.append(f"{label}: preview {icon.name} is {size} bytes; Steam takes under 1 MB")
            if fmt != "png":
                warnings.append(f"{label}: preview is {fmt}; NML redraws it as PNG with its badge (PNG keeps it exact)")
            if min(w, h) < PREVIEW_MIN_SIDE:
                badge = min(240, max(60, w // 3))
                warnings.append(f"{label}: preview {icon.name} is {w}x{h}; Steam shows previews big and NML's badge is {badge} px wide, so use {PREVIEW_MIN_SIDE}x{PREVIEW_MIN_SIDE} or more (scripts/workshop_stage.py previews)")
            if w != h:
                warnings.append(f"{label}: preview is {w}x{h}; the Workshop grid crops to a square")
        except ValueError as e:
            errors.append(f"{label}: preview {icon.name}: {e}")

    published = nml_upload_files(folder)
    extra = [r for r in published if not keep(r) or r.split("/")[0] not in MANAGED_ITEMS]
    if extra:
        errors.append(f"{label}: NML would also publish files that aren't part of the mod: {', '.join(extra[:12])}{' ...' if len(extra) > 12 else ''}")
    total = sum((folder / r).stat().st_size for r in published)
    if total > 100 * 1024 * 1024:
        warnings.append(f"{label}: {total // (1024 * 1024)} MB is a big Workshop item")
    return errors, warnings


# ---------- commands ----------


def stage(out_dir: Path, only: list[str] | None, force: bool) -> int:
    mods = suite_mod_dirs()
    names = only or list(mods)
    unknown = [n for n in names if n not in mods]
    if unknown:
        print(f"not suite mods: {', '.join(unknown)}", file=sys.stderr)
        return 2
    out_dir = out_dir.resolve()
    if REPO_ROOT in out_dir.parents or out_dir == REPO_ROOT:
        # inside the repo is fine only under local/ (ignored by git)
        if (REPO_ROOT / "local") not in out_dir.parents and out_dir != REPO_ROOT / "local":
            print("put the upload folders outside the repo (or under local/)", file=sys.stderr)
            return 2
    failed = 0
    for name in names:
        src = mods[name]
        dst = out_dir / name
        if dst.exists():
            if not force:
                print(f"{dst} exists (use --force to replace it)", file=sys.stderr)
                return 2
            shutil.rmtree(dst)
        files = [r for r in release_files(src) if keep(r)]
        for rel in files:
            target = dst / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(src / rel, target)
        errors, warnings = check_mod(dst, name)
        size = sum((dst / r).stat().st_size for r in files)
        status = "FAIL" if errors else "ok"
        print(f"[{status}] {name}: {len(files)} files, {size / 1024:.0f} KB -> {dst}")
        for w in warnings:
            print(f"   warning: {w}")
        for e in errors:
            print(f"   error: {e}")
        failed += bool(errors)
    return 1 if failed else 0


def check(folders: list[Path]) -> int:
    failed = 0
    for f in folders:
        if not (f / "mod.json").is_file():
            print(f"[skip] {f}: no mod.json")
            continue
        errors, warnings = check_mod(f, str(f))
        print(f"[{'FAIL' if errors else 'ok'}] {f}")
        for w in warnings:
            print(f"   warning: {w}")
        for e in errors:
            print(f"   error: {e}")
        failed += bool(errors)
    return 1 if failed else 0


def previews(size: int = 512) -> int:
    for name, d in suite_mod_dirs().items():
        w, h, rows = read_png(d / "icon.png")
        if w != h or size % w:
            print(f"{name}: icon.png is {w}x{h}; can't upscale it exactly to {size}", file=sys.stderr)
            return 1
        write_png(d / "preview.png", size, size, upscale(rows, w, size // w))
        print(f"{name}: preview.png {size}x{size} ({(d / 'preview.png').stat().st_size} bytes)")
    return 0


def harvest_ids(mods_dir: Path) -> int:
    changed = 0
    for name, d in suite_mod_dirs().items():
        installed = mods_dir / name / "mod.json"
        if not installed.is_file():
            continue
        try:
            steam_id = json.loads(installed.read_text(encoding="utf-8-sig")).get("steam_id")
        except ValueError:
            print(f"{installed}: can't read it", file=sys.stderr)
            continue
        if not steam_id or str(steam_id) == "0":
            continue
        repo = d / "mod.json"
        raw = repo.read_bytes()
        decl = json.loads(raw.decode("utf-8-sig"))
        if str(decl.get("steam_id", "")) == str(steam_id):
            continue
        decl["steam_id"] = int(steam_id)
        text = json.dumps(decl, indent=2, ensure_ascii=False) + "\n"
        repo.write_bytes((text.replace("\n", "\r\n") if b"\r\n" in raw else text).encode("utf-8"))
        print(f"{name}: steam_id {steam_id}")
        changed += 1
    print(f"{changed} mod.json file(s) updated" if changed else "no new Workshop ids")
    return 0


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("stage", help="build clean upload folders")
    s.add_argument("out", type=Path)
    s.add_argument("--mods", help="comma-separated folder names (default: all)")
    s.add_argument("--force", action="store_true", help="replace upload folders that exist")
    c = sub.add_parser("check", help="check folders NML would upload from")
    c.add_argument("folders", type=Path, nargs="+")
    sub.add_parser("previews", help="make 512x512 preview.png files from icon.png")
    h = sub.add_parser("harvest-ids", help="copy Workshop ids from installed mod.json files into the repo")
    h.add_argument("mods_dir", type=Path)
    a = ap.parse_args(argv)
    try:
        sys.stdout.reconfigure(encoding="utf-8")  # type: ignore[attr-defined]
    except Exception:
        pass
    if a.cmd == "stage":
        return stage(a.out, [m.strip() for m in a.mods.split(",") if m.strip()] if a.mods else None, a.force)
    if a.cmd == "check":
        return check(a.folders)
    if a.cmd == "previews":
        return previews()
    if a.cmd == "harvest-ids":
        return harvest_ids(a.mods_dir)
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
