"""Generate golden outputs from the Python tools/wbox implementation for the TypeScript parity tests.

Run from anywhere (isolated mode is fine):
    python -I app/shared/wbox/tools/make_goldens.py

Writes app/shared/wbox/__golden__/inputs.json (synthetic saves) and goldens.json (expected results).
"""

from __future__ import annotations

import hashlib
import json
import random
import struct
import sys
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[3]
sys.path.insert(0, str(REPO))

from tools.wbox import (  # noqa: E402
    StitchOptions,
    decode_tiles,
    encode_tiles,
    generate_template_world,
    list_templates,
    render_map_png_bytes,
    stitch_worlds,
    summarize_save,
    verify_save,
)

OUT = HERE.parent / "__golden__"


def canon(v):
    """Integral floats -> ints so JSON matches JavaScript's number formatting."""
    if isinstance(v, bool) or v is None:
        return v
    if isinstance(v, float):
        return int(v) if v.is_integer() else v
    if isinstance(v, dict):
        return {k: canon(x) for k, x in v.items()}
    if isinstance(v, (list, tuple)):
        return [canon(x) for x in v]
    return v


def tile_hash(data) -> str:
    grid = decode_tiles(data)
    text = "\n".join(",".join(row) for row in grid)
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def png_pixels_hash(png: bytes) -> dict:
    pos = 8
    idat = b""
    w = h = 0
    while pos < len(png):
        ln = struct.unpack(">I", png[pos : pos + 4])[0]
        typ = png[pos + 4 : pos + 8]
        data = png[pos + 8 : pos + 8 + ln]
        pos += 12 + ln
        if typ == b"IHDR":
            w, h = struct.unpack(">II", data[:8])
        elif typ == b"IDAT":
            idat += data
    raw = zlib.decompress(idat)
    stride = w * 3
    rgb = bytearray()
    for y in range(h):
        row = raw[y * (stride + 1) : (y + 1) * (stride + 1)]
        assert row[0] == 0
        rgb.extend(row[1:])
    return {"width": w, "height": h, "sha256": hashlib.sha256(bytes(rgb)).hexdigest()}


TILES = [
    "deep_ocean",
    "close_ocean",
    "shallow_waters",
    "sand",
    "soil_low:grass_low",
    "soil_high:grass_high",
    "soil_low:jungle_low",
    "hills",
    "mountains",
    "summit",
    "soil_high:desert_high",
    "soil_low:road",
    "lava1",
    "soil_low:weird_modded_tile",
    "pit_close_ocean",
    "soil_high:wall_order",
]


