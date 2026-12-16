using System;
using System.IO;
using UnityEngine;

namespace TDFH
{
    /// <summary>Permanent progress between runs (JSON save file).</summary>
    [Serializable]
    public class MetaSave
    {
        public int supplies, embers, runs, wins, bestWave, bestLevel;
        public int upScrap, upCore, upSquad, upTurret, upHero;
        public int selectedHero, selectedMission, bossKills, bossWins;
        public int controlScheme;   // 0 = right-click (MOBA), 1 = WASD + mouse aim

        // Automated test runs keep their own save so they never touch the player's progress.
        static string FilePath => Path.Combine(Application.persistentDataPath,
            Environment.CommandLine.Contains("-autotest") ? "save_autotest.json" : "save.json");

        // In the browser there is no save folder: progress lives in the browser's own storage (PlayerPrefs -> IndexedDB).
        // ?autotest in the page address gets its own key, like save_autotest.json on desktop.
        static string WebKey => Application.absoluteURL.Contains("autotest") ? "tdfh_save_autotest" : "tdfh_save";

        public static MetaSave Load()
        {
            try
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                var json = PlayerPrefs.GetString(WebKey, "");
                if (json.Length > 0) return JsonUtility.FromJson<MetaSave>(json) ?? new MetaSave();
#else
                if (File.Exists(FilePath)) return JsonUtility.FromJson<MetaSave>(File.ReadAllText(FilePath)) ?? new MetaSave();
#endif
            }
            catch (Exception e) { Debug.LogWarning("Save load failed: " + e.Message); }
            return new MetaSave();
        }

        public void Save()
        {
            try
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                PlayerPrefs.SetString(WebKey, JsonUtility.ToJson(this));
                PlayerPrefs.Save();
#else
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
#endif
            }
            catch (Exception e) { Debug.LogWarning("Save failed: " + e.Message); }
        }

        public int TotalUpgrades => upScrap + upCore + upSquad + upTurret + upHero;

        // ---- Enclave buildings (the hub) ----
        public struct Upgrade { public string name, desc; public bool embersCurrency; public int level, max, cost; }

        public Upgrade[] Upgrades() => new[]
        {
            new Upgrade { name = "Scrapyard",     desc = "+75 starting Scrap",          level = upScrap,  max = 5, cost = 60 * (upScrap + 1) },
            new Upgrade { name = "Wall Works",    desc = "+15% Core HP",                level = upCore,   max = 5, cost = 60 * (upCore + 1) },
            new Upgrade { name = "Barracks",      desc = "+1 rifleman per squad, +10% squad HP", level = upSquad, max = 3, cost = 100 * (upSquad + 1) },
            new Upgrade { name = "Armory",        desc = "+8% turret damage",           level = upTurret, max = 5, cost = 3 * (upTurret + 1), embersCurrency = true },
            new Upgrade { name = "Training Yard", desc = "+6% hero damage", level = upHero,   max = 5, cost = 3 * (upHero + 1), embersCurrency = true },
        };

        public bool TryBuy(int i)
        {
            var u = Upgrades()[i];
            if (u.level >= u.max) return false;
            if (u.embersCurrency) { if (embers < u.cost) return false; embers -= u.cost; }
            else { if (supplies < u.cost) return false; supplies -= u.cost; }
            switch (i) { case 0: upScrap++; break; case 1: upCore++; break; case 2: upSquad++; break; case 3: upTurret++; break; case 4: upHero++; break; }
            Save();
            return true;
        }

        /// <summary>Story told through base progress: each enclave upgrade unlocks another radio log.</summary>
        public static readonly string[] RadioLogs =
        {
            "RADIO, 03:12. \"...if anyone can hear this, Ashford is gone. The sky opened over the river and it just... kept opening.\"",
            "GUNNY. \"Thirty years in the Corps and I never saw anything like 'em. Still bleed, though. Anything that bleeds, I can work with.\"",
            "RADIO, Station 9. \"Holdouts in Millbrook and the Heights have gone silent. If you're out there, Ashford Enclave, you're the last light on the map.\"",
            "SURVIVOR LOG. \"Vex came in off the rooftops today. Twelve knives, no shoes, didn't say a word. Took down a hound with a bottle.\"",
            "RECOVERED INTEL. \"The gates pulse before a big wave. Ninety seconds, give or take. Whatever's driving them has a rhythm.\"",
            "FATHER ASH. \"They asked why I stayed when the bishop ran. Somebody has to ring the bell.\"",
            "RADIO, 22:40. \"...a thing with a meat hook, downtown, by the subway. Big as a bus. It drags people under. We call it the Butcher.\"",
            "GUNNY. \"Hawaiian shirt? Son, it's the end of the world. I'm dressing for the occasion.\"",
            "RECOVERED INTEL. \"All the breaches point back to one place: the cathedral district. Something is sitting at the center of the rift, waiting.\"",
            "RADIO, static. \"...the Adversary...\" The rest is screaming. Then nothing.",
            "ENCLAVE NOTICE. \"Rations are holding. Walls are holding. For the first time in a year, the kids are sleeping through the night.\"",
            "UNKNOWN SIGNAL. \"Ashford Enclave. This is Unit Zero. Requesting entry. I have intel on the Butcher.\"",
        };
    }
}
