using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;

namespace TDFH
{
    /// <summary>Shared, cached materials. Toon (cel-shaded) for bodies, Glow (unlit, HDR so it blooms) for eyes, fire and effects.</summary>
    public static class Mats
    {
        public const float GlowBoost = 1.7f;
        static Material lit, unlit, vLit, vGlow, vFlash;
        static readonly Dictionary<Color, Material> litCache = new Dictionary<Color, Material>();
        static readonly Dictionary<Color, Material> unlitCache = new Dictionary<Color, Material>();
        static readonly Dictionary<Material, Color> source = new Dictionary<Material, Color>();
        static readonly HashSet<Material> glows = new HashSet<Material>();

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
            c.a = 1;
            var cache = glow ? unlitCache : litCache;
            if (cache.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(glow ? unlit : lit);
            var shown = glow ? c * GlowBoost : c;
            shown.a = 1;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", shown);
            m.enableInstancing = true;
            cache[c] = m;
            source[m] = c;
            if (glow) glows.Add(m);
            return m;
        }

        /// <summary>The color a cached material was made with, and whether it glows.</summary>
        public static bool Describe(Material m, out Color c, out bool glow)
        {
            c = default;
            glow = m != null && glows.Contains(m);
            return m != null && source.TryGetValue(m, out c);
        }

        // Shared materials for baked meshes: the color lives in the vertices, so every demon of every type shares one material.
        public static Material VertexLit => vLit != null ? vLit : (vLit = MakeVertex(false, 0));
        public static Material VertexFlash => vFlash != null ? vFlash : (vFlash = MakeVertex(false, 1));
        public static Material VertexGlow => vGlow != null ? vGlow : (vGlow = MakeVertex(true, 0));

        static Material MakeVertex(bool glow, float flash)
        {
            if (lit == null) Init();
            var m = new Material(glow ? unlit : lit);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_UseVertexColor")) m.SetFloat("_UseVertexColor", 1);
            if (m.HasProperty("_Flash")) m.SetFloat("_Flash", flash);
            m.enableInstancing = true;
            return m;
        }
    }

    public static class Prim
    {
        // Primitive meshes are fetched once and reused: no throwaway colliders (which the browser build doesn't even have).
        static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();

        static Mesh MeshOf(PrimitiveType t)
        {
            if (meshes.TryGetValue(t, out var m) && m != null) return m;
            m = Resources.GetBuiltinResource<Mesh>(t + ".fbx");
            if (m == null)
            {
                var tmp = GameObject.CreatePrimitive(t);
                m = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            meshes[t] = m;
            return m;
        }

        public static GameObject Make(PrimitiveType t, Transform parent, Vector3 localPos, Vector3 scale, Color c, bool glow = false, bool shadows = true)
        {
            var go = new GameObject(t.ToString());
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(t);
            go.AddComponent<MeshRenderer>();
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

    /// <summary>
    /// Merges a primitive-built visual into one lit mesh + one glow mesh with the colors baked into the vertices.
    /// Hundreds of demons then cost two renderers each instead of five to fifteen. Meshes are cached per key (enemy type).
    /// </summary>
    public static class Baker
    {
        static readonly Dictionary<string, Mesh[]> cache = new Dictionary<string, Mesh[]>();

        /// <summary>Returns the lit renderer (for hit flashes), or null.</summary>
        public static MeshRenderer Bake(Transform root, string key, bool castShadows = false)
        {
            if (!cache.TryGetValue(key, out var meshes) || meshes[0] == null && meshes[1] == null)
            {
                meshes = new[] { Build(root, false), Build(root, true) };
                cache[key] = meshes;
            }
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var ch = root.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }
            MeshRenderer litR = null;
            if (meshes[0] != null) litR = Attach(root, "Lit", meshes[0], Mats.VertexLit, castShadows);
            if (meshes[1] != null) Attach(root, "Glow", meshes[1], Mats.VertexGlow, false);
            return litR;
        }

        static Mesh Build(Transform root, bool glow)
        {
            var parts = new List<CombineInstance>();
            var temps = new List<Mesh>();
            var toRoot = root.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!Mats.Describe(r.sharedMaterial, out var c, out var g) || g != glow) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var m = Object.Instantiate(mf.sharedMesh);
                var lc = (g ? c * Mats.GlowBoost : c).linear;
                lc.a = 1;
                var cols = new Color[m.vertexCount];
                for (int k = 0; k < cols.Length; k++) cols[k] = lc;
                m.colors = cols;
                temps.Add(m);
                parts.Add(new CombineInstance { mesh = m, transform = toRoot * r.transform.localToWorldMatrix });
            }
            if (parts.Count == 0) return null;
            var mesh = new Mesh { name = "Baked" };
            if (parts.Count > 0) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            foreach (var t in temps) Object.Destroy(t);
            return mesh;
        }

