using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TDFH
{
    /// <summary>Builds the square map: three lanes (L, mid, 7) from the hell gate corner to the Enclave Core corner, checkpoint towers, build pads, ruins.</summary>
    public static class MapBuilder
    {
        // Comic palette: light, warm ground and cool asphalt so dark, saturated demons pop against it.
        static readonly Color Ground = new Color(.54f, .44f, .35f);
        static readonly Color Road = new Color(.27f, .26f, .31f);
        static readonly Color Curb = new Color(.74f, .71f, .66f);
        static readonly Color Dash = new Color(1f, .82f, .25f);
        static readonly Color PadSide = new Color(.48f, .56f, .5f);
        static readonly Color PadRoad = new Color(.74f, .46f, .2f);
        static readonly Color[] WallColors =
        {
            new Color(.7f, .36f, .28f), new Color(.78f, .66f, .5f), new Color(.34f, .55f, .58f),
            new Color(.8f, .64f, .32f), new Color(.5f, .52f, .62f), new Color(.62f, .5f, .44f),
        };
        static readonly Color[] CarColors =
        {
            new Color(.85f, .2f, .15f), new Color(.2f, .45f, .8f), new Color(.95f, .75f, .2f),
            new Color(.25f, .7f, .6f), new Color(.9f, .9f, .85f), new Color(.35f, .3f, .35f),
        };

        static Transform lights;

        public static void Build(GameManager gm)
        {
            var cfg = gm.Cfg;
            var map = new GameObject("Map").transform;
            map.SetParent(gm.transform, false);
            lights = new GameObject("Lights").transform;
            lights.SetParent(map, false);
            // Everything static goes under "Static" and gets merged into two meshes at the end (cheap to draw).
            var root = new GameObject("Static").transform;
            root.SetParent(map, false);

            gm.Lanes = new Vector3[cfg.lanes.Count][];
            for (int i = 0; i < cfg.lanes.Count; i++) gm.Lanes[i] = cfg.lanes[i].points;

            Environment(gm);

            // Ground (kept separate from the merged statics so it never shadows itself), plus scuffed patches for texture.
            Prim.Make(PrimitiveType.Cube, map, new Vector3(0, -0.5f, 0), new Vector3(150, 1, 150), Ground, false, false).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            {
                var prng = new System.Random(99);
                float PR(float a, float b) => a + (float)prng.NextDouble() * (b - a);
                Color[] patch = { new Color(.47f, .37f, .3f), new Color(.6f, .52f, .38f), new Color(.5f, .48f, .34f), new Color(.42f, .3f, .26f) };
                for (int i = 0; i < 90; i++)
                {
                    var p = new Vector3(PR(-66, 66), 0.001f + (i % 8) * 0.0018f, PR(-66, 66));
                    float s = PR(3, 11);
                    var g = Prim.Make(PrimitiveType.Cylinder, root, p, new Vector3(s, 0.00001f, s * PR(.5f, 1f)), patch[prng.Next(patch.Length)], false, false); // paper-thin: no side faces for the ink pass to outline
                    g.transform.rotation = Quaternion.Euler(0, PR(0, 180), 0);
                }
            }

            // Roads
            foreach (var pts in gm.Lanes)
            {
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    var rot = Quaternion.LookRotation(b - a);
                    float len = Vector3.Distance(a, b);
                    var road = Prim.Make(PrimitiveType.Cube, root, (a + b) * 0.5f + Vector3.up * 0.01f, new Vector3(6.5f, 0.02f, len), Road, false, false);
                    road.transform.rotation = rot;
                    // curbs
                    var side = rot * Vector3.right;
                    foreach (float sgn in new[] { -1f, 1f })
                        Prim.Make(PrimitiveType.Cube, root, (a + b) * 0.5f + side * sgn * 3.35f + Vector3.up * 0.06f, new Vector3(0.35f, 0.12f, len), Curb, false, false).transform.rotation = rot;
                    // dashed centre line
                    for (float s = 2; s < len - 1; s += 4)
                    {
                        var p = Vector3.Lerp(a, b, s / len) + Vector3.up * 0.03f;
                        Prim.Make(PrimitiveType.Cube, root, p, new Vector3(0.22f, 0.01f, 1.6f), Dash, false, false).transform.rotation = rot;
                    }
                }
                for (int i = 1; i < pts.Length - 1; i++)
                    Prim.Make(PrimitiveType.Cylinder, root, pts[i] + Vector3.up * 0.012f, new Vector3(6.5f, 0.01f, 6.5f), Road, false, false);
            }
            // One big hell gate in the corner, facing the map, all three lanes pour out of it.
            HellGate(root, cfg.gatePos, Geo.Flat(-cfg.gatePos).normalized, 1.7f);

            // Core
            var coreDef = cfg.Building("core");
            gm.Core = Building.Create(coreDef, cfg.corePos, null, gm.transform);

            // Checkpoint towers: three per lane (outer, inner, base), pre-built, upgradable, repairable, rebuildable.
            var tdef = cfg.Building("lanetower");
            gm.TowerPads = new Pad[gm.Lanes.Length][];
            float[] fracs = { 0.36f, 0.6f, 0.83f };
            for (int l = 0; l < gm.Lanes.Length; l++)
            {
                var pts = gm.Lanes[l];
                float L = Length(pts);
                gm.TowerPads[l] = new Pad[fracs.Length];
                for (int k = 0; k < fracs.Length; k++)
                {
                    var p = PointAt(pts, L * fracs[k], out var dir);
                    var perp = new Vector3(-dir.z, 0, dir.x);
                    // Edge lanes put their towers on the inside of the square; the mid lane alternates sides.
                    float side = Mathf.Sign(Vector3.Dot(perp, -Geo.Flat(p)));
                    if (Geo.Flat(p).magnitude < 30f || Mathf.Abs(Vector3.Dot(perp, Geo.Flat(p).normalized)) < 0.3f) side = k % 2 == 0 ? 1 : -1;
                    var pos = p + perp * side * 5.5f;
                    var pad = AddPad(gm, root, pos, false, l);
                    pad.fixedPad = true;
                    pad.towerIndex = k;
                    pad.laneS = L * fracs[k];
                    gm.TowerPads[l][k] = pad;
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
            Baker.Bake(root, "map_static", true);
        }

        static void TryPad(GameManager gm, Transform root, Vector3 p, bool lanePad, int lane)
        {
            foreach (var o in gm.Pads) if (Geo.FlatDist(o.pos, p) < (lanePad || o.lanePad ? 4.5f : 3.4f)) return;
            if (Geo.FlatDist(p, gm.Cfg.corePos) < 9f) return;
            if (!lanePad)
                foreach (var pts in gm.Lanes) if (Geo.DistToPolyline(p, pts) < 4.6f) return;
            if (Mathf.Abs(p.x) > gm.Cfg.mapHalf - 2 || Mathf.Abs(p.z) > gm.Cfg.mapHalf - 2) return;
            if (Geo.FlatDist(p, gm.Cfg.gatePos) < 16f) return;
            AddPad(gm, root, p, lanePad, lane);
        }

        static Pad AddPad(GameManager gm, Transform root, Vector3 p, bool lanePad, int lane)
        {
            var pad = new Pad { pos = p, lanePad = lanePad, lane = lane };
            var size = lanePad ? new Vector3(6f, 0.05f, 2.6f) : new Vector3(2.8f, 0.08f, 2.8f);
            var go = Prim.Make(PrimitiveType.Cube, root.parent, p + Vector3.up * 0.03f, size, lanePad ? PadRoad : PadSide, false, false); // pads stay separate: they recolor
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
                if (gm.buildMode && pad.Empty && !pad.fixedPad) c = pad.lanePad ? new Color(.95f, .55f, .2f) : new Color(.55f, .85f, .55f);
                if (pad == gm.hoverPad) c = new Color(.95f, .9f, .5f);
                if (pad == gm.selectedPad) c = new Color(1f, .8f, .3f);
                var m = Mats.Get(c, pad == gm.selectedPad || pad == gm.hoverPad);
                if (pad.visual.sharedMaterial != m) pad.visual.sharedMaterial = m;
            }
        }

        static void HellGate(Transform root, Vector3 p, Vector3 dir, float scale = 1f)
        {
            var g = new GameObject("Hell Gate").transform;
            g.SetParent(root, false);
            g.position = p;
            g.rotation = Quaternion.LookRotation(dir);
            g.localScale = Vector3.one * scale;
            var stone = new Color(.36f, .14f, .13f);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4f, 4f, -1), new Vector3(1.6f, 8f, 1.6f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 8.4f, -1), new Vector3(10f, 1.4f, 1.8f), stone);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(-4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, 20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(4.6f, 9.6f, -1), new Vector3(.5f, 2f, .5f), stone).transform.localRotation = Quaternion.Euler(0, 0, -20);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.2f), new Vector3(6.4f, 7.6f, 0.3f), new Color(.9f, .2f, .03f), true);
            Prim.Make(PrimitiveType.Cube, g, new Vector3(0, 3.9f, -1.0f), new Vector3(4.4f, 5.8f, 0.3f), new Color(1f, .6f, .15f), true);
            Prim.Make(PrimitiveType.Cylinder, g, new Vector3(0, 0.02f, -3), new Vector3(12, 0.01f, 9), new Color(.4f, .05f, .02f), true);
            var light = new GameObject("Gate Light").AddComponent<Light>();
            light.transform.SetParent(lights, false);
            light.transform.position = g.TransformPoint(new Vector3(0, 4, 2));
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
                var p = new Vector3(R(-62, 62), 0, R(-62, 62));
                bool bad = false;
                foreach (var pts in gm.Lanes) if (Geo.DistToPolyline(p, pts) < 10f) { bad = true; break; }
                if (bad) continue;
                foreach (var pad in gm.Pads) if (Geo.FlatDist(pad.pos, p) < 6f) { bad = true; break; }
                if (bad || Geo.FlatDist(p, gm.Cfg.corePos) < 14f || Geo.FlatDist(p, gm.Cfg.gatePos) < 16f) continue;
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
                var wallC = WallColors[rng.Next(WallColors.Length)] * R(.85f, 1.05f);
                var trim = new Color(wallC.r * .6f, wallC.g * .6f, wallC.b * .65f);
                Prim.Make(PrimitiveType.Cube, b, new Vector3(0, h / 2, 0), new Vector3(w, h, d), wallC);
                Prim.Make(PrimitiveType.Cube, b, new Vector3(0, 0.4f, 0), new Vector3(w + 0.3f, 0.8f, d + 0.3f), trim); // plinth
                // broken top
                Prim.Make(PrimitiveType.Cube, b, new Vector3(w * .2f, h + 0.8f, 0), new Vector3(w * .5f, 1.6f, d * .7f), wallC * .9f).transform.localRotation = Quaternion.Euler(0, 0, R(-15, 15));
                // rubble
                for (int k = 0; k < 3; k++)
                    Prim.Make(PrimitiveType.Cube, b, new Vector3(R(-w, w) * .6f, 0.3f, d * .5f + R(0.5f, 2f)), Vector3.one * R(.4f, .9f), trim).transform.localRotation = Quaternion.Euler(R(0, 40), R(0, 90), R(0, 40));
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
                    fire.transform.SetParent(lights, false);
                    fire.transform.position = b.TransformPoint(new Vector3(0, h + 2, 0));
                    fire.type = LightType.Point; fire.color = new Color(1f, .45f, .15f); fire.range = 14; fire.intensity = 3;
                    Prim.Make(PrimitiveType.Sphere, b, new Vector3(0, h + 1.2f, 0), new Vector3(2.5f, 2f, 2.5f), new Color(1f, .5f, .1f), true, false);
                }
            }

            // Wrecked cars scattered near (not on) the roads
            for (int i = 0; i < 26; i++)
            {
                var p = new Vector3(R(-56, 56), 0, R(-56, 56));
                bool bad = false;
                foreach (var pts in gm.Lanes) { float dd = Geo.DistToPolyline(p, pts); if (dd < 4.5f || dd > 9f) bad = true; else { bad = false; break; } }
                foreach (var pad in gm.Pads) if (Geo.FlatDist(pad.pos, p) < 3.5f) bad = true;
                if (bad) continue;
                var car = new GameObject("Wreck").transform;
                car.SetParent(root, false);
                car.position = p; car.rotation = Quaternion.Euler(0, R(0, 360), rng.NextDouble() < 0.2 ? 90 : 0);
                var c = CarColors[rng.Next(CarColors.Length)];
                Prim.Make(PrimitiveType.Cube, car, new Vector3(0, .5f, 0), new Vector3(1.9f, .8f, 4.2f), c);
                Prim.Make(PrimitiveType.Cube, car, new Vector3(0, 1.1f, -.3f), new Vector3(1.7f, .6f, 2.2f), new Color(.55f, .75f, .85f)); // windows
                Prim.Make(PrimitiveType.Cube, car, new Vector3(0, 1.43f, -.3f), new Vector3(1.75f, .08f, 2.25f), c * .85f); // roof
            }
        }

        static void Environment(GameManager gm)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Warm smoky haze far away only; the play space itself stays clear and bright.
            RenderSettings.fogColor = new Color(.82f, .5f, .36f);
            float fm = gm.modifier != null ? gm.modifier.fogMult : 1f;
            RenderSettings.fogStartDistance = 70f * fm;
            RenderSettings.fogEndDistance = 230f * fm;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.6f, .55f, .6f);
            // Toon shader globals (raw multipliers, so vectors rather than colors): cool violet shadows, soft rim light.
            Shader.SetGlobalVector("_TDFH_ShadeColor", new Vector4(.58f, .5f, .7f, 1f));
            Shader.SetGlobalFloat("_TDFH_Rim", 0.3f);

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
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browsers have less GPU headroom: two shadow cascades instead of four.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) urp.shadowCascadeCount = 2;
#endif
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // Bloom (so glows pop), punchier contrast/saturation and a light vignette.
            var profile = Resources.Load<VolumeProfile>("TDFH_Volume");
            if (profile != null)
            {
                var vol = new GameObject("Post").AddComponent<Volume>();
                vol.transform.SetParent(gm.transform, false);
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            Light sun = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) sun = l;
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; }
            sun.color = new Color(1f, .9f, .78f);
            sun.intensity = 1.35f;
            sun.shadowStrength = 0.7f;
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
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(130, 1, 130);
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
