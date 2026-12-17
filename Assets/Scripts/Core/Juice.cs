using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>
    /// Game-feel helpers: hit-stop (a few frames of near-freeze on big hits) and camera kicks.
    /// Owns Time.timeScale during a match; BaseScale is the normal speed (the autotest runs at 3x).
    /// </summary>
    public class Juice : MonoBehaviour
    {
        public static Juice I;
        public static float BaseScale = 1f;
        float stopUntil, lastStop = -9f;

        void Awake() { I = this; }

        public static void HitStop(float duration)
        {
            if (I == null || duration <= 0) return;
            float now = Time.unscaledTime;
            if (now - I.lastStop < 0.15f) return; // never stutter-lock during a swarm
            I.lastStop = now;
            I.stopUntil = now + duration;
        }

        /// <summary>Camera shake plus optional hit-stop.</summary>
        public static void Kick(float shake, float stop = 0f)
        {
            if (CameraRig.I != null) CameraRig.I.Shake(shake);
            if (stop > 0) HitStop(stop);
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null || gm.paused) return;
            Time.timeScale = gm.Choosing && gm.InMatch ? 0f : gm.InMatch && Time.unscaledTime < stopUntil ? BaseScale * 0.04f : BaseScale;
        }
    }

    /// <summary>Floating comic damage numbers and words ("SPLAT!"). Drawn by the HUD.</summary>
    public static class DamageNumbers
    {
        public class Num
        {
            public Unit unit;
            public Vector3 pos;
            public float value, t, size, jitter;
            public Color color;
            public string text;
            int shown = -1;
            public string Label()
            {
                if (text != null) return text;
                int v = Mathf.RoundToInt(value);
                if (v != shown) { shown = v; cached = v.ToString(); }
                return cached;
            }
            string cached;
        }

        public const float Life = 0.8f;
        const int Max = 60;
        public static readonly List<Num> List = new List<Num>();
        public static readonly Color HeroHit = new Color(1f, 1f, 1f);
        public static readonly Color HeroBig = new Color(1f, .82f, .2f);
        public static readonly Color TowerHit = new Color(.8f, .85f, .95f);
        public static readonly Color Hurt = new Color(1f, .3f, .25f);
        static readonly string[] Words = { "SPLAT!", "CRUNCH!", "SPLORCH!", "KRAK!", "GLORP!", "SQUISH!" };

        public static void Add(Unit u, float dmg, Color col, float size)
        {
            // Rapid hits on the same target add up into one number instead of a pile.
            for (int i = List.Count - 1; i >= 0; i--)
            {
                var n = List[i];
                if (n.unit == u && n.text == null && n.t < 0.2f)
                {
                    n.value += dmg; n.t = 0; n.size = Mathf.Max(n.size, size);
                    n.pos = u.Pos + Vector3.up * (u.barHeight + 0.3f);
                    return;
                }
            }
            if (List.Count >= Max) List.RemoveAt(0);
            List.Add(new Num { unit = u, pos = u.Pos + Vector3.up * (u.barHeight + 0.3f), value = dmg, color = col, size = size, jitter = Random.Range(-20f, 20f) });
        }

        public static void Word(Vector3 pos, Color col, float size, string text = null)
        {
            if (List.Count >= Max) List.RemoveAt(0);
            List.Add(new Num { pos = pos, text = text ?? Words[Random.Range(0, Words.Length)], color = col, size = size, jitter = Random.Range(-30f, 30f) });
        }

        public static void Tick(float dt)
        {
            for (int i = List.Count - 1; i >= 0; i--)
            {
                List[i].t += dt;
                if (List[i].t > Life) List.RemoveAt(i);
            }
        }

        public static void Clear() => List.Clear();
    }
}