        static MeshRenderer Attach(Transform root, string name, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = mat != Mats.VertexGlow;
            return mr;
        }
    }

    /// <summary>Thin wrapper over the new Input System so mouse/keyboard and gamepad both work.</summary>
    public static class Inp
    {
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;
        public static Gamepad Pad => Gamepad.current;

        static Touchscreen T => Touchscreen.current;
        static float lastTouch = -10f;
        static int touchFrame = -1;
        static Vector2 touchPos;

        /// <summary>Tracks the touchscreen once per frame: a tap counts as a left click at the finger.</summary>
        static void PollTouch()
        {
            if (touchFrame == Time.frameCount) return;
            touchFrame = Time.frameCount;
            var t = T;
            if (t == null) return;
            var pt = t.primaryTouch;
            if (pt.press.isPressed || pt.press.wasPressedThisFrame || pt.press.wasReleasedThisFrame)
            {
                touchPos = pt.position.ReadValue();
                lastTouch = Time.unscaledTime;
            }
        }

        /// <summary>True for a short while after any touch: the browser also fires fake mouse clicks for taps, which must be ignored.</summary>
        public static bool UsingTouch { get { PollTouch(); return Time.unscaledTime - lastTouch < 0.8f; } }
        /// <summary>A finger went down this frame.</summary>
        public static bool TouchTap { get { PollTouch(); return T != null && T.primaryTouch.press.wasPressedThisFrame; } }
        public static Vector2 TouchPos { get { PollTouch(); return touchPos; } }

        public static bool Down(Key k) => K != null && K[k].wasPressedThisFrame;
        public static bool Held(Key k) => K != null && K[k].isPressed;
        public static bool RightClick => M != null && M.rightButton.wasPressedThisFrame && !UsingTouch;
        public static bool RightHeld => M != null && M.rightButton.isPressed && !UsingTouch;
        public static bool LeftClick => TouchTap || (M != null && M.leftButton.wasPressedThisFrame && !UsingTouch);
        public static bool MiddleHeld => M != null && M.middleButton.isPressed;
        public static Vector2 MousePos => UsingTouch ? TouchPos : M != null ? M.position.ReadValue() : new Vector2(Screen.width / 2f, Screen.height / 2f);
        public static Vector2 MouseDelta => M != null ? M.delta.ReadValue() : Vector2.zero;
        public static float Scroll => M != null ? M.scroll.ReadValue().y : 0f;
        public static Vector2 LStick => Pad != null ? Pad.leftStick.ReadValue() : Vector2.zero;
        public static Vector2 RStick => Pad != null ? Pad.rightStick.ReadValue() : Vector2.zero;
        public static bool PadDown(System.Func<Gamepad, ButtonControl> b) => Pad != null && b(Pad).wasPressedThisFrame;
        public static bool PadHeld(System.Func<Gamepad, ButtonControl> b) => Pad != null && b(Pad).isPressed;

        /// <summary>Where the mouse (or finger) points on the terrain: marches the camera ray down onto the hill.</summary>
        public static bool MouseGround(out Vector3 p)
        {
            p = Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return false;
            return Geo.RayGround(cam.ScreenPointToRay(MousePos), out p);
        }
    }

    public static class Geo
    {
        /// <summary>Terrain height at a point (the hill sets this; flat ground by default).</summary>
        public static System.Func<Vector3, float> Ground = p => 0f;
        /// <summary>Highest the terrain gets, where ray marching starts.</summary>
        public static float GroundTop = 8.5f;

