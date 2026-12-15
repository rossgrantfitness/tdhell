using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TDFH
{
    /// <summary>Builds the downtown map: two lanes from hell gates to the enclave core, build pads, lane towers, ruins.</summary>
    public static class MapBuilder
    {
        static readonly Color Ground = new Color(.17f, .15f, .14f);
        static readonly Color Road = new Color(.09f, .085f, .08f);
        static readonly Color PadSide = new Color(.26f, .25f, .22f);
        static readonly Color PadRoad = new Color(.3f, .17f, .1f);

        public static void Build(GameManager gm)
        {
            var cfg = gm.Cfg;
            var root = new GameObject("Map").transform;
            root.SetParent(gm.transform, false);

            gm.Lanes = new Vector3[cfg.lanes.Count][];
            for (int i = 0; i < cfg.lanes.Count; i++) gm.Lanes[i] = cfg.lanes[i].points;

            Environment(gm);

            // Ground
            Prim.Make(PrimitiveType.Cube, root, new Vector3(0, -0.5f, 0), new Vector3(170, 1, 120), Ground, false, false).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Roads
            foreach (var pts in gm.Lanes)
            {
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    var road = Prim.Make(PrimitiveType.Cube, root, (a + b) * 0.5f + Vector3.up * 0.01f, new Vector3(6.5f, 0.02f, Vector3.Distance(a, b)), Road, false, false);
                    road.transform.rotation = Quaternion.LookRotation(b - a);
                    // dashed centre line
                    float len = Vector3.Distance(a, b);
                    for (float s = 2; s < len - 1; s += 4)
                    {
                        var p = Vector3.Lerp(a, b, s / len) + Vector3.up * 0.03f;
                        Prim.Make(PrimitiveType.Cube, root, p, new Vector3(0.15f, 0.01f, 1.5f), new Color(.35f, .3f, .15f), false, false).transform.rotation = Quaternion.LookRotation(b - a);
                    }
                }
                for (int i = 1; i < pts.Length - 1; i++)
                    Prim.Make(PrimitiveType.Cylinder, root, pts[i] + Vector3.up * 0.012f, new Vector3(6.5f, 0.01f, 6.5f), Road, false, false);
                HellGate(root, pts[0], Geo.Flat(pts[1] - pts[0]).normalized);
            }

            // Core
            var coreDef = cfg.Building("core");
            gm.Core = Building.Create(coreDef, cfg.corePos, null, gm.transform);

            // Lane towers (pre-built, upgradable, not movable)
            var tdef = cfg.Building("lanetower");
            for (int l = 0; l < gm.Lanes.Length; l++)
            {
                var pts = gm.Lanes[l];
                float L = Length(pts);
                foreach (float f in new[] { 0.5f, 0.78f })
                {
                    var p = PointAt(pts, L * f, out var dir);
                    var perp = new Vector3(-dir.z, 0, dir.x);
                    float side = Mathf.Sign(Vector3.Dot(perp, new Vector3(0, 0, pts[0].z)));
                    var pos = p + perp * side * 5.5f;
                    var pad = AddPad(gm, root, pos, false, l);
                    pad.fixedPad = true;
                    Building.Create(tdef, pos, pad, gm.transform);
                }
            }

            // Build pads along each lane
            for (int l = 0; l < gm.Lanes.Length; l++)
            {
                var pts = gm.Lanes[l];
                float L = Length(pts);
                int step = 0;
                for (float s = 9; s < L - 7; s += 6.5f, step++)
                {
                    var p = PointAt(pts, s, out var dir);
                    var perp = new Vector3(-dir.z, 0, dir.x);
                    if (step % 2 == 1 && s > 14 && s < L - 10) TryPad(gm, root, p, true, l);
                    TryPad(gm, root, p + perp * 5.5f, false, l);
                    TryPad(gm, root, p - perp * 5.5f, false, l);
                }
            }

            Ruins(gm, root);
        }

        static void TryPad(GameManager gm, Transform root, Vector3 p, bool lanePad, int lane)
        {
            foreach (var o in gm.Pads) if (Geo.FlatDist(o.pos, p) < (lanePad || o.lanePad ? 4.5f : 3.4f)) return;
            if (Geo.FlatDist(p, gm.Cfg.corePos) < 8f) return;
            if (!lanePad)
                foreach (var pts in gm.Lanes) if (Geo.DistToPolyline(p, pts) < 4.6f) return;
            if (Mathf.Abs(p.x) > 74 || Mathf.Abs(p.z) > 50) return;
            AddPad(gm, root, p, lanePad, lane);
        }

        static Pad AddPad(GameManager gm, Transform root, Vector3 p, bool lanePad, int lane)
        {
            var pad = new Pad { pos = p, lanePad = lanePad, lane = lane };
            var size = lanePad ? new Vector3(6f, 0.05f, 2.6f) : new Vector3(2.8f, 0.08f, 2.8f);
            var go = Prim.Make(PrimitiveType.Cube, root, p + Vector3.up * 0.03f, size, lanePad ? PadRoad : PadSide, false, false);
            if (lanePad) go.transform.rotation = Quaternion.LookRotation(gm.LaneDirAt(lane, p));
            pad.visual = go.GetComponent<Renderer>();
            gm.Pads.Add(pad);
            return pad;
        }

        public static void PaintPads(GameManager gm)
        {
            foreach (var pad in gm.Pads)
            {
                Color c = pad.lanePad ? PadRoad : PadSide;
                if (gm.buildMode && pad.Empty && !pad.fixedPad) c = pad.lanePad ? new Color(.55f, .3f, .12f) : new Color(.4f, .42f, .35f);
                if (pad == gm.hoverPad) c = new Color(.7f, .65f, .35f);
                if (pad == gm.selectedPad) c = new Color(1f, .8f, .3f);
                var m = Mats.Get(c, pad == gm.selectedPad || pad == gm.hoverPad);
                if (pad.visual.sharedMaterial != m) pad.visual.sharedMaterial = m;
            }
        }

        static void HellGate(Transform root, Vector3 p, Vector3 dir)
        {
            var g = new GameObject("Hell Gate").transform;
            g.SetParent(root, false);
            g.position = p;
            g.rotation = Quaternion.LookRotation(dir);
            var stone = new Color(.14f, .07f, .06f);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 8.4f, -1), new Vector3(10f, 1.4f, 1.8f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, 20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, -20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.2f), new Vector3(6.4f, 7.6f, 0.3f), new Color(.9f, .2f, .03f), true);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.0f), new Vector3(4.4f, 5.8f, 0.3f), new Color(1f, .6f, .15f), true);
            Prim.Make(PrimitiveType.Cylinder, g, new Vector3(0, 0.02f, -3), new Vector3(12, 0.01f, 9), new Color(.4f, .05f, .02f), true);
            var light = new GameObject("Gate Light").AddComponent<Light>();
            light.transform.SetParent(g, false);
            light.transform.localPosition = new Vector3(0, 4, 2);
            light.type = LightType.Point; light.color = new Color(1f, .35f, .1f); light.range = 22; light.intensity = 6;
        }

        static void Ruins(GameManager gm, Transform root)
        {
            var rng = new System.Random(1337);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var placed = new List<Vector3>();
            int tries = 0;
            while (placed.Count < 70 && tries++ < 2000)
            {
                var p = new Vector3(R(-80, 80), 0, R(-55, 55));
                bool bad = false;
                foreach (var pts in gm.Lanes) if (Geo.DistToPolyline(p, pts) < 10f) { bad = true; break; }
                if (bad) continue;
                foreach (var pad in gm.Pads) if (Geo.FlatDist(pad.pos, p) < 6f) { bad = true; break; }
                if (bad || Geo.FlatDist(p, gm.Cfg.corePos) < 14f) continue;
                foreach (var q in placed) if (Geo.FlatDist(p, q) < 7f) { bad = true; break; }
                if (bad) continue;
                placed.Add(p);

                // Keep ruins near the roads and the core low so they never hide the action from the isometric camera.
                float laneDist = float.MaxValue;
                foreach (var pts in gm.Lanes) laneDist = Mathf.Min(laneDist, Geo.DistToPolyline(p, pts));
                laneDist = Mathf.Min(laneDist, Geo.FlatDist(p, gm.Cfg.corePos) - 6f);
                float w = R(4, 9), d = R(4, 9), h = Mathf.Min(R(3, 16), 2.5f + (laneDist - 10f) * 0.6f);
                var b = new GameObject("Ruin").transform;
                b.SetParent(root, false);
                b.position = p;
                b.rotation = Quaternion.Euler(0, R(0, 90), 0);
                var shade = R(.12f, .22f);
                var wallC = new Color(shade, shade * .95f, shade * .9f);
                Prim.Make(PrimitiveType.Cube, b, new Vector3(0, h / 2, 0), new Vector3(w, h, d), wallC);
                // broken top
                Prim.Make(PrimitiveType.Cube, b, new Vector3(w * .2f, h + 0.8f, 0), new Vector3(w * .5f, 1.6f, d * .7f), wallC * .9f).transform.localRotation = Quaternion.Euler(0, 0, R(-15, 15));
                // lit / burning windows
                int floors = Mathf.FloorToInt(h / 3);
                for (int f = 0; f < floors; f++)
                    for (int x = 0; x < 3; x++)
                    {
                        if (rng.NextDouble() > 0.22) continue;
                        var col = rng.NextDouble() < 0.6 ? new Color(1f, .45f, .1f) : new Color(.9f, .75f, .4f);
                        Prim.Make(PrimitiveType.Cube, b, new Vector3(-w * .3f + x * w * .3f, 1.6f + f * 3f, d / 2 + 0.02f), new Vector3(0.9f, 1.1f, 0.05f), col, true, false);
                    }
                if (rng.NextDouble() < 0.18)
                {
                    var fire = new GameObject("Fire").AddComponent<Light>();
                    fire.transform.SetParent(b, false);
                    fire.transform.localPosition = new Vector3(0, h + 2, 0);
                    fire.type = LightType.Point; fire.color = new Color(1f, .45f, .15f); fire.range = 14; fire.intensity = 3;
                    Prim.Make(PrimitiveType.Sphere, b, new Vector3(0, h + 1.2f, 0), new Vector3(2.5f, 2f, 2.5f), new Color(1f, .5f, .1f), true, false);
                }
            }

            // Wrecked cars scattered near (not on) the roads
            for (int i = 0; i < 26; i++)
            {
                var p = new Vector3(R(-70, 70), 0, R(-48, 48));
                bool bad = false;
                foreach (var pts in gm.Lanes) { float dd = Geo.DistToPolyline(p, pts); if (dd < 4.5f || dd > 9f) bad = true; else { bad = false; break; } }
                foreach (var pad in gm.Pads) if (Geo.FlatDist(pad.pos, p) < 3.5f) bad = true;
                if (bad) continue;
                var car = new GameObject("Wreck").transform;
                car.SetParent(root, false);
                car.position = p; car.rotation = Quaternion.Euler(0, R(0, 360), rng.NextDouble() < 0.2 ? 90 : 0);
                var c = new Color(R(.15f, .35f), R(.08f, .15f), R(.06f, .12f));
                Prim.Make(PrimitiveType.Cube, car, new Vector3(0, .5f, 0), new Vector3(1.9f, .8f, 4.2f), c);
                Prim.Make(PrimitiveType.Cube, car, new Vector3(0, 1.1f, -.3f), new Vector3(1.7f, .6f, 2.2f), c * .7f);
            }
        }

        static void Environment(GameManager gm)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.19f, .11f, .08f);
            float fm = gm.modifier != null ? gm.modifier.fogMult : 1f;
            RenderSettings.fogStartDistance = 30f * fm;
            RenderSettings.fogEndDistance = 120f * fm;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.32f, .26f, .28f);

            var cam = Camera.main;
            if (cam == null)
            {
                var cgo = new GameObject("Main Camera");
                cgo.tag = "MainCamera";
                cam = cgo.AddComponent<Camera>();
                cgo.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.fieldOfView = 40;
            cam.farClipPlane = 400;
            if (cam.GetComponent<CameraRig>() == null) cam.gameObject.AddComponent<CameraRig>();

            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) sun = l;
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.color = new Color(1f, .6f, .42f);
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48, -35, 0);

            // Drifting embers over the whole city
            var ps = new GameObject("Embers").AddComponent<ParticleSystem>();
            ps.transform.SetParent(gm.transform, false);
            ps.transform.position = new Vector3(0, 0.5f, 0);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.duration = 5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .5f, .1f), new Color(1f, .8f, .3f));
            main.maxParticles = 700;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 90;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(160, 1, 110);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.5f, 1.5f); vel.y = new ParticleSystem.MinMaxCurve(1f, 2.5f); vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Mats.Get(new Color(1f, .55f, .15f), true);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        public static float Length(Vector3[] pts)
        {
            float L = 0;
            for (int i = 0; i < pts.Length - 1; i++) L += Vector3.Distance(pts[i], pts[i + 1]);
            return L;
        }

        public static Vector3 PointAt(Vector3[] pts, float s, out Vector3 dir)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                float seg = Vector3.Distance(pts[i], pts[i + 1]);
                dir = Geo.Flat(pts[i + 1] - pts[i]).normalized;
                if (s <= seg) return Vector3.Lerp(pts[i], pts[i + 1], s / seg);
                s -= seg;
            }
            dir = Geo.Flat(pts[pts.Length - 1] - pts[pts.Length - 2]).normalized;
            return pts[pts.Length - 1];
        }
    }
}
