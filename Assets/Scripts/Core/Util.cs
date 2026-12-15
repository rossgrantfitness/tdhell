using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;

namespace TDFH
{
    /// <summary>Shared, cached materials. Lit for bodies, Unlit for glowing effects.</summary>
    public static class Mats
    {
        static Material lit, unlit;
        static readonly Dictionary<Color, Material> litCache = new Dictionary<Color, Material>();
        static readonly Dictionary<Color, Material> unlitCache = new Dictionary<Color, Material>();

        static void Init()
        {
            lit = Resources.Load<Material>("TDFH_Lit");
            unlit = Resources.Load<Material>("TDFH_Unlit");
            if (lit == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lit = go.GetComponent<Renderer>().sharedMaterial;
                Object.Destroy(go);
            }
            if (unlit == null) unlit = lit;
        }

        public static Material Get(Color c, bool glow = false)
        {
            if (lit == null) Init();
            var cache = glow ? unlitCache : litCache;
            if (cache.TryGetValue(c, out var m)) return m;
            m = new Material(glow ? unlit : lit);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            cache[c] = m;
            return m;
        }
    }

    public static class Prim
    {
        public static GameObject Make(PrimitiveType t, Transform parent, Vector3 localPos, Vector3 scale, Color c, bool glow = false, bool shadows = true)
        {
            var go = GameObject.CreatePrimitive(t);
            var col = go.GetComponent<Collider>();
            if (col) Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mats.Get(c, glow);
            r.shadowCastingMode = shadows && !glow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = !glow;
            return go;
        }
    }

    /// <summary>Thin wrapper over the new Input System so mouse/keyboard and gamepad both work.</summary>
    public static class Inp
    {
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;
        public static Gamepad Pad => Gamepad.current;

        public static bool Down(Key k) => K != null && K[k].wasPressedThisFrame;
        public static bool Held(Key k) => K != null && K[k].isPressed;
        public static bool RightClick => M != null && M.rightButton.wasPressedThisFrame;
        public static bool RightHeld => M != null && M.rightButton.isPressed;
        public static bool LeftClick => M != null && M.leftButton.wasPressedThisFrame;
        public static bool MiddleHeld => M != null && M.middleButton.isPressed;
        public static Vector2 MousePos => M != null ? M.position.ReadValue() : new Vector2(Screen.width / 2f, Screen.height / 2f);
        public static Vector2 MouseDelta => M != null ? M.delta.ReadValue() : Vector2.zero;
        public static float Scroll => M != null ? M.scroll.ReadValue().y : 0f;
        public static Vector2 LStick => Pad != null ? Pad.leftStick.ReadValue() : Vector2.zero;
        public static Vector2 RStick => Pad != null ? Pad.rightStick.ReadValue() : Vector2.zero;
        public static bool PadDown(System.Func<Gamepad, ButtonControl> b) => Pad != null && b(Pad).wasPressedThisFrame;
        public static bool PadHeld(System.Func<Gamepad, ButtonControl> b) => Pad != null && b(Pad).isPressed;