        public static bool RayGround(Ray ray, out Vector3 p)
        {
            p = Vector3.zero;
            var o = ray.origin; var d = ray.direction;
            if (d.y > -1e-4f) return false;
            float t0 = Mathf.Max(0f, (GroundTop - o.y) / d.y), t1 = -o.y / d.y;
            if (t1 < 0) return false;
            float prev = t0;
            for (float t = t0; ; t += 0.3f)
            {
                if (t > t1) t = t1;
                var q = o + d * t;
                if (q.y <= Ground(q) + 1e-3f)
                {
                    // Refine between the last point above ground and this one.
                    float lo = prev, hi = t;
                    for (int i = 0; i < 10; i++)
                    {
                        float m = (lo + hi) * 0.5f;
                        var mq = o + d * m;
                        if (mq.y <= Ground(mq)) hi = m; else lo = m;
                    }
                    p = o + d * hi;
                    p.y = Ground(p);
                    return true;
                }
                if (t >= t1) break;
                prev = t;
            }
            p = o + d * t1; p.y = 0;
            return true;
        }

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

    /// <summary>
    /// Procedurally synthesized sound: layered transients, sub-bass thumps and saturation for weight, a few variants
    /// per sound and random pitch per play so a swarm never sounds like a machine gun of identical beeps.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I;
        AudioSource[] voices;
        int next;
        public AudioClip shot, snipe, boom, levelUp, hit, build, horn, thump, pop, splat, whoosh;
        readonly Dictionary<AudioClip, AudioClip[]> variants = new Dictionary<AudioClip, AudioClip[]>();
        readonly Dictionary<AudioClip, float> last = new Dictionary<AudioClip, float>();
        const int Rate = 44100;
        System.Random rng;

        float N() => (float)(rng.NextDouble() * 2 - 1);
        static float Sat(float x, float drive) => (float)(System.Math.Tanh(x * drive) / System.Math.Tanh(drive));
        static float Sweep(float t, float f0, float f1, float time) => Mathf.Lerp(f0, f1, Mathf.Clamp01(t / time));

