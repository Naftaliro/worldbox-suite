"""Balance Lab: the parts that don't need the game (backup/restore, presets, records, reports)."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

from tools.balancelab import deploy, safety
from tools.balancelab.env import SUITE_FOLDERS, Env
from tools.balancelab.report import RunSummary, fill, to_html, to_markdown


def make_env(root: Path) -> Env:
    game = root / "game"
    user = root / "user"
    (game / "Mods" / "GrandWarfare").mkdir(parents=True)
    (game / "Mods" / "GrandWarfare" / "mod.json").write_text(json.dumps({"name": "GrandWarfare", "GUID": "dev.3hz.worldbox.grandwarfare"}))
    (game / "Mods" / "GrandWarfare" / "grandwarfare_config.json").write_text(json.dumps({"EnableEspionage": True, "NavalAttackRangeTiles": 30.5}))
    nml = game / "worldbox_Data" / "StreamingAssets" / "mods" / "NML"
    (nml / "CompiledMods").mkdir(parents=True)
    (nml / "CompiledMods" / "X.dll").write_bytes(b"dll")
    (nml / "mod_compile_records.json").write_text('{"DEV_3HZ_WORLDBOX_MODERNAGE": {"disabled": true, "mod_id": "DEV_3HZ_WORLDBOX_MODERNAGE", "timestamp": 639001234567890123, "compile_timestamp": 639001234567890999}}')
    (user / "saves" / "save1").mkdir(parents=True)
    (user / "saves" / "save1" / "map.wbox").write_bytes(b"world")
    (user / "autosaves" / "111").mkdir(parents=True)
    (user / "autosaves" / "111" / "map.wbax").write_bytes(b"auto")
    (user / "Player.log").write_text("log")
    (user / "mods_config").mkdir()
    (user / "mods_config" / "keep.config").write_text("someone else's BasicMod config")
    return Env(game_dir=game, user_dir=user, lock_dir=root / "GAME_LOCK")


class BackupRestoreTests(unittest.TestCase):
    def test_round_trip_undoes_everything_a_session_does(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            env = make_env(root)
            b = safety.backup(env, root / "backup")
            self.assertEqual(safety.differences(env, b), [])

            # what a session does: new mods, edited configs, records, compiled dlls, new autosave, log
            (env.mods_dir / "BalanceLabQA").mkdir()
            (env.mods_dir / "BalanceLabQA" / "mod.json").write_text("{}")
            (env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").write_text("{}")
            (env.compiled_dir / "X.dll").write_bytes(b"new")
            (env.compiled_dir / "Y.dll").write_bytes(b"y")
            (env.user_dir / "autosaves" / "222").mkdir()
            (env.user_dir / "autosaves" / "222" / "map.wbax").write_bytes(b"new auto")
            (env.user_dir / "autosaves" / "111" / "map.wbax").unlink()  # rotated away
            (env.user_dir / "Player.log").write_text("session log")
            (env.user_dir / "Player-prev.log").write_text("log")  # didn't exist before
            # a 1.2 mod moving its files into mods_config/<UID> and its old ones aside
            moved = env.mods_config_dir / "DEV_3HZ_WORLDBOX_GRANDWARFARE"
            moved.mkdir(parents=True)
            (moved / "grandwarfare_config.json").write_text("{}")
            (moved / "chronicles").mkdir()
            aside = env.mods_dir / "GrandWarfare" / ".pre-1.2"
            aside.mkdir()
            (env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").replace(aside / "grandwarfare_config.json")
            deploy.set_records(env, {"DEV_3HZ_WORLDBOX_MODERNAGE": False}, recompile=["DEV_3HZ_WORLDBOX_MODERNAGE"])
            self.assertTrue(safety.differences(env, b))

            safety.restore(env, b)
            self.assertEqual(safety.differences(env, b), [])
            self.assertFalse((env.mods_dir / "BalanceLabQA").exists())
            self.assertFalse((env.user_dir / "autosaves" / "222").exists())
            self.assertFalse((env.user_dir / "Player-prev.log").exists())
            self.assertFalse((env.mods_config_dir / "DEV_3HZ_WORLDBOX_GRANDWARFARE").exists())
            self.assertTrue((env.mods_config_dir / "keep.config").is_file())
            self.assertFalse((env.mods_dir / "GrandWarfare" / ".pre-1.2").exists())
            self.assertTrue((env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").is_file())
            self.assertEqual((env.user_dir / "autosaves" / "111" / "map.wbax").read_bytes(), b"auto")
            # .NET ticks survive exactly
            self.assertIn("639001234567890999", env.records_file.read_text())

    def test_backup_load_from_disk(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            root = Path(t)
            env = make_env(root)
            b = safety.backup(env, root / "backup")
            again = safety.Backup.load(root / "backup")
            self.assertEqual(again.files, b.files)
            self.assertEqual(again.present, b.present)


class LockTests(unittest.TestCase):
    def test_second_owner_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = Env(game_dir=Path(t), user_dir=Path(t), lock_dir=Path(t) / "GAME_LOCK")
            safety.acquire_lock(env, "first")
            with self.assertRaises(safety.LockBusy) as cm:
                safety.acquire_lock(env, "second")
            self.assertIn("first", str(cm.exception))
            safety.release_lock(env)
            safety.acquire_lock(env, "second")
            safety.release_lock(env)


class DeployTests(unittest.TestCase):
    def test_preset_keeps_other_settings(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            touched = deploy.apply_preset(env, "peaceful-sandbox")
            self.assertEqual(touched, ["GrandWarfare/grandwarfare_config.json"])  # only installed mods
            # written where 1.2 mods read it, starting from the old copy in the mod folder
            cfg = json.loads((env.mods_config_dir / "DEV_3HZ_WORLDBOX_GRANDWARFARE" / "grandwarfare_config.json").read_text())
            self.assertFalse(cfg["EnableEspionage"])
            self.assertEqual(cfg["NavalAttackRangeTiles"], 30.5)
            # the old copy isn't touched
            old = json.loads((env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").read_text())
            self.assertTrue(old["EnableEspionage"])

    def test_preset_prefers_the_data_folder_copy(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            d = env.mods_config_dir / "DEV_3HZ_WORLDBOX_GRANDWARFARE"
            d.mkdir(parents=True)
            (d / "grandwarfare_config.json").write_text(json.dumps({"NavalAttackRangeTiles": 12.0}))
            deploy.apply_preset(env, "peaceful-sandbox")
            cfg = json.loads((d / "grandwarfare_config.json").read_text())
            self.assertEqual(cfg["NavalAttackRangeTiles"], 12.0)
            self.assertFalse(cfg["EnableEspionage"])

    def test_reset_settings_starts_mods_from_defaults(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            d = env.mods_config_dir / "DEV_3HZ_WORLDBOX_GRANDWARFARE"
            (d / "chronicles").mkdir(parents=True)
            (d / "grandwarfare_config.json").write_text(json.dumps({"TurboMode": True}))
            (d / "migrated.json").write_text("{}")
            removed = deploy.reset_settings(env, ["GrandWarfare", "CoreScale"])
            # the player's settings in the data folder and the old copy in the mod folder are gone,
            # markers and data stay; a mod that isn't installed is skipped
            self.assertEqual(sorted(removed), ["GrandWarfare/grandwarfare_config.json"] * 2)
            self.assertFalse((d / "grandwarfare_config.json").exists())
            self.assertFalse((env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").exists())
            self.assertTrue((d / "migrated.json").exists())
            self.assertTrue((d / "chronicles").is_dir())
            # a preset afterwards writes only its own values on top of the defaults
            deploy.apply_preset(env, "peaceful-sandbox")
            cfg = json.loads((d / "grandwarfare_config.json").read_text())
            self.assertFalse(cfg["EnableEspionage"])
            self.assertNotIn("NavalAttackRangeTiles", cfg)

    def test_mod_sets(self) -> None:
        from tools.balancelab.session import mod_sets

        self.assertIsNone(mod_sets({}))
        sets = mod_sets({"modSets": ["CoreScale", ["EraChronicle", "SuiteHub"], {"name": "vanilla", "mods": []}]})
        self.assertEqual([s["name"] for s in sets], ["CoreScale", "EraChronicle_SuiteHub", "vanilla"])
        self.assertEqual(sets[1]["mods"], ["EraChronicle", "SuiteHub"])
        with self.assertRaises(ValueError):
            mod_sets({"modSets": ["NotAMod"]})
        with self.assertRaises(ValueError):
            mod_sets({"modSets": []})

    def test_only_some_mods_on(self) -> None:
        from tools.balancelab.session import prepare_mods

        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            on = prepare_mods(env, "classic", deploy_from_repo=True, only=["EraChronicle"])
            self.assertEqual(on, ["EraChronicle"])
            self.assertTrue((env.mods_dir / "EraChronicle" / "Code" / "SuiteData.cs").is_file())
            rec = json.loads(env.records_file.read_text())
            self.assertFalse(rec["DEV_3HZ_WORLDBOX_ERACHRONICLE"]["disabled"])
            self.assertTrue(rec["DEV_3HZ_WORLDBOX_GRANDWARFARE"]["disabled"])  # installed, but not this time
            # mods that weren't deployed keep their exact ticks
            self.assertIn("639001234567890123", env.records_file.read_text())

    def test_presets_match_the_app_file(self) -> None:
        presets = deploy.load_presets()
        self.assertEqual(list(presets), ["classic", "peaceful-sandbox", "endless-wars", "long-chronicle", "chaos"])
        for p in presets.values():
            for folder in p["settings"]:
                self.assertIn(folder, SUITE_FOLDERS)

    def test_uid_and_records(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            self.assertEqual(deploy.mod_uid(env.mods_dir / "GrandWarfare" / "mod.json"), "DEV_3HZ_WORLDBOX_GRANDWARFARE")
            deploy.set_records(env, {"DEV_3HZ_WORLDBOX_MODERNAGE": False, "NEW": True}, recompile=["DEV_3HZ_WORLDBOX_MODERNAGE"])
            rec = json.loads(env.records_file.read_text())
            self.assertFalse(rec["DEV_3HZ_WORLDBOX_MODERNAGE"]["disabled"])
            self.assertEqual(rec["DEV_3HZ_WORLDBOX_MODERNAGE"]["compile_timestamp"], 0)
            self.assertTrue(rec["NEW"]["disabled"])

    def test_deploy_suite_keeps_player_config(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            env = make_env(Path(t))
            deploy.deploy_suite(env, ["GrandWarfare"])
            self.assertTrue((env.mods_dir / "GrandWarfare" / "Code").is_dir())
            self.assertTrue((env.mods_dir / "GrandWarfare" / "grandwarfare_config.json").is_file())

    def test_request_and_fresh_world(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            work = Path(t)
            spec = {"name": "fresh one", "template": "template:continents", "minutes": 2, "speed": "x60", "seed": "default"}
            folder = deploy.stage_world(spec, work)
            self.assertTrue((folder / "map.wbox").is_file())
            req = deploy.build_request({"label": "t"}, [(spec, folder)])
            run = req["runs"][0]
            self.assertEqual(run["seconds"], 120.0)
            self.assertTrue(run["folder"].endswith("/"))
            self.assertTrue(run["seedWardens"])
            self.assertEqual(run["seed"], deploy.DEFAULT_SEED)


def _row(year: int, **kw) -> dict:
    base = {"t_s": "0", "year": str(year), "units": "100", "civ_units": "80", "wild_units": "20", "fps_avg": "60", "frame_worst_ms": "40",
            "kingdoms": "10", "kingdoms_classic": "8", "kingdoms_creature": "2", "kingdoms_warden": "0", "creature_pop_share": "0.1",
            "top_kingdom_share": "0.2", "top_kingdom": "A (human)", "active_wars": "1", "coups": "0", "peaceful_takeovers": "0",
            "spies_dispatched": "0", "living_founded": "0", "ma_tier0": "10", "ma_tier1": "0", "ma_tier2": "0", "ma_tier3": "0", "ma_vehicles": "0",
            "era1": "5", "era2": "3", "era3": "2", "era4": "0", "era5": "0"}
    base.update({k: str(v) for k, v in kw.items()})
    return base


class ReportTests(unittest.TestCase):
    def test_flags_and_output(self) -> None:
        s = RunSummary(session="s", preset="classic", profile="classic", name="w")
        rows = [_row(100), _row(200, kingdoms=3, top_kingdom_share="0.7", creature_pop_share="0.65", coups=6)]
        run = {"start_year": 100, "end_year": 200,
               "wars": [{"start_year": 100, "end_year": 110, "winner": "Attackers"}, {"start_year": 150, "end_year": -1}],
               "kingdoms": [{"name": "A", "species": "demon", "born_year": 120}]}
        fill(s, rows, run)
        self.assertEqual(s.years, 100)
        self.assertEqual(s.wars_started, 2)
        self.assertEqual(s.wars_ended, 1)
        self.assertEqual(s.war_years_median, 10.0)
        self.assertEqual(s.longest_peace_years, 39)
        self.assertEqual(s.creature_kingdoms_founded, 1)
        joined = " ".join(s.flags)
        self.assertIn("dominance", joined)
        self.assertIn("creature takeover", joined)
        self.assertIn("espionage", joined)
        self.assertIn("| s / w |", to_markdown([s]))
        page = to_html([s])
        self.assertIn("#1e1e2e", page)
        self.assertIn("<svg", page)


if __name__ == "__main__":
    unittest.main()