        /// <summary>Mouse position on the ground plane (y = 0).</summary>
        public static bool MouseGround(out Vector3 p)
        {
            p = Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(MousePos);
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0) return false;
            p = ray.origin + ray.direction * t;
            p.y = 0;
            return true;
        }
    }

    public static class Geo
    {
        public static float FlatDist(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
        public static float FlatSqr(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return dx * dx + dz * dz; }
        public static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        public static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0;
            var ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector3.Distance(p, a + ab * t);
        }

        public static float DistToPolyline(Vector3 p, Vector3[] pts)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Length - 1; i++) best = Mathf.Min(best, DistToSegment(p, pts[i], pts[i + 1]));
            return best;
        }
    }

    /// <summary>Procedurally generated sound effects so the prototype has punchy audio with no asset files.</summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I;
        AudioSource src;
        public AudioClip shot, snipe, boom, levelUp, hit, build, horn, thump;
        readonly Dictionary<AudioClip, float> last = new Dictionary<AudioClip, float>();
        const int Rate = 22050;

        void Awake()
        {
            I = this;
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            var rng = new System.Random(7);
            float N() => (float)(rng.NextDouble() * 2 - 1);

            shot = Make("shot", 0.09f, t => N() * Mathf.Exp(-40 * t) * 0.6f + Mathf.Sin(t * 2 * Mathf.PI * 90) * Mathf.Exp(-30 * t) * 0.5f);
            snipe = Make("snipe", 0.25f, t => N() * Mathf.Exp(-25 * t) * 0.7f + Mathf.Sin(t * 2 * Mathf.PI * 60) * Mathf.Exp(-12 * t) * 0.6f);
            hit = Make("hit", 0.05f, t => N() * Mathf.Exp(-60 * t) * 0.4f);
            thump = Make("thump", 0.12f, t => Mathf.Sin(t * 2 * Mathf.PI * (120 - 400 * t)) * Mathf.Exp(-25 * t) * 0.7f);
            float lp = 0;
            boom = Make("boom", 0.7f, t => { lp += (N() - lp) * 0.08f; return (lp * 3f + Mathf.Sin(t * 2 * Mathf.PI * 45) * 0.6f) * Mathf.Exp(-5 * t); });
            build = Make("build", 0.18f, t => Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * (t < 0.09f ? 330 : 495))) * 0.2f * Mathf.Exp(-6 * t));
            levelUp = Make("levelup", 0.7f, t =>
            {
                float[] notes = { 440f, 554f, 659f, 880f };
                int i = Mathf.Min(3, (int)(t / 0.12f));
                float lt = t - i * 0.12f;
                return (Mathf.Sin(t * 2 * Mathf.PI * notes[i]) * 0.5f + Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * notes[i] * 0.5f)) * 0.12f) * Mathf.Exp(-4 * lt) * (i == 3 ? Mathf.Exp(-3 * lt) : 1);
            });
            horn = Make("horn", 1.4f, t =>
            {
                float f = 82 + Mathf.Sin(t * 30) * 2;
                float saw = 2 * ((t * f) % 1f) - 1;
                float env = Mathf.Min(1, t * 6) * Mathf.Exp(-1.2f * t);
                return saw * 0.35f * env + Mathf.Sin(t * 2 * Mathf.PI * f * 1.5f) * 0.2f * env;
            });
        }

        static AudioClip Make(string name, float len, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1, 1);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        public static void Play(AudioClip c, float vol = 1f, float minGap = 0.05f)
        {
            if (I == null || c == null) return;
            float now = Time.unscaledTime;
            if (I.last.TryGetValue(c, out var t) && now - t < minGap) return;
            I.last[c] = now;
            I.src.PlayOneShot(c, vol);
        }
    }

    /// <summary>Pooled cheap visual effects: bursts, tracers, rings.</summary>
    public class Fx : MonoBehaviour
    {
        public static Fx I;
        class Item { public Transform t; public Renderer r; public float life, max; public Vector3 s0, s1; public bool sphere; }
        readonly List<Item> live = new List<Item>();
        readonly Stack<Item> spheres = new Stack<Item>(), cubes = new Stack<Item>();

        void Awake() { I = this; }

        Item Get(bool sphere, Color c)
        {
            var st = sphere ? spheres : cubes;
            Item it;
            if (st.Count > 0) it = st.Pop();
            else
            {
                var go = Prim.Make(sphere ? PrimitiveType.Sphere : PrimitiveType.Cube, transform, Vector3.zero, Vector3.one, c, true, false);
                it = new Item { t = go.transform, r = go.GetComponent<Renderer>(), sphere = sphere };
            }
            it.r.sharedMaterial = Mats.Get(c, true);
            it.t.gameObject.SetActive(true);
            live.Add(it);
            return it;
        }

        public static void Burst(Vector3 pos, float radius, Color c, float dur = 0.25f)
        {
            if (I == null) return;
            var it = I.Get(true, c);
            it.t.position = pos; it.t.rotation = Quaternion.identity;
            it.s0 = Vector3.one * radius * 0.6f; it.s1 = Vector3.one * radius * 2f;
            it.life = it.max = dur;
            it.t.localScale = it.s0;
        }

        public static void Ring(Vector3 pos, float radius, Color c, float dur = 0.5f)
        {
            if (I == null) return;
            var it = I.Get(true, c);
            it.t.position = pos + Vector3.up * 0.1f; it.t.rotation = Quaternion.identity;
            it.s0 = new Vector3(0.5f, 0.05f, 0.5f); it.s1 = new Vector3(radius * 2, 0.05f, radius * 2);
            it.life = it.max = dur;
            it.t.localScale = it.s0;
        }

        public static void Tracer(Vector3 a, Vector3 b, Color c, float width = 0.08f, float dur = 0.06f)
        {
            if (I == null) return;
            var d = b - a;
            if (d.sqrMagnitude < 0.01f) return;
            var it = I.Get(false, c);
            it.t.position = (a + b) * 0.5f;
            it.t.rotation = Quaternion.LookRotation(d);
            it.s0 = new Vector3(width, width, d.magnitude);
            it.s1 = new Vector3(0, 0, d.magnitude);
            it.life = it.max = dur;
            it.t.localScale = it.s0;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var it = live[i];
                it.life -= dt;
                if (it.life <= 0)
                {
                    it.t.gameObject.SetActive(false);
                    (it.sphere ? spheres : cubes).Push(it);
                    live[i] = live[live.Count - 1];
                    live.RemoveAt(live.Count - 1);
                    continue;
                }
                float k = 1 - it.life / it.max;
                it.t.localScale = Vector3.Lerp(it.s0, it.s1, k);
                if (it.sphere && it.s0.y > 0.06f && k > 0.6f) it.t.localScale *= Mathf.Lerp(1, 0, (k - 0.6f) / 0.4f);
            }
        }
    }
}
