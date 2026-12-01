"""Balance Lab benchmarks: vanilla-loadable world copies and scene windows from frame logs."""

from __future__ import annotations

import json
import tempfile
import unittest
from pathlib import Path

from tools.balancelab import bench
from tools.wbox import load_wbox, save_wbox


class VanillaCopyTests(unittest.TestCase):
    def test_suite_species_and_traits_are_replaced_and_the_rest_kept(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            src, dst = Path(t) / "src", Path(t) / "dst"
            src.mkdir()
            world = {
                "width": 1, "height": 1,
                "actors_data": [
                    {"id": 1, "asset_id": "warden", "saved_traits": ["wise", "suite_spy"]},
                    {"id": 2, "asset_id": "human", "saved_traits": ["suite_counter_intel"]},
                    {"id": 3, "asset_id": "skeleton"},
                ],
                "subspecies": [{"id": 9, "species_id": "warden"}],
                "kingdoms": [{"id": 5, "original_actor_asset": "warden"}, {"id": 6, "original_actor_asset": "orc"}],
                "cities": [{"id": 7, "original_actor_asset": "warden"}],
            }
            save_wbox(world, src / "map.wbox")
            (src / "map.meta").write_text("{}")
            changed = bench.vanilla_copy(src, dst)
            out = load_wbox(dst / "map.wbox")
            self.assertEqual([a["asset_id"] for a in out["actors_data"]], ["human", "human", "skeleton"])
            self.assertEqual(out["actors_data"][0]["saved_traits"], ["wise"])
            self.assertEqual(out["actors_data"][1]["saved_traits"], [])
            self.assertEqual(out["subspecies"][0]["species_id"], "human")
            self.assertEqual([k["original_actor_asset"] for k in out["kingdoms"]], ["human", "orc"])
            self.assertEqual(out["cities"][0]["original_actor_asset"], "human")
            self.assertTrue((dst / "map.meta").is_file())
            self.assertEqual(changed["actors_data.asset_id"], 1)

    def test_modern_age_content_is_refused(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            src = Path(t) / "src"
            src.mkdir()
            save_wbox({"actors_data": [{"asset_id": "modern_tank"}]}, src / "map.wbox")
            with self.assertRaises(ValueError):
                bench.vanilla_copy(src, Path(t) / "dst")


class WindowTests(unittest.TestCase):
    def test_window_stats_leave_out_sampling_frames_and_count_freezes(self) -> None:
        w = bench.window_stats([10.0, 20.0, -999.0, 150.0, 600.0])
        self.assertEqual(w["frames"], 4)
        self.assertEqual(w["worst"], 600.0)
        self.assertEqual(w["over100"], 2)
        self.assertEqual(w["over500"], 1)
        self.assertAlmostEqual(w["frozen_s"], 0.55)

    def test_run_is_split_at_warmup_first_action_and_mark(self) -> None:
        frames = [100.0] * 10 + [20.0] * 5 + [30.0] * 5 + [700.0] + [25.0] * 4
        run = {
            "name": "inner.horde.base.2", "warmup": 1.0, "frames_ms": frames,
            "actions": [{"frame": 15, "call": "lab.spawn:skeleton:10"}, {"frame": 20, "call": "lab.mark"}, {"frame": 20, "call": "lab.kill:skeleton"}],
        }
        w = bench.run_windows(run)
        self.assertEqual(w["steady"]["frames"], 5)   # after the 1 s warm-up, before the spawn
        self.assertEqual(w["steady"]["worst"], 20.0)
        self.assertEqual(w["scene"]["frames"], 5)    # from the mark on
        self.assertEqual(w["scene"]["worst"], 700.0)

    def test_summarize_groups_by_world_scene_and_launch(self) -> None:
        with tempfile.TemporaryDirectory() as t:
            for launch, fps_ms in (("01-vanilla", 50.0), ("02-suite", 25.0)):
                d = Path(t) / launch
                d.mkdir()
                (d / "set.json").write_text(json.dumps({"name": launch[3:]}))
                runs = [{"name": f"inner.steady.base.{i}", "warmup": 0, "frames_ms": [fps_ms] * 20, "perf": {"years_per_minute": 5}} for i in (1, 2)]
                (d / "lab_result.json").write_text(json.dumps({"runs": runs, "errors": []}))
            rows = bench.summarize([Path(t)])
            by = {r["config"]: r for r in rows}
            self.assertEqual(by["vanilla"]["n"], 2)
            self.assertAlmostEqual(by["vanilla"]["steady.fps"][0], 20.0)
            self.assertAlmostEqual(by["suite"]["steady.fps"][0], 40.0)
            self.assertIn("| inner | steady | suite | 2 |", bench.summary_markdown(rows))

    def test_split_name_defaults(self) -> None:
        self.assertEqual(bench.split_name("big"), ("big", "steady", "base", "1"))
        self.assertEqual(bench.split_name("big.war.pathOff.3"), ("big", "war", "pathOff", "3"))


class EquivalenceTests(unittest.TestCase):
    def test_outcomes_are_per_year_deltas(self) -> None:
        run = {"start_year": 100, "end_year": 110, "stats_start": {"deaths": 10, "warsStarted": 1}, "stats_end": {"deaths": 60, "warsStarted": 3},
               "perf": {"units_end": 500}, "kingdoms": [{"died_year": -1}, {"died_year": 105}], "wars": [{}]}
        o = bench.outcomes(run)
        self.assertEqual(o["deaths/yr"], 5.0)
        self.assertEqual(o["warsStarted/yr"], 0.2)
        self.assertEqual(o["kingdoms_alive_end"], 1)
        self.assertEqual(o["units_end"], 500)


if __name__ == "__main__":
    unittest.main()