        void Awake()
        {
            I = this;
            voices = new AudioSource[16];
            for (int i = 0; i < voices.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                voices[i] = s;
            }
            rng = new System.Random(7);

            shot = Set(3, v => Gun(v));
            snipe = Set(2, v => Snipe(v));
            hit = Set(3, v => Impact(v));
            pop = Set(3, v => Pop(v));
            splat = Set(3, v => Splat(v));
            boom = Set(2, v => Boom(v));
            thump = Set(2, v => Thump(v));
            whoosh = Set(2, v => Whoosh(v));
            build = Make("build", 0.18f, t => Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * (t < 0.09f ? 330 : 495))) * 0.3f * Mathf.Exp(-6 * t));
            levelUp = Make("levelup", 0.7f, t =>
            {
                float[] notes = { 440f, 554f, 659f, 880f };
                int i = Mathf.Min(3, (int)(t / 0.12f));
                float lt = t - i * 0.12f;
                return (Mathf.Sin(t * 2 * Mathf.PI * notes[i]) * 0.5f + Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * notes[i] * 0.5f)) * 0.12f) * Mathf.Exp(-4 * lt) * (i == 3 ? Mathf.Exp(-3 * lt) : 1);
            });
            horn = Horn();
        }

        AudioClip Set(int n, System.Func<int, AudioClip> make)
        {
            var arr = new AudioClip[n];
            for (int v = 0; v < n; v++) arr[v] = make(v);
            variants[arr[0]] = arr;
            return arr[0];
        }

        AudioClip Make(string name, float len, System.Func<float, float> f) => FromData(name, Render(len, f));

        static float[] Render(float len, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = f(i / (float)Rate);
            return data;
        }

        static AudioClip FromData(string name, float[] data)
        {
            float peak = 0.001f;
            for (int i = 0; i < data.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            float g = 0.92f / peak;
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * g, -1, 1);
            // 2 ms fade-out so tails never click.
            int fade = Mathf.Min(data.Length, Rate / 500);
            for (int i = 0; i < fade; i++) data[data.Length - 1 - i] *= i / (float)fade;
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        // Gunshot: noise crack through a closing low-pass, plus a sub thump that drops in pitch, all driven into saturation.
        AudioClip Gun(int v)
        {
            float lp = 0; double ph = 0; float f0 = 115 + 18 * v;
            return Make("shot" + v, 0.17f, t =>
            {
                float n = N();
                lp += (n - lp) * Mathf.Lerp(0.85f, 0.07f, Mathf.Clamp01(t / 0.05f));
                ph += Sweep(t, f0, 42, 0.07f) / Rate;
                float sub = Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-19 * t);
                float click = t < 0.0025f ? n : 0;
                return Sat(lp * 1.3f * Mathf.Exp(-24 * t) + sub * 0.95f + click * 0.7f, 2.4f);
            });
        }

        AudioClip Snipe(int v)
        {
            float lp = 0; double ph = 0;
            var d = Render(0.6f, t =>
            {
                float n = N();
                lp += (n - lp) * Mathf.Lerp(0.95f, 0.05f, Mathf.Clamp01(t / 0.12f));
                ph += Sweep(t, 85 + 10 * v, 32, 0.25f) / Rate;
                float crack = n * Mathf.Exp(-70 * t);
                return Sat(crack * 0.8f + lp * Mathf.Exp(-9 * t) * 0.9f + Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-7 * t), 2.6f);
            });
            int delay = (int)(0.085f * Rate);
            for (int i = d.Length - 1; i >= delay; i--) d[i] += d[i - delay] * 0.32f; // street echo
            return FromData("snipe" + v, d);
        }

        // Flesh impact: dull thwack.
        AudioClip Impact(int v)
        {
            float lp = 0; double ph = 0;
            return Make("hit" + v, 0.1f, t =>
            {
                lp += (N() - lp) * (0.35f + 0.1f * v);
                ph += Sweep(t, 210 - 20 * v, 70, 0.06f) / Rate;
                return Sat(lp * Mathf.Exp(-48 * t) * 0.9f + Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-30 * t) * 0.8f, 2f);
            });
        }

        // Fodder death: a fat comic "pop" with a little wet squelch.
        AudioClip Pop(int v)
        {
            float lp = 0, lp2 = 0; double ph = 0;
            return Make("pop" + v, 0.12f, t =>
            {
                float n = N();
                lp += (n - lp) * 0.3f; lp2 += (lp - lp2) * 0.08f;
                ph += Sweep(t, 600 + 70 * v, 140, 0.05f) / Rate;
                float tone = Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-26 * t);
                float click = t < 0.0015f ? 1f : 0f;
                return Sat(tone + (lp - lp2) * Mathf.Exp(-35 * t) * 0.6f + click * 0.5f, 1.8f);
            });
        }

        // Big death: wet splatter with a body thump.
        AudioClip Splat(int v)
        {
            float lp = 0; double ph = 0; float wob = 0;
            return Make("splat" + v, 0.4f, t =>
            {
                lp += (N() - lp) * 0.14f;
                wob += (N() - wob) * 0.02f;
                float am = 0.55f + 0.45f * Mathf.Sin(t * 2 * Mathf.PI * (17 + 7 * v) + wob * 6f);
                ph += Sweep(t, 100 + 10 * v, 38, 0.12f) / Rate;
                float sub = Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-13 * t);
                return Sat(lp * am * Mathf.Exp(-7 * t) * 1.6f + sub, 2.6f);
            });
        }

        AudioClip Boom(int v)
        {
            float lp = 0, crack = 0; double ph = 0;
            return Make("boom" + v, 1.15f, t =>
            {
                float n = N();
                lp += (n - lp) * Mathf.Lerp(0.5f, 0.03f, Mathf.Clamp01(t / 0.35f));
                ph += Sweep(t, 72 - 6 * v, 26, 0.5f) / Rate;
                crack *= 0.985f;
                if (rng.NextDouble() < 0.0016 * (1.2 - t)) crack = 0.9f * Mathf.Exp(-2.2f * t);
                float sub = Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-3.2f * t);
                return Sat(sub * 1.05f + lp * Mathf.Exp(-3.6f * t) * 1.4f + crack * n * 0.5f, 3f);
            });
        }

        AudioClip Thump(int v)
        {
            double ph = 0;
            return Make("thump" + v, 0.16f, t =>
            {
                ph += Sweep(t, 140 - 15 * v, 44, 0.08f) / Rate;
                return Sat(Mathf.Sin((float)(ph * 2 * Mathf.PI)) * Mathf.Exp(-20 * t) + (t < 0.002f ? 0.6f : 0f), 2.2f);
            });
        }

        // Thrown knife.
        AudioClip Whoosh(int v)
        {
            float lp = 0, lp2 = 0; const float len = 0.14f;
            return Make("whoosh" + v, len, t =>
            {
                float n = N();
                lp += (n - lp) * Mathf.Lerp(0.05f, 0.45f + 0.1f * v, t / len);
                lp2 += (lp - lp2) * 0.04f;
                return (lp - lp2) * Mathf.Sin(Mathf.PI * t / len);
            });
        }

        AudioClip Horn()
        {
            return Make("horn", 1.5f, t =>
            {
                float f = 82 + Mathf.Sin(t * 30) * 2;
                float saw = 2 * ((t * f) % 1f) - 1;
                float saw2 = 2 * ((t * f * 1.007f) % 1f) - 1;
                float env = Mathf.Min(1, t * 6) * Mathf.Exp(-1.1f * t);
                return Sat((saw + saw2) * 0.3f * env + Mathf.Sin(t * 2 * Mathf.PI * f * 0.5f) * 0.4f * env, 1.8f);
            });
        }

        public static void Play(AudioClip c, float vol = 1f, float minGap = 0.05f, float pitchVar = 0.07f)
        {
            if (I == null || c == null) return;
            float now = Time.unscaledTime;
            if (I.last.TryGetValue(c, out var t) && now - t < minGap) return;
            I.last[c] = now;
            if (I.variants.TryGetValue(c, out var set)) c = set[Random.Range(0, set.Length)];
            I.next = (I.next + 1) % I.voices.Length;
            var s = I.voices[I.next];
            s.pitch = 1f + Random.Range(-pitchVar, pitchVar);
            s.PlayOneShot(c, vol);
        }
    }

    /// <summary>Pooled cheap visual effects: bursts, tracers, rings, flying gibs and blood splats on the ground.</summary>
    public class Fx : MonoBehaviour
    {
        public static Fx I;
        enum Mode { Pop, Gib }
        class Item { public Transform t; public Renderer r; public float life, max; public Vector3 s0, s1, vel, spin; public bool sphere; public Mode mode; }
        class Decal { public Transform t; public Renderer r; public float age, size; public Vector3 scale; }

        readonly List<Item> live = new List<Item>();
        readonly Dictionary<PrimitiveType, Stack<Item>> pools = new Dictionary<PrimitiveType, Stack<Item>>();
        const int MaxGibs = 280, MaxDecals = 160;
        int gibs;
        readonly Decal[] decals = new Decal[MaxDecals];
        int decalNext;

        void Awake() { I = this; }

        Item Get(PrimitiveType type, Color c, bool glow)
        {
            if (!pools.TryGetValue(type, out var st)) pools[type] = st = new Stack<Item>();
            Item it;
            if (st.Count > 0) it = st.Pop();
            else
            {
                var go = Prim.Make(type, transform, Vector3.zero, Vector3.one, c, glow, false);
                it = new Item { t = go.transform, r = go.GetComponent<Renderer>(), sphere = type == PrimitiveType.Sphere };
            }
            it.r.sharedMaterial = Mats.Get(c, glow);
            it.r.shadowCastingMode = ShadowCastingMode.Off;
            it.mode = Mode.Pop;
            it.vel = it.spin = Vector3.zero;
            it.t.gameObject.SetActive(true);
            live.Add(it);
            return it;
        }

        public static void Burst(Vector3 pos, float radius, Color c, float dur = 0.25f)
        {
            if (I == null) return;
            var it = I.Get(PrimitiveType.Sphere, c, true);
            it.t.position = pos; it.t.rotation = Quaternion.identity;
            it.s0 = Vector3.one * radius * 0.6f; it.s1 = Vector3.one * radius * 2f;
            it.life = it.max = dur;
            it.t.localScale = it.s0;
        }

        public static void Ring(Vector3 pos, float radius, Color c, float dur = 0.5f)
        {
            if (I == null) return;
            var it = I.Get(PrimitiveType.Sphere, c, true);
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
            var it = I.Get(PrimitiveType.Cube, c, true);
            it.t.position = (a + b) * 0.5f;
            it.t.rotation = Quaternion.LookRotation(d);
            it.s0 = new Vector3(width, width, d.magnitude);
            it.s1 = new Vector3(0, 0, d.magnitude);
            it.life = it.max = dur;
            it.t.localScale = it.s0;
        }

        /// <summary>Chunks that fly out, tumble, bounce once or twice and shrink away.</summary>
        public static void Gibs(Vector3 pos, Color c, int n, float power, float size = 0.22f)
        {
            if (I == null) return;
            for (int i = 0; i < n && I.gibs < MaxGibs; i++)
            {
                var it = I.Get(PrimitiveType.Cube, c, false);
                I.gibs++;
                it.mode = Mode.Gib;
                float s = size * Random.Range(0.6f, 1.4f);
                it.s0 = it.s1 = new Vector3(s, s, s);
                it.t.localScale = it.s0;
                it.t.position = pos + Random.insideUnitSphere * 0.3f;
                it.t.rotation = Random.rotation;
                var dir = Random.insideUnitSphere; dir.y = Mathf.Abs(dir.y) + 0.7f;
                it.vel = dir.normalized * power * Random.Range(0.6f, 1.2f);
                it.spin = Random.insideUnitSphere * 720f;
                it.life = it.max = Random.Range(0.9f, 1.4f);
            }
        }

        /// <summary>Flat blood splat on the ground (a blob plus droplets). Oldest splats are recycled.</summary>
        public static void Splat(Vector3 pos, float size, Color c)
        {
            if (I == null) return;
            for (int k = 0; k < 3; k++)
            {
                float s = k == 0 ? size : size * Random.Range(0.18f, 0.32f);
                var off = k == 0 ? Vector3.zero : Random.insideUnitSphere * size * 0.8f;
                var dp = new Vector3(pos.x + off.x, 0, pos.z + off.z);
                if (Mathf.Abs(Geo.Ground(dp) - Geo.Ground(pos)) > 0.5f) continue; // droplet would land off a cliff edge
                I.PlaceDecal(dp, s, c);
            }
        }

        void PlaceDecal(Vector3 p, float size, Color c)
        {
            int idx = decalNext;
            decalNext = (decalNext + 1) % MaxDecals;
            var d = decals[idx];
            if (d == null)
            {
                var go = Prim.Make(PrimitiveType.Cylinder, transform, Vector3.zero, Vector3.one, c, false, false);
                d = decals[idx] = new Decal { t = go.transform, r = go.GetComponent<Renderer>() };
            }
            d.r.sharedMaterial = Mats.Get(c, false);
            d.t.gameObject.SetActive(true);
            p.y = Geo.Ground(p) + 0.035f + (idx % 16) * 0.0012f; // stagger heights so overlapping splats don't z-fight
            d.t.position = p;
            d.t.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            d.size = size;
            d.scale = new Vector3(size, 0.01f, size * Random.Range(0.65f, 1.05f));
            d.age = 0;
            d.t.localScale = d.scale * 0.3f;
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
                    if (it.mode == Mode.Gib) gibs--;
                    var type = it.sphere ? PrimitiveType.Sphere : PrimitiveType.Cube;
                    pools[type].Push(it);
                    live[i] = live[live.Count - 1];
                    live.RemoveAt(live.Count - 1);
                    continue;
                }
                float k = 1 - it.life / it.max;
                if (it.mode == Mode.Gib)
                {
                    var p = it.t.position;
                    it.vel.y -= 30f * dt;
                    p += it.vel * dt;
                    float floor = Geo.Ground(p) + it.s0.y * 0.5f;
                    if (p.y < floor - 1.2f)
                    {
                        // Flew into a cliff face: bounce off it instead of popping up on top.
                        p.x -= it.vel.x * dt; p.z -= it.vel.z * dt;
                        it.vel.x *= -0.4f; it.vel.z *= -0.4f;
                    }
                    else if (p.y < floor)
                    {
                        p.y = floor;
                        if (it.vel.y < 0) it.vel.y *= -0.35f;
                        it.vel.x *= 0.55f; it.vel.z *= 0.55f; it.spin *= 0.5f;
                    }
                    it.t.position = p;
                    it.t.Rotate(it.spin * dt, Space.World);
                    it.t.localScale = it.s0 * (k > 0.7f ? 1 - (k - 0.7f) / 0.3f : 1f);
                    continue;
                }
                it.t.localScale = Vector3.Lerp(it.s0, it.s1, k);
                if (it.sphere && it.s0.y > 0.06f && k > 0.6f) it.t.localScale *= Mathf.Lerp(1, 0, (k - 0.6f) / 0.4f);
            }

            for (int i = 0; i < decals.Length; i++)
            {
                var d = decals[i];
                if (d == null || !d.t.gameObject.activeSelf) continue;
                d.age += dt;
                if (d.age < 0.1f) d.t.localScale = d.scale * Mathf.Lerp(0.3f, 1f, d.age / 0.1f);
                else if (d.age > 6f)
                {
                    float f = 1 - (d.age - 6f) / 1.5f;
                    if (f <= 0) { d.t.gameObject.SetActive(false); continue; }
                    d.t.localScale = new Vector3(d.scale.x * f, d.scale.y, d.scale.z * f);
                }
                else d.t.localScale = d.scale;
            }
        }
    }
}