def make_world(seed: int, w_chunks: int, h_chunks: int, n_kingdoms: int, name: str) -> dict:
    rng = random.Random(seed)
    W, H = w_chunks * 64, h_chunks * 64
    grid = []
    for y in range(H):
        row = []
        for x in range(W):
            edge = min(x, y, W - 1 - x, H - 1 - y)
            if edge < 3:
                t = "deep_ocean"
            elif edge < 5:
                t = "shallow_waters"
            else:
                t = TILES[(x // 7 + y // 5 + rng.randint(0, 2)) % len(TILES)]
            row.append(t)
        grid.append(row)
    tile_map, tile_array, tile_amounts = encode_tiles(grid)

    data = {
        "saveVersion": 17,
        "width": w_chunks,
        "height": h_chunks,
        "hotkey_tabs_data": {},
        "camera_pos_x": W / 2 + 0.25,
        "camera_pos_y": H / 2 + 0.5,
        "camera_zoom": 77.125,
        "mapStats": {
            "name": name,
            "world_time": 1234.5678 + seed,
            "history_current_year": 40 + seed,
            "world_age_id": "age_hope",
            "population": 0,
            "deaths": 10 * seed,
            "housesBuilt": 3 + seed,
            "warsStarted": 1,
        },
        "worldLaws": {"list": [{"name": "world_law_hunger"}, {"name": "world_law_rat_plague", "boolVal": False}]},
        "tileMap": tile_map,
        "tileArray": tile_array,
        "tileAmounts": tile_amounts,
        "fire": sorted(rng.sample(range(W * H), 6)),
        "conwayEater": [],
        "conwayCreator": [5],
        "frozen_tiles": sorted(rng.sample(range(W * H), 9)),
        "tiles": [],
    }
    zones_w, zones_h = w_chunks * 8, h_chunks * 8
    kingdoms, cities, actors, buildings, armies, clans, families, items = [], [], [], [], [], [], [], []
    aid = 1
    bid = 1
    cid = 1
    item_id = 1
    species = ["human", "elf", "orc", "dwarf", "rat"]
    for k in range(1, n_kingdoms + 1):
        kingdoms.append(
            {
                "id": k,
                "name": f"{name} Realm {k}",
                "motto": "Za" if k % 2 else "Ab",
                "original_actor_asset": species[k % 4],
                "color_id": k * 5,
                "renown": k * 3,
                "total_kills": k,
                "total_deaths": k * 2,
                "capitalID": cid,
                "kingID": aid,
                "past_rulers": [{"id": aid, "name": "Old"}],
            }
        )
        for c in range(2):
            zx0 = rng.randint(1, zones_w - 3)
            zy0 = rng.randint(1, zones_h - 3)
            zones = [{"x": zx0 + dx, "y": zy0 + dy} for dx in range(2) for dy in range(2)]
            if zx0 % 3 == 0:
                zones[0].pop("x")  # zero-omitted / default handling
            cities.append(
                {
                    "id": cid,
                    "name": f"City {cid}",
                    "kingdomID": k,
                    "leaderID": aid,
                    "zones": zones,
                    "equipment": {"item_storage_weapons": [item_id]},
                    "past_rulers": [{"id": aid}],
                }
            )
            for b in range(4):
                buildings.append(
                    {
                        "id": bid,
                        "asset_id": ["house_human_0", "wheat", "tree", "hall_human_1", "docks_human", "watch_tower_orc"][(bid + k) % 6],
                        "mainX": rng.randint(0, W - 1),
                        "mainY": rng.randint(0, H - 1),
                        "cityID": cid,
                    }
                )
                bid += 1
            cid += 1
        armies.append({"id": k, "id_kingdom": k, "id_captain": aid, "id_city": cid - 1, "past_captains": [{"id": aid}]})
        clans.append({"id": k, "chief_id": aid, "founder_kingdom_id": k, "past_chiefs": [{"id": aid}]})
        families.append({"id": k, "alpha_id": aid, "main_founder_id_1": aid, "founder_kingdom_id": k, "original_family_1": k})
        for a in range(5 + k):
            actor = {
                "id": aid,
                "asset_id": species[(aid + k) % len(species)],
                "x": rng.randint(0, W - 1),
                "y": rng.randint(0, H - 1),
                "civ_kingdom_id": k,
                "cityID": cid - 1,
                "army": k,
                "clan": k,
                "family": k,
                "lover": aid + 1,
                "saved_items": [item_id],
            }
            if a == 0:
                actor.pop("x")
            if a == 1:
                actor.pop("civ_kingdom_id")
            actors.append(actor)
            items.append({"id": item_id, "asset_id": "sword", "creator_id": aid, "creator_kingdom_id": k})
            item_id += 1
            aid += 1
    # A wild animal and a ruin outside any kingdom
    actors.append({"id": aid, "asset_id": "wolf", "x": 3, "y": 4})
    buildings.append({"id": bid, "asset_id": "house_human_3", "mainX": 2, "mainY": 2, "state": 4})
    wars = []
    relations = []
    for i in range(1, n_kingdoms):
        wars.append(
            {
                "id": i,
                "name": f"War {i}",
                "main_attacker": i,
                "main_defender": i + 1,
                "list_attackers": [i],
                "list_defenders": [i + 1],
                "past_attackers": [],
                "past_defenders": [],
                "died_attackers": [],
                "died_defenders": [],
                "started_by_kingdom_id": i,
                "started_by_kingdom_name": f"{name} Realm {i}",
                "total_deaths": 7 * i,
                "created_time": 100.5 * i,
                **({"died_time": 300.25, "winner": 2} if i % 2 == 0 else {}),
            }
        )
        relations.append({"id": i, "kingdom1_id": i, "kingdom2_id": i + 1, "rel_id": f"{i}_{i + 1}", "created_time": 5.5})
    data.update(
        {
            "cities": cities,
            "actors_data": actors,
            "buildings": buildings,
            "kingdoms": kingdoms,
            "clans": clans,
            "alliances": [{"id": 1, "kingdoms": [1, 2], "founder_kingdom_id": 1}] if n_kingdoms >= 2 else [],
            "wars": wars,
            "plots": [{"id": 1, "founder_id": 1, "id_target_kingdom": n_kingdoms, "supporters": [1, 2]}],
            "relations": relations,
            "cultures": [{"id": 1, "creator_id": 1, "creator_kingdom_id": 1}],
            "books": [{"id": 1, "author_id": 1, "author_kingdom_id": 1, "language_id": 1}],
            "subspecies": [{"id": 1, "species_id": "human", "skeleton_form_id": 1}],
            "languages": [{"id": 1, "creator_id": 1}],
            "religions": [{"id": 1, "creator_id": 1, "name_culture_id": 1}],
            "families": families,
            "armies": armies,
            "items": items,
        }
    )
    data["mapStats"].update(
        {
            "id_unit": aid + 1,
            "id_building": bid + 1,
            "id_kingdom": n_kingdoms + 1,
            "id_city": cid,
            "id_item": item_id,
            "id_war": n_kingdoms,
            "id_diplomacy": n_kingdoms,
            "id_army": n_kingdoms + 1,
            "id_clan": n_kingdoms + 1,
            "id_family": n_kingdoms + 1,
            "id_alliance": 2,
            "id_plot": 2,
            "id_culture": 2,
            "id_book": 2,
            "id_subspecies": 2,
            "id_language": 2,
            "id_religion": 2,
            "id_projectile": 50 + seed,
            "id_status": 70,
        }
    )
    return data


def strip_tiles(data: dict) -> dict:
    return {k: v for k, v in data.items() if k not in ("tileMap", "tileArray", "tileAmounts")}


def main() -> int:
    OUT.mkdir(parents=True, exist_ok=True)
    worlds = {
        "alpha": make_world(1, 1, 1, 2, "Alpha"),
        "beta": make_world(2, 2, 1, 3, "Beta"),
        "gamma": make_world(3, 1, 2, 1, "Gamma"),
    }
    # an empty-ish world with no entities and a missing mapStats/saveVersion
    empty = make_world(4, 1, 1, 1, "Empty")
    for sec in ("cities", "actors_data", "buildings", "kingdoms", "wars", "relations", "items", "armies", "clans", "families", "plots"):
        empty[sec] = []
    del empty["saveVersion"]
    worlds["empty"] = empty

    golden: dict = {}

    # Python's random module, for the PyRandom port
    rnd = {}
    for seed in (0, 1, 42, 1701, 2**32 + 5, 123456789012):
        r = random.Random(seed)
        seq = {"random": [r.random() for _ in range(5)], "randint": [r.randint(7, 15) for _ in range(8)], "uniform": [r.uniform(-0.025, 0.025) for _ in range(3)]}
        lst = list(range(20))
        r.shuffle(lst)
        seq["shuffle"] = lst
        seq["choice"] = [r.choice(["a", "b", "c"]) for _ in range(6)]
        seq["getrandbits32"] = [r.getrandbits(32) for _ in range(3)]
        rnd[str(seed)] = seq
    golden["random"] = rnd

    golden["round"] = [[x, round(x, 1)] for x in (0.25, 0.35, 2.675, 1.05, 12.345, 99.95, 33.333333, 0.05, 1234.5678, 5832.879758439958, 66.65)]

    golden["worlds"] = {}
    for key, data in worlds.items():
        golden["worlds"][key] = {
            "summary": canon(summarize_save(data)),
            "tile_hash": tile_hash(data),
            "verify": verify_save(data),
            "render": {
                "default": png_pixels_hash(render_map_png_bytes(data)),
                "plain": png_pixels_hash(render_map_png_bytes(data, show_kingdoms=False, show_buildings=False)),
                "scale2": png_pixels_hash(render_map_png_bytes(data, scale=2)),
            },
        }

    stitch_cases = {
        "row_default": (["alpha", "beta"], dict(name="Twin")),
        "column_border_peace": (["alpha", "gamma"], dict(name="Col", layout="column", gap_chunks=1, border_chunks=1, diplomacy_preset="peace")),
        "grid_archipelago_war": (["alpha", "beta", "gamma"], dict(name="Grid", layout="grid", gap_chunks=3, archipelago=True, diplomacy_preset="continent_war")),
        "terrain_only_noblend": (["beta", "gamma"], dict(name="Bare", mode="terrain_only", coast_blend=False, gap_chunks=2)),
        "row_gap0": (["gamma", "alpha", "empty"], dict(name="Tight", gap_chunks=0)),
        "archipelago_seed7": (["alpha", "beta"], dict(name="Isles", gap_chunks=4, border_chunks=2, archipelago=True, seed=7)),
    }
    golden["stitch"] = {}
    for case, (keys, opts) in stitch_cases.items():
        merged = stitch_worlds([worlds[k] for k in keys], StitchOptions(**opts))
        golden["stitch"][case] = {
            "worlds": keys,
            "options": opts,
            "result": canon(strip_tiles(merged)),
            "tileMap": merged["tileMap"],
            "tile_hash": tile_hash(merged),
            "verify": verify_save(merged),
            "summary": canon(summarize_save(merged)),
        }

    # verify_save on broken saves
    broken = {}
    b1 = json.loads(json.dumps(worlds["alpha"]))
    b1["tileAmounts"][3][0] += 1
    broken["rle_sum"] = b1
    b2 = json.loads(json.dumps(worlds["alpha"]))
    b2["kingdoms"][1]["id"] = b2["kingdoms"][0]["id"]
    b2["fire"].append(64 * 64)
    broken["dup_and_fire"] = b2
    b3 = json.loads(json.dumps(worlds["beta"]))
    b3["mapStats"]["id_unit"] = 2
    b3["actors_data"][0]["x"] = 999
    b3["buildings"][0]["mainY"] = -1
    b3["cities"][0]["zones"][0]["x"] = 99
    b3["relations"][0]["rel_id"] = "nope"
    broken["bounds"] = b3
    b4 = json.loads(json.dumps(worlds["gamma"]))
    b4["tileArray"].pop()
    b4["items"][0]["id"] = 0
    broken["rows_and_ids"] = b4
    golden["verify_broken"] = {k: verify_save(v) for k, v in broken.items()}

    golden["templates"] = {}
    for meta in list_templates():
        data = generate_template_world(meta["id"])
        golden["templates"][meta["id"]] = {
            "meta": meta,
            "tileMap": data["tileMap"],
            "tileArray": data["tileArray"],
            "tileAmounts": data["tileAmounts"],
            "tile_hash": tile_hash(data),
            "summary": canon(summarize_save(data)),
            "render": png_pixels_hash(render_map_png_bytes(data)),
        }

    (OUT / "inputs.json").write_text(json.dumps({"worlds": worlds, "broken": broken}, separators=(",", ":")), encoding="utf-8")
    (OUT / "goldens.json").write_text(json.dumps(golden, separators=(",", ":")), encoding="utf-8")
    print("wrote", OUT)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
