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
            if (System.Environment.CommandLine.Contains("-autotest") && Object.FindFirstObjectByType<AutoTest>() == null)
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
        bool built, built2;
        string dir;
        float minFps = 999, fpsAcc; int fpsN;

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
            t += Time.unscaledDeltaTime;
            float fps = 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            if (t > 3) { minFps = Mathf.Min(minFps, fps); fpsAcc += fps; fpsN++; }

            if (gm.phase == Phase.Briefing && t > 3 && shots == 0) Shot("briefing");
            if (gm.phase == Phase.Briefing && t > 5) gm.Deploy();
            if (gm.phase == Phase.Prep && !built && t > 6)
            {
                built = true;
                var order = new[] { "mg", "sniper", "mortar", "flamer", "radio", "mg", "mg", "sandbags", "spikes", "barricade" };
                int k = 0;
                gm.Scrap += 1500;
                foreach (var pad in gm.Pads)
                {
                    if (!pad.Empty || pad.fixedPad) continue;
                    if (pad.pos.x < -40 || pad.pos.x > 20) continue;
                    var def = gm.Cfg.Building(order[k % order.Length]);
                    if (def.lanePad != pad.lanePad) { def = pad.lanePad ? gm.Cfg.Building(k % 2 == 0 ? "sandbags" : "spikes") : gm.Cfg.Building("mg"); }
                    gm.TryBuild(pad, def);
                    k++;
                }
                Debug.Log($"[AUTOTEST] built {k} buildings, scrap left {gm.Scrap}");
                Time.timeScale = 3f;
            }
            if (gm.phase == Phase.Defense && !built2 && gm.wave >= 4)
            {
                built2 = true;
                foreach (var b in gm.Buildings.ToArray()) if (b.CanUpgrade && gm.Scrap >= b.UpgradeCost) gm.TryUpgrade(b);
                foreach (var it in gm.Cfg.items) if (gm.Hero.CanBuy(it)) gm.Hero.Buy(it);
            }
            // Keep the hero useful: stand near the front of a lane (or near the boss), and use every ability.
            if (gm.InMatch && gm.Hero != null && !gm.Hero.Dead && !gm.Hero.Stunned && Time.frameCount % 120 == 0)
            {
                var hp = gm.Boss != null && gm.Boss.Alive ? gm.Boss.Pos + (gm.Core.Pos - gm.Boss.Pos).normalized * 10f
                                                          : gm.Lanes[(int)(t / 20) % gm.Lanes.Length][3];
                gm.Hero.SetPosition(Vector3.MoveTowards(gm.Hero.Pos, hp, 2f));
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
                Debug.Log($"[AUTOTEST] DONE hero={gm.Hero.DisplayName} mission={gm.mission} result={gm.phase} wave={gm.wave} kills={gm.kills} level={gm.Hero.level} bossSlain={gm.bossSlain} casts={string.Join("/", casts)} avgFps={(fpsN > 0 ? fpsAcc / fpsN : 0):0} minFps={minFps:0}");
                Application.Quit();
                enabled = false;
            }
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
