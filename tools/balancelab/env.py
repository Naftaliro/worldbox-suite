"""Where the game, its user data and the lab's own files live."""

from __future__ import annotations

import os
import platform
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent.parent
PRESETS_FILE = REPO_ROOT / "app" / "shared" / "mods" / "presets.json"
QA_MOD_DIR = Path(__file__).resolve().parent / "BalanceLabQA"
STEAM_APP_ID = 1206560
GAME_EXE = "worldbox.exe"
UPDATER_TASK = "WorldBoxSuiteAutoUpdater"

# The suite mods the lab can deploy from the repo (folder -> where it lives in the repo)
SUITE_FOLDERS: dict[str, Path] = {
    **{p.name: p for p in sorted((REPO_ROOT / "mods").iterdir()) if (p / "mod.json").is_file()},
    **{p.name: p for p in sorted((REPO_ROOT / "expansions").iterdir()) if (p / "mod.json").is_file()},
}
MANAGED_ITEMS = ("mod.json", "icon.png", "preview.png", "Code", "Locales", "GameResources", "WebClient")


def _default_game_dir() -> Path:
    try:
        from tools.studio.mod_manager import _detect_game_dir  # same Steam detection the old Studio used

        found = _detect_game_dir()
        if found:
            return Path(found)
    except Exception:
        pass
    return Path(r"C:\Program Files (x86)\Steam\steamapps\common\worldbox")


def _default_user_dir() -> Path:
    system = platform.system()
    if system == "Windows":
        return Path(os.environ.get("USERPROFILE", str(Path.home()))) / "AppData/LocalLow/mkarpenko/WorldBox"
    if system == "Darwin":
        return Path.home() / "Library/Application Support/mkarpenko/WorldBox"
    return Path.home() / ".config/unity3d/mkarpenko/WorldBox"


@dataclass
class Env:
    """Every path the lab reads or writes. Tests point these at temp folders."""

    game_dir: Path
    user_dir: Path
    lock_dir: Path

    @property
    def mods_dir(self) -> Path:
        return self.game_dir / "Mods"

    @property
    def mods_config_dir(self) -> Path:
        """NML's settings folder; each suite mod keeps its player files in mods_config/<UID>/."""
        return self.user_dir / "mods_config"

    @property
    def nml_dir(self) -> Path:
        return self.game_dir / "worldbox_Data" / "StreamingAssets" / "mods" / "NML"

    @property
    def records_file(self) -> Path:
        return self.nml_dir / "mod_compile_records.json"

    @property
    def compiled_dir(self) -> Path:
        return self.nml_dir / "CompiledMods"

    @property
    def qa_dir(self) -> Path:
        return self.mods_dir / "BalanceLabQA"

    @classmethod
    def detect(cls, game_dir: str | None = None, user_dir: str | None = None, lock_dir: str | None = None) -> "Env":
        lock = lock_dir or os.environ.get("WB_GAME_LOCK") or str(REPO_ROOT / "local" / "GAME_LOCK")
        return cls(
            game_dir=Path(game_dir) if game_dir else _default_game_dir(),
            user_dir=Path(user_dir) if user_dir else _default_user_dir(),
            lock_dir=Path(lock),
        )
