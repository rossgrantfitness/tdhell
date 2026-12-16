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
    /// Headless-ish self playtest: run the game with -autotest. It deploys, builds a defense, fast-forwards the waves,
    /// logs state and takes screenshots, then quits. Used to verify builds without a human at the keyboard.
    /// </summary>
    public class AutoTest : MonoBehaviour
    {
        float t, logT;
        int shots;
        bool built;
        string dir;
        float minFps = 999, fpsAcc; int fpsN;
        float coreMin = float.MaxValue; int heroDeaths; bool wasDead;
        float closest = float.MaxValue, nearT; // closest any demon got to the Core's edge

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
            // Measure the match only, and skip frames just after a screenshot: capturing and encoding the PNG stalls them,
            // and that's the bot, not the game. (The one-off load stall on the briefing screen is logged as a hitch too.)
            if (dtU > 0.1f && !gm.InMatch && t > 1) Debug.Log($"[AUTOTEST] load hitch {dtU * 1000:0} ms at t={t:0} phase={gm.phase}");
            if (gm.InMatch && t - lastShot > 1f)
            {
                minFps = Mathf.Min(minFps, fps); fpsAcc += fps; fpsN++;
                if (dtU > 0.1f) Debug.Log($"[AUTOTEST] hitch {dtU * 1000:0} ms at t={t:0} phase={gm.phase} wave={gm.wave} enemies={Enemy.All.Count} buildings={gm.Buildings.Count}");
            }

            if (gm.InMatch && gm.Core != null) coreMin = Mathf.Min(coreMin, gm.Core.hp);
            if (gm.Hero != null) { if (gm.Hero.Dead && !wasDead) heroDeaths++; wasDead = gm.Hero.Dead; }
            nearT -= dtU;
            if (gm.phase == Phase.Defense && gm.Core != null && nearT <= 0)
            {
                nearT = 0.2f;
                foreach (var e in Enemy.All) closest = Mathf.Min(closest, Geo.FlatDist(e.Pos, gm.Core.Pos) - e.radius - gm.Core.radius);
            }
            if (gm.phase == Phase.Briefing && t > 3 && shots == 0) Shot("briefing");
            if (gm.phase == Phase.Briefing && t > 5) gm.Deploy();
            if (gm.phase == Phase.Prep && !built && t > 6)
            {
                built = true;
                Juice.BaseScale = 3f;
                Time.timeScale = 3f;
            }
            // Play honestly: spend only the Scrap and Gold the run actually earned, a little at a time, like a player would.
            spendT -= Time.unscaledDeltaTime;
            if (built && gm.InMatch && spendT <= 0) { spendT = 1.5f; Spend(gm); }
            if (gm.wave != lastWave) { lastWave = gm.wave; Debug.Log($"[AUTOTEST] wave {gm.wave} start: placed {placed} upgrades {upgrades} items {gm.Hero.items.Count} scrap {gm.Scrap} gold {gm.Gold}"); }
            // Play the hero like a person would: attack-move onto the boss, else the demon closest to the Core, else hold a lane.
            orderT -= Time.unscaledDeltaTime;
            if (gm.InMatch && gm.Hero != null && !gm.Hero.Dead && !gm.Hero.Stunned && orderT <= 0)
            {
                orderT = 0.7f;
                Vector3 goal;
                if (gm.Boss != null && gm.Boss.Alive) goal = gm.Boss.Pos + (gm.Core.Pos - gm.Boss.Pos).normalized * 8f;
                else
                {
                    Enemy threat = null; float best = float.MaxValue;
                    foreach (var e in Enemy.All) { float d = Geo.FlatSqr(e.Pos, gm.Core.Pos); if (d < best) { best = d; threat = e; } }
                    if (threat != null) goal = threat.Pos + (gm.Core.Pos - threat.Pos).normalized * 4f;
                    else { var pts = gm.Lanes[(int)(t / 30) % gm.Lanes.Length]; goal = pts[pts.Length / 2]; }
                }
                gm.Hero.Order(goal);
            }
            castT -= Time.unscaledDeltaTime;
            if (gm.phase == Phase.Defense && gm.Hero != null && castT <= 0)
            {
                castT = 1.5f;
                var e = DemonGrid.Nearest(gm.Hero.Pos, 12f);
                if (e != null)
                    for (int k = 0; k < 4; k++)
                    {
                        int a = (nextCast + k) % 4; // round-robin so every ability gets used, not just Q
                        if (gm.Hero.TryCast(a, e.Pos)) { casts[a]++; nextCast = a + 1; break; }
                    }
            }
            if (gm.Boss != null && gm.Boss.Alive && bossShots < 2 && t - lastShot > 6) { bossShots++; Shot("boss"); }

            logT -= Time.unscaledDeltaTime;
            if (logT <= 0)
            {
                logT = 5;
                string boss = gm.Boss != null && gm.Boss.Alive ? $" BOSS={gm.Boss.hp:0}/{gm.Boss.maxHp:0}" : "";
                Debug.Log($"[AUTOTEST] t={t:0} phase={gm.phase} wave={gm.wave} enemies={Enemy.All.Count} core={gm.Core.hp:0}/{gm.Core.maxHp:0} {gm.Hero.DisplayName}=Lv{gm.Hero.level} hp={gm.Hero.hp:0} scrap={gm.Scrap} gold={gm.Gold} kills={gm.kills} buildings={gm.Buildings.Count} squads={gm.Squads.Count} casts={string.Join("/", casts)} fps={fps:0}{boss}");
            }
            if (gm.phase == Phase.Defense && shots < 4 && Enemy.All.Count > 60) Shot("horde");
            if (t > 20 && shots == 1) Shot("prep");

            if (!gm.InMatch && gm.phase != Phase.Briefing || t > 600)
            {
                Shot("end");
                Debug.Log($"[AUTOTEST] DONE hero={gm.Hero.DisplayName} mission={gm.mission} result={gm.phase} wave={gm.wave} kills={gm.kills} level={gm.Hero.level} bossSlain={gm.bossSlain} casts={string.Join("/", casts)} avgFps={(fpsN > 0 ? fpsAcc / fpsN : 0):0} minFps={minFps:0} coreLowest={Mathf.Max(0, coreMin):0}/{gm.Core.maxHp:0} heroDeaths={heroDeaths} killsHero/Tower/Squad={gm.heroKills}/{gm.towerKills}/{gm.squadKills} closestToCore={closest:0.0}m time={gm.matchTime / 60:0.0}min modifier={gm.modifier.name}");
                Application.Quit();
                enabled = false;
            }
        }

        // ---- honest build bot ----
        static readonly string[] SideOrder = { "mg", "flamer", "mortar", "mg", "sniper", "flamer", "radio", "mortar", "mg", "sniper", "flamer", "mortar" };
        static readonly string[] RoadOrder = { "spikes", "sandbags", "propane", "spikes", "barricade" };
        float spendT, orderT;
        int placed, placedSide, placedRoad, upgrades, lastWave = -1;

        void Spend(GameManager gm)
        {
            // Shop: the priciest affordable item not owned yet, so the build is varied (not six pairs of boots).
            ItemDef want = null;
            foreach (var it in gm.Cfg.items) if (!gm.Hero.items.Contains(it) && gm.Hero.CanBuy(it) && (want == null || it.cost > want.cost)) want = it;
            if (want != null && gm.Hero.CanBuy(want)) gm.Hero.Buy(want);

            // A spread of defenses first, then alternate between new buildings and upgrades.
            bool wantUpgrade = placed >= 10 && (placed >= 18 || upgrades * 2 < placed);
            if (wantUpgrade)
            {
                Building best = null;
                foreach (var b in gm.Buildings)
                    if (b.CanUpgrade && b.UpgradeCost <= gm.Scrap && (best == null || b.UpgradeCost < best.UpgradeCost)) best = b;
                if (best != null) { gm.TryUpgrade(best); upgrades++; return; }
                if (placed >= 18) return; // save up
            }

            bool road = placed % 3 == 2;
            var def = gm.Cfg.Building(road ? RoadOrder[placedRoad % RoadOrder.Length] : SideOrder[placedSide % SideOrder.Length]);
            if (def == null || gm.Scrap < def.cost) return;
            int lane = placed % gm.Lanes.Length;
            var pts = gm.Lanes[lane];
            var target = pts[Mathf.Min(pts.Length - 1, pts.Length * 2 / 3)]; // toward the core end of the lane
            Pad bestPad = null; float bestD = float.MaxValue;
            foreach (var pad in gm.Pads)
            {
                if (!pad.Empty || pad.fixedPad || pad.lanePad != road || pad.lane != lane) continue;
                float d = Geo.FlatDist(pad.pos, target);
                if (d < bestD) { bestD = d; bestPad = pad; }
            }
            if (bestPad == null) { placed++; return; } // no room of this kind: move on
            gm.TryBuild(bestPad, def);
            if (!bestPad.Empty) { placed++; if (road) placedRoad++; else placedSide++; }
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
