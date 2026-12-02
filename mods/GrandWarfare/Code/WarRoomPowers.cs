using System;
using UnityEngine;

namespace GrandWarfare
{
    /// <summary>
    /// The War Room's Powers tab: GrandWarfare's four divine interventions, the 2-click spy and the
    /// pact forge, usable without SuiteHub. Pressing one arms it, and the next left click on the map
    /// uses it there (right-click or Esc cancels), the same as SuiteHub's power-bar brushes.
    /// </summary>
    public partial class Main
    {
        private enum MapPick
        {
            None,
            ArmoryBlessing,
            AnointHero,
            RoyalBlessing,
            Mercenaries,
            Spy,
            Pact,
        }

        private MapPick _pick = MapPick.None;
        private string _powerStatus = "";
        private WarRoomPickRunner _pickRunner;

        private static string PickPrompt(MapPick p)
        {
            switch (p)
            {
                case MapPick.ArmoryBlessing: return "Click a city or an army to bless its armory.";
                case MapPick.AnointHero: return "Click near a warrior or a city to anoint a War Hero.";
                case MapPick.RoyalBlessing: return "Click inside a kingdom to bless its king and dynasty.";
                case MapPick.Mercenaries: return "Click on land to deploy a Mercenary Company for the nearest kingdom.";
                case MapPick.Spy: return EspionageSystem.HasPendingOrigin ? "Now click the Target kingdom to infiltrate." : "Click the Origin kingdom that sends the spy.";
                case MapPick.Pact: return "Click a kingdom: it signs a defense pact with its best partner.";
                default: return "";
            }
        }

        private void Arm(MapPick p)
        {
            _pick = _pick == p ? MapPick.None : p;
            _powerStatus = _pick == MapPick.None ? "Cancelled." : PickPrompt(_pick) + " (right-click or Esc cancels)";
            if (_pick != MapPick.None)
            {
                if (_pickRunner == null) _pickRunner = gameObject.GetComponent<WarRoomPickRunner>() ?? gameObject.AddComponent<WarRoomPickRunner>();
                _pickRunner.enabled = true;
            }
            ShowTip(_powerStatus);
        }

        private static void ShowTip(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try { WorldTip.showNowTop(msg, false); } catch { Debug.Log($"[GrandWarfare] {msg}"); }
        }

        /// <summary>Called by the runner while a power is armed; false once nothing is armed any more.</summary>
        internal bool UpdatePick()
        {
            if (_pick == MapPick.None) return false;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                _pick = MapPick.None;
                _powerStatus = "Cancelled.";
                return false;
            }
            if (!Input.GetMouseButtonDown(0)) return true;

            // a click on the War Room itself is a button press, not a target
            Vector2 gui = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / GameUiStyle.Scale; // the War Room is drawn at the suite size
            if (_showWarRoom && _windowRect.Contains(gui)) return true;

            WorldTile tile = null;
            try { tile = MapBox.instance?.getMouseTilePos(); } catch { }
            if (tile == null) return true;

            MapPick p = _pick;
            string msg;
            switch (p)
            {
                case MapPick.ArmoryBlessing: msg = DivineInterventionSystem.ArmoryBlessingAtTile(tile); break;
                case MapPick.AnointHero: msg = DivineInterventionSystem.AnointWarHeroAtTile(tile); break;
                case MapPick.RoyalBlessing: msg = DivineInterventionSystem.BlessKingAndDynastyAtTile(tile); break;
                case MapPick.Mercenaries:
                    msg = tile.Type == null || tile.Type.liquid
                        ? "Click on solid land to deploy a Mercenary Company."
                        : DivineInterventionSystem.DeployMercenariesAtTile(tile);
                    break;
                case MapPick.Spy: msg = EspionageSystem.SelectSpyKingdomAtTile(tile); break;
                case MapPick.Pact: msg = PactStore.ForgePactAtTile(tile); break;
                default: msg = ""; break;
            }
            // the spy needs two clicks: stay armed until the target is picked
            _pick = p == MapPick.Spy && EspionageSystem.HasPendingOrigin ? MapPick.Spy : MapPick.None;
            _powerStatus = msg;
            ShowTip(msg);
            return _pick != MapPick.None;
        }

        private void PowerButton(MapPick p, string label, string tooltip)
        {
            if (GameUiStyle.ToggleButton(_pick == p ? $"{label} (click the map)" : label, _pick == p, tooltip)) Arm(p);
        }

        private void DrawPowersTab()
        {
            GameUiStyle.Label(
                "Divine Interventions",
                "War Powers|Press one, then click the map where it should happen. Right-click or Esc cancels. With SuiteHub installed these are also on the Suite: Powers bar.",
                isHeader: true);

            PowerButton(MapPick.ArmoryBlessing, "Armory Blessing",
                "Armory Blessing|Outfits soldiers near the city or army you click with high-tier forged weapons and armor.");
            PowerButton(MapPick.AnointHero, "Anoint War Hero",
                "Anoint War Hero|Raises a warrior near where you click into a legendary War Hero with better stats and elite gear.");
            PowerButton(MapPick.RoyalBlessing, "Royal Dynasty Blessing",
                "Royal Dynasty Blessing|Crowns or empowers the king of the kingdom you click: royal regalia, royal traits, a healed royal guard and +50 gold for the capital.");
            PowerButton(MapPick.Mercenaries, "Deploy Mercenary Company",
                "Mercenary Company|Drops a seasoned band of hired mercenaries on the land you click, fighting for the nearest kingdom.");

            GUILayout.Space(6);
            GameUiStyle.Label("Covert Operations & Treaties", "Spies and Pacts|Send a spy from one kingdom to another, or forge a defense pact.", isHeader: true);
            PowerButton(MapPick.Spy, "Dispatch Spy (click Origin, then Target)",
                "Dispatch a Spy|First click the kingdom that sends the spy, then the kingdom to infiltrate. The agent travels on foot or by boat, works its way up the court, and may stage a coup or unite the realms.");
            PowerButton(MapPick.Pact, "Forge Defense Pact (click a kingdom)",
                "Forge Defense Pact|The kingdom you click signs a mutual defense pact with its best partner: a kingdom of its own alliance first, then one it likes, then the closest. Never an enemy.");

            if (!string.IsNullOrEmpty(_powerStatus))
            {
                GUILayout.Space(6);
                GameUiStyle.Subtle(_powerStatus);
            }
        }
    }

    /// <summary>Watches for the map click while a War Room power is armed; idle (disabled) otherwise.</summary>
    public class WarRoomPickRunner : MonoBehaviour
    {
        private void Update()
        {
            try
            {
                if (Main.Instance == null || !Main.Instance.UpdatePick()) enabled = false;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GrandWarfare] War Room power skipped: {e.Message}");
                enabled = false;
            }
        }
    }
}
