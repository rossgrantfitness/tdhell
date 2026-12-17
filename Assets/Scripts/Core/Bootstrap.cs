using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TDFH
{
    /// <summary>Makes sure a GameManager exists in whatever scene is loaded.</summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Ensure();
            SceneManager.sceneLoaded += (s, m) => Ensure();
            // -autotest on the command line, or ?autotest in the page URL for the browser build
            bool wanted = System.Environment.CommandLine.Contains("-autotest") || (Application.platform == RuntimePlatform.WebGLPlayer && Application.absoluteURL.Contains("autotest"));
            if (wanted && Object.FindFirstObjectByType<AutoTest>() == null)
                Object.DontDestroyOnLoad(new GameObject("AutoTest").AddComponent<AutoTest>().gameObject);
        }

        static void Ensure()
        {
            if (Object.FindFirstObjectByType<GameManager>() == null) new GameObject("Game").AddComponent<GameManager>();
        }
    }

    /// <summary>
    /// Self playtest: run the game with -autotest. It plays one run on the hill like a reasonable player (builds turrets,
    /// picks upgrade cards, moves the hero toward the threat, casts abilities), at 3x speed, logs it and quits.
    /// </summary>
    public class AutoTest : MonoBehaviour
    {
        float t, logT;
        int shots;
        bool started;
        string dir;
        float minFps = 999, fpsAcc; int fpsN;
        float coreMin = float.MaxValue; int heroDeaths; bool wasDead;
        float closest = float.MaxValue, nearT; // closest any demon got to the house's walls

        void Start()
        {
            dir = Path.Combine(Application.persistentDataPath, "autotest");
            Directory.CreateDirectory(dir);
            Debug.Log("[AUTOTEST] start " + dir);
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null) return;
            float dtU = Time.unscaledDeltaTime;
            t += dtU;
            float fps = 1f / Mathf.Max(dtU, 1e-4f);
            if (dtU > 0.1f && !gm.InMatch && t > 1) Debug.Log($"[AUTOTEST] load hitch {dtU * 1000:0} ms at t={t:0} phase={gm.phase}");
            if (gm.InMatch && !gm.Choosing && t - lastShot > 1f && t - lastPick > 0.5f)
            {
                minFps = Mathf.Min(minFps, fps); fpsAcc += fps; fpsN++;
                if (dtU > 0.1f) Debug.Log($"[AUTOTEST] hitch {dtU * 1000:0} ms at t={t:0} wave={gm.wave} enemies={Enemy.All.Count} buildings={gm.Buildings.Count}");
            }

            if (gm.InMatch && gm.Core != null) coreMin = Mathf.Min(coreMin, gm.Core.hp);
            if (gm.Hero != null) { if (gm.Hero.Dead && !wasDead) heroDeaths++; wasDead = gm.Hero.Dead; }
            nearT -= dtU;
            if (gm.phase == Phase.Defense && gm.Core != null && nearT <= 0)
            {
                nearT = 0.2f;
                maxAlive = Mathf.Max(maxAlive, Enemy.All.Count);
                foreach (var e in Enemy.All) closest = Mathf.Min(closest, Geo.FlatDist(e.Pos, gm.Core.Pos) - e.radius - gm.Core.radius);
            }
            if (gm.phase == Phase.Briefing && t > 3 && shots == 0) Shot("briefing");
            if (gm.phase == Phase.Briefing && t > 5) gm.Deploy();
            if (gm.phase == Phase.Prep && !started && t > 6)
            {
                started = true;
                Juice.BaseScale = 3f;
                Time.timeScale = 3f;
            }

            // Level-up cards: take a moment, then pick like a player would.
            if (gm.Choosing)
            {
                if (chooseT < 0) chooseT = 0.25f;
                if (!cardShot && gm.PickLog.Count >= 3 && chooseT > 0.2f && t - lastShot > 4f) { cardShot = true; chooseT = 0.6f; Shot("cards"); }
                chooseT -= dtU;
                if (chooseT <= 0) { chooseT = -1; PickCard(gm); }
                return;
            }

            // Play honestly: spend only the Scrap the run earned, a little at a time, like a player would.
            spendT -= dtU;
            if (started && gm.InMatch && spendT <= 0) { spendT = 1.2f; Spend(gm); }
            if (gm.wave != lastWave)
            {
                lastWave = gm.wave;
                Debug.Log($"[AUTOTEST] wave {gm.wave} at {gm.matchTime:0}s: Lv{gm.Hero.level} cards {gm.PickLog.Count} placed {placed} upgrades {upgrades} repairs {repairs} scrap {gm.Scrap} alive {Enemy.All.Count} house {gm.Core.hp:0}/{gm.Core.maxHp:0}");
            }

            // The hero: stand on the side of the hilltop facing the biggest threat.
            orderT -= dtU;
            if (gm.InMatch && gm.Hero != null && !gm.Hero.Dead && !gm.Hero.Stunned && orderT <= 0)
            {
                orderT = 0.6f;
                var house = Hill.HousePos;
                Enemy threat = null; float best = float.MaxValue;
                foreach (var e in Enemy.All)
                {
                    float d = Geo.FlatSqr(e.Pos, house) - (e.def.boss ? 150f : e.def.elite ? 40f : 0f);
                    if (d < best) { best = d; threat = e; }
                }
                if (threat != null) gm.Hero.Order(house + Geo.Flat(threat.Pos - house).normalized * 6.5f);
            }
            castT -= dtU;
            if (gm.phase == Phase.Defense && gm.Hero != null && castT <= 0)
            {
                castT = 1.2f;
                for (int k = 0; k < 4; k++)
                {
                    int a = (nextCast + k) % 4; // round-robin so every ability gets used
                    if (gm.Hero.rank[a] == 0 || gm.Hero.cd[a] > 0) continue;
                    if (gm.Hero.Threat(gm.Hero.CastRange(a)) == null) continue;
                    if (gm.Hero.SmartCast(a)) { casts[a]++; nextCast = a + 1; break; }
                }
            }
            if (gm.Boss != null && gm.Boss.Alive && bossShots < 2 && t - lastShot > 6) { bossShots++; Shot("boss"); }

            logT -= dtU;
            if (logT <= 0)
            {
                logT = 5;
                string boss = gm.Boss != null && gm.Boss.Alive ? $" BOSS={gm.Boss.hp:0}/{gm.Boss.maxHp:0} bossR={Geo.Flat(gm.Boss.Pos).magnitude:0}" : "";
                Debug.Log($"[AUTOTEST] t={t:0} game={gm.matchTime:0}s wave={gm.wave} enemies={Enemy.All.Count} house={gm.Core.hp:0}/{gm.Core.maxHp:0} {gm.Hero.DisplayName}=Lv{gm.Hero.level} hp={gm.Hero.hp:0} scrap={gm.Scrap} kills={gm.kills} buildings={gm.Buildings.Count} casts={string.Join("/", casts)} fps={fps:0}{boss}");
            }
            if (gm.phase == Phase.Defense && shots < 4 && Enemy.All.Count > 60) Shot("horde");
            if (t > 14 && shots == 1) Shot("prep");

            if (!gm.InMatch && gm.phase != Phase.Briefing || t > 600)
            {
                Shot("end");
                string bossLeft = gm.Boss != null && !gm.bossSlain ? $"{gm.Boss.hp / gm.Boss.maxHp * 100:0}%" : gm.bossSlain ? "dead" : "notcome";
                Debug.Log($"[AUTOTEST] DONE hero={gm.Hero.DisplayName} mission={gm.mission} result={gm.phase} wave={gm.wave} kills={gm.kills} level={gm.Hero.level} levelAtBoss={gm.levelAtBoss} boss={bossLeft} maxAlive={maxAlive} placed={placed} upgrades={upgrades} casts={string.Join("/", casts)} avgFps={(fpsN > 0 ? fpsAcc / fpsN : 0):0} minFps={minFps:0} houseLowest={Mathf.Max(0, coreMin):0}/{gm.Core.maxHp:0} heroDeaths={heroDeaths} killsHero/Tower/House={gm.heroKills}/{gm.towerKills}/{gm.houseKills} closestToHouse={closest:0.0}m time={gm.matchTime / 60:0.0}min modifier={gm.modifier.name} cards={string.Join(",", gm.PickLog)}");
                Application.Quit();
                enabled = false;
            }
        }

        // ---- card picks: unlock abilities, then damage, then turrets and economy ----
        static readonly string[] CardOrder = { "ab3", "ab0", "ab2", "ab1", "hollow", "rapid", "doubletap", "heavy", "overclock", "supply", "scavenger", "barrel", "ap", "rooftop", "nova", "holy", "skin", "blood", "walls" };
        float chooseT = -1, lastPick;
        bool cardShot;

        void PickCard(GameManager gm)
        {
            lastPick = t;
            int pick = 0, bestRank = int.MaxValue;
            for (int i = 0; i < gm.Offer.Count; i++)
            {
                var c = gm.Offer[i];
                int r = System.Array.IndexOf(CardOrder, c.id);
                if (r < 0) r = 99;
                // A hurting house makes walls the first pick.
                if (c.id == "walls" && gm.Core.hp < gm.Core.maxHp * 0.55f) r = -1;
                if (r < bestRank) { bestRank = r; pick = i; }
            }
            gm.PickCard(pick);
        }

        // ---- honest build bot ----
        static readonly string[] LedgeOrder = { "mg", "mg", "flamer", "sniper", "mortar", "mg", "flamer", "radio", "sniper", "mortar", "mg", "flamer" };
        static readonly string[] RoadOrder = { "spikes", "sandbags", "propane", "spikes", "barricade" };
        float spendT, orderT;
        int placed, placedLedge, placedRoad, upgrades, repairs, maxAlive, lastWave = -1;

        void Spend(GameManager gm)
        {
            // Keep the defenses standing.
            foreach (var b in gm.Buildings)
                if (b.CanRepair && b.hp < b.maxHp * 0.5f && gm.Scrap >= b.RepairCost) { gm.TryRepair(b); repairs++; return; }

            // A spread of turrets first, then alternate between new ones and upgrades.
            bool wantUpgrade = placed >= 8 && (placed >= 20 || upgrades * 2 < placed);
            if (wantUpgrade)
            {
                Building best = null;
                foreach (var b in gm.Buildings)
                    if (b.CanUpgrade && b.UpgradeCost <= gm.Scrap && (best == null || b.UpgradeCost < best.UpgradeCost)) best = b;
                if (best != null) { gm.TryUpgrade(best); upgrades++; return; }
                if (placed >= 20) return; // save up
            }

            bool road = placed % 4 == 3;
            var def = gm.Cfg.Building(road ? RoadOrder[placedRoad % RoadOrder.Length] : LedgeOrder[placedLedge % LedgeOrder.Length]);
            if (def == null || gm.Scrap < def.cost) return;
            // Highest pads first (closest to the house), skipping the last stretch the hero already covers.
            Pad bestPad = null;
            foreach (var pad in gm.Pads)
            {
                if (!pad.Empty || pad.lanePad != road || pad.phi > Hill.Phi - 1.2f) continue;
                if (bestPad == null || pad.phi > bestPad.phi) bestPad = pad;
            }
            if (bestPad == null) { placed++; return; } // no room of this kind: move on
            gm.TryBuild(bestPad, def);
            if (!bestPad.Empty) { placed++; if (road) placedRoad++; else placedLedge++; }
        }

        float lastShot = -99;
        float castT;
        int bossShots, nextCast;
        readonly int[] casts = new int[4];
        void Shot(string name)
        {
            if (t - lastShot < 4 && name != "end") return;
            lastShot = t;
            shots++;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{shots:00}_{name}.png"));
        }
    }
}
