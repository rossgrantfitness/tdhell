using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>
    /// Immediate-mode HUD on a virtual 1920-wide canvas. Every button works with a mouse click or a finger tap.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        const float VW = 1920;
        static float VH = 1080; // virtual height: 1080, or taller on windows narrower than 16:9
        static readonly List<Rect> uiRects = new List<Rect>();
        static float scale = 1;
        static bool fullscreenUI;
        static int touchUsedFrame = -1;

        GUIStyle label, small, big, huge, title, button, center, cardTitle, cardText;
        Texture2D white;

        static readonly Color Panel = new Color(0.06f, 0.05f, 0.05f, 0.86f);
        static readonly Color Ember = new Color(1f, .55f, .15f);
        static readonly Color Ash = new Color(.8f, .78f, .75f);

        public static bool PointerOverUI()
        {
            if (fullscreenUI) return true;
            var m = Inp.MousePos;
            var v = new Vector2(m.x / scale, (Screen.height - m.y) / scale);
            foreach (var r in uiRects) if (r.Contains(v)) return true;
            return false;
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm != null) MapBuilder.PaintPads(gm);
            if (gm != null && !gm.paused && !gm.Choosing) DamageNumbers.Tick(Time.unscaledDeltaTime * Mathf.Min(Juice.BaseScale, 1.5f));
            fpsSmooth = Mathf.Lerp(fpsSmooth, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
        }

        void Styles()
        {
            if (label != null) return;
            white = Texture2D.whiteTexture;
            label = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true };
            label.normal.textColor = Ash;
            small = new GUIStyle(label) { fontSize = 17, wordWrap = true };
            small.normal.textColor = new Color(.9f, .88f, .84f);
            big = new GUIStyle(label) { fontSize = 30, fontStyle = FontStyle.Bold, wordWrap = false };
            huge = new GUIStyle(label) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            title = new GUIStyle(label) { fontSize = 72, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            center = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle(GUI.skin.button) { fontSize = 20, richText = true, wordWrap = true };
            button.normal.textColor = Color.white; button.hover.textColor = Ember;
            cardTitle = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            cardTitle.normal.textColor = Color.white;
            cardText = new GUIStyle(small) { fontSize = 22, alignment = TextAnchor.UpperCenter };
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }
        void Outline(Rect r, Color c, float t) { Fill(new Rect(r.x - t, r.y - t, r.width + 2 * t, t), c); Fill(new Rect(r.x - t, r.yMax, r.width + 2 * t, t), c); Fill(new Rect(r.x - t, r.y, t, r.height), c); Fill(new Rect(r.xMax, r.y, t, r.height), c); }
        void PanelRect(Rect r) { Fill(r, Panel); Fill(new Rect(r.x, r.y, r.width, 2), new Color(Ember.r, Ember.g, Ember.b, .5f)); uiRects.Add(r); }
        void Bar(Rect r, float f, Color c) { Fill(r, new Color(0, 0, 0, .7f)); Fill(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(f), r.height - 2), c); }

        /// <summary>A button that fires on a mouse click or a finger tap (but never twice for one tap).</summary>
        bool Btn(Rect r, string text, bool enabled = true) => Btn(r, text, button, enabled);
        bool Btn(Rect r, string text, GUIStyle style, bool enabled = true)
        {
            var o = GUI.enabled; GUI.enabled = enabled;
            bool b = GUI.Button(r, text, style);
            GUI.enabled = o;
            if (Inp.UsingTouch) b = false; // browsers also send a fake mouse click for a tap: the tap is handled below instead
            if (enabled && Inp.TouchTap && touchUsedFrame != Time.frameCount)
            {
                var tp = Inp.TouchPos;
                if (r.Contains(new Vector2(tp.x / scale, (Screen.height - tp.y) / scale))) { touchUsedFrame = Time.frameCount; b = true; }
            }
            return b;
        }
        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        void OnGUI()
        {
            var gm = GameManager.I;
            if (gm == null) return;
            Styles();
            // Fit a 1920x1080 virtual canvas inside the window (narrow windows scale by width instead).
            scale = Mathf.Min(Screen.height / 1080f, Screen.width / VW);
            VH = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            if (Event.current.type == EventType.Layout) { uiRects.Clear(); fullscreenUI = false; }
            float vw = Screen.width / scale; // virtual width (aspect aware)

            if (Event.current.type == EventType.Repaint && gm.InMatch) { WorldBars(gm); DamageText(); }

            if (gm.phase == Phase.Briefing) { Briefing(gm, vw); return; }

            TopBar(gm, vw);
            BossBar(gm, vw);
            HeroPanel(gm, vw);
            if (gm.buildMode && gm.InMatch) BuildPanel(gm);
            if (gm.InMatch && gm.phase == Phase.Prep) PrepHint(gm, vw);

            if (gm.announceT > 0 && gm.InMatch && !gm.Choosing)
            {
                var c = huge.normal.textColor; huge.normal.textColor = new Color(1f, .7f, .3f, Mathf.Clamp01(gm.announceT * 2));
                GUI.Label(new Rect(0, 165, vw, 90), gm.announce, huge);
                huge.normal.textColor = c;
            }
            if (gm.Hero != null && gm.Hero.Dead && gm.InMatch)
                GUI.Label(new Rect(0, 400, vw, 60), $"<color=#ff5544>{gm.Hero.DisplayName} is back in {gm.Hero.respawnT:0.0}s</color>", huge);

            if (gm.Choosing && gm.InMatch) CardPick(gm, vw);
            if (gm.phase == Phase.Victory || gm.phase == Phase.Defeat) Debrief(gm, vw);
            if (gm.paused) Pause(gm, vw);
            if (gm.showHelp) Help(vw);
            if (gm.showFps) GUI.Label(new Rect(vw - 330, 74, 320, 30), $"<b>{fpsSmooth:0} FPS</b>  ·  {Enemy.All.Count} demons  <size=14>(F3)</size>", label);
        }

        // ---------- in-world health bars ----------
        void WorldBars(GameManager gm)
        {
            var cam = Camera.main;
            if (cam == null) return;
            void Draw(Unit u, Color c, float w, float h = 6)
            {
                var sp = cam.WorldToScreenPoint(u.Pos + Vector3.up * u.barHeight);
                if (sp.z < 0) return;
                float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                if (x < -50 || y < -50 || x > Screen.width / scale + 50 || y > VH + 50) return;
                Bar(new Rect(x - w / 2, y, w, h), u.hp / u.maxHp, c);
            }
            foreach (var e in Enemy.All)
            {
                if (e.def.boss) continue; // has its own big bar at the top
                if (e.def.hp < 40) continue; // swarm fodder dies in a hit or two; bars would just be noise
                if (e.hp < e.maxHp || e.def.elite) Draw(e, e.def.elite ? new Color(1f, .5f, 0f) : new Color(.85f, .15f, .1f), e.def.elite ? 70 : Mathf.Clamp(e.maxHp / 10f, 20, 50));
            }
            foreach (var u in Unit.Players)
            {
                if (!u.Alive) continue;
                if (u is Hero) Draw(u, new Color(.3f, .95f, .4f), 60);
                else if (u is Building b && b.isCore) Draw(u, new Color(.35f, .75f, 1f), 120, 9);
                else if (u.hp < u.maxHp) Draw(u, new Color(.3f, .7f, 1f), 40);
            }
        }

        // ---------- floating damage numbers / comic words ----------
        GUIStyle dmgStyle;
        float fpsSmooth = 60;
        static readonly Vector2[] InkOffsets = { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1), new Vector2(1, 1) };

        void DamageText()
        {
            var cam = Camera.main;
            if (cam == null || DamageNumbers.List.Count == 0) return;
            if (dmgStyle == null) dmgStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false, wordWrap = false };
            var baseMatrix = GUI.matrix;
            foreach (var n in DamageNumbers.List)
            {
                float t = n.t;
                var sp = cam.WorldToScreenPoint(n.pos + Vector3.up * (n.text != null ? t * 1.2f : t * 2.2f));
                if (sp.z < 0) continue;
                float x = sp.x / scale + n.jitter * t, y = (Screen.height - sp.y) / scale;
                float pop = t < 0.08f ? Mathf.Lerp(1.8f, 1f, t / 0.08f) : 1f;
                float fadeFrom = DamageNumbers.Life * 0.6f;
                float a = t > fadeFrom ? 1 - (t - fadeFrom) / (DamageNumbers.Life - fadeFrom) : 1;
                dmgStyle.fontSize = Mathf.RoundToInt(n.size * pop);
                var r = new Rect(x - 200, y - 50, 400, 100);
                string s = n.Label();
                if (n.text != null) GUIUtility.RotateAroundPivot(n.jitter * 0.5f, new Vector2(x * scale, y * scale));
                float o = Mathf.Max(2f, n.size * pop / 11f);
                dmgStyle.normal.textColor = new Color(.08f, .03f, .05f, a);
                foreach (var d in InkOffsets) GUI.Label(new Rect(r.x + d.x * o, r.y + d.y * o, r.width, r.height), s, dmgStyle);
                dmgStyle.normal.textColor = new Color(n.color.r, n.color.g, n.color.b, a);
                GUI.Label(r, s, dmgStyle);
                GUI.matrix = baseMatrix;
            }
        }

        // ---------- top bar ----------
        static string Clock(float s) { s = Mathf.Max(0, s); return $"{Mathf.FloorToInt(s / 60)}:{Mathf.FloorToInt(s % 60):00}"; }

        void TopBar(GameManager gm, float vw)
        {
            var r = new Rect(vw / 2 - 560, 0, 1120, 64);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 20, 4, 220, 32), $"<color=#{Hex(new Color(.85f, .8f, .55f))}>SCRAP</color> <b>{gm.Scrap}</b>", label);
            GUI.Label(new Rect(r.x + 20, 34, 260, 26), $"<size=15>{Enemy.All.Count} demons on the hill</size>", label);

            string phase = gm.phase == Phase.Prep ? "GET READY" : gm.phase == Phase.Defense ? $"WAVE {gm.wave}" : gm.phase.ToString().ToUpper();
            GUI.Label(new Rect(r.x + 300, 4, 440, 30), $"<b>{phase}</b>", center);
            string sub;
            if (gm.phase == Phase.Prep) sub = $"<color=#ffaa55>First wave in {gm.timer:0}s</color>";
            else if (!gm.bossCalled) sub = $"<color=#ff6040><b>{gm.BossName.ToUpper()}</b> COMES IN {Clock(gm.bossTimer)}</color>";
            else if (gm.Boss != null && gm.Boss.Alive) sub = $"<color=#ff4422><b>{gm.BossName.ToUpper()}</b> IS CLIMBING THE HILL</color>";
            else sub = gm.bossSlain ? "<color=#ffd060>THE BOSS IS DEAD</color>" : "";
            GUI.Label(new Rect(r.x + 300, 34, 440, 26), $"<size=17>{sub}</size>", center);

            GUI.Label(new Rect(r.x + 760, 6, 120, 30), "HOUSE", label);
            if (gm.Core != null)
            {
                float f = gm.Core.hp / gm.Core.maxHp;
                Bar(new Rect(r.x + 850, 13, 250, 20), f, f < 0.3f && Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.3f ? new Color(1f, .3f, .2f) : new Color(.35f, .75f, 1f));
                GUI.Label(new Rect(r.x + 856, 10, 250, 26), $"<size=14><color=#0a1420><b>{gm.Core.hp:0} / {gm.Core.maxHp:0}</b></color></size>", label);
            }
            GUI.Label(new Rect(r.x + 760, 38, 350, 24), $"<size=14>{gm.modifier.name} · F1 help · T speed</size>", label);

            // Game speed and pause (also for touch)
            var sr = new Rect(r.xMax + 8, 4, 70, 56);
            PanelRect(sr);
            if (Btn(sr, GameManager.FastForward ? "<b>2x</b>\n<size=12>T</size>" : "<b>1x</b>\n<size=12>T</size>")) gm.ToggleSpeed();
            var pr = new Rect(sr.xMax + 6, 4, 70, 56);
            PanelRect(pr);
            if (Btn(pr, "<b>II</b>\n<size=12>Esc</size>")) gm.SetPaused(true);

            // Next wave preview
            if (gm.InMatch && !gm.hordeBroken)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var (def, count) in gm.NextWave) { if (sb.Length > 0) sb.Append(" · "); sb.Append(count).Append(' ').Append(def.name); }
                string when = gm.phase == Phase.Defense ? $"in {gm.waveTimer:0}s" : "after prep";
                var nr = new Rect(vw / 2 - 560, 66, 1120, 28);
                Fill(nr, new Color(0, 0, 0, .45f));
                GUI.Label(nr, $"<size=15><color=#ffaa55>NEXT WAVE {when}:</color> {sb}</size>", center);
            }

            // Bring the boss early for a Scrap bonus, if you feel ready.
            if (gm.phase == Phase.Defense && !gm.bossCalled && gm.bossTimer > 25f)
            {
                var br = new Rect(vw - 330, 100, 320, 40);
                PanelRect(br);
                if (Btn(br, $"<size=15>Bring {gm.BossName} now  <color=#d8c890>+{Mathf.RoundToInt(gm.bossTimer * 2f)} Scrap</color></size>")) gm.ProvokeBoss();
            }
        }

        void PrepHint(GameManager gm, float vw)
        {
            var r = new Rect(vw / 2 - 330, VH - 330, 660, 120);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 16, r.y + 8, 628, 50), "<b>Build turrets on the green ledges</b> beside the road: click or tap one.\nYour hero holds the hilltop and fires on their own.", new GUIStyle(small) { alignment = TextAnchor.UpperCenter });
            if (Btn(new Rect(r.x + 180, r.y + 66, 300, 44), "<b>Send the first wave</b>  <size=14>(Space)</size>")) gm.StartWaves();
        }

        // ---------- boss ----------
        void BossBar(GameManager gm, float vw)
        {
            var b = gm.Boss;
            if (b == null || !b.Alive) return;
            var r = new Rect(vw / 2 - 420, 100, 840, 46);
            PanelRect(r);
            Bar(new Rect(r.x + 12, r.y + 24, r.width - 24, 14), b.hp / b.maxHp, new Color(.8f, .1f, .05f));
            foreach (float mark in new[] { 0.66f, 0.4f, 0.33f })
                Fill(new Rect(r.x + 12 + (r.width - 24) * mark, r.y + 22, 2, 18), new Color(1f, .8f, .3f, .8f));
            var phase = b is Butcher bu && bu.BossState == "ENRAGED" ? "  <color=#ff3a20>ENRAGED</color>" : "";
            GUI.Label(new Rect(r.x + 12, r.y, r.width - 24, 26), $"<size=18><b>{b.def.name.ToUpper()}</b>  {b.hp:0} / {b.maxHp:0}{phase}</size>", center);
        }

        // ---------- hero ----------
        void HeroPanel(GameManager gm, float vw)
        {
            var h = gm.Hero;
            if (h == null) return;
            var r = new Rect(vw / 2 - 400, VH - 176, 800, 176);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 16, r.y + 8, 380, 34), $"<b>{h.DisplayName.ToUpper()}</b>  <color=#{Hex(Ember)}>LEVEL {h.level}</color>{(h.Stunned ? " <color=#ff5040>STUNNED</color>" : "")}", big);
            GUI.Label(new Rect(r.x + 16, r.y + 44, 380, 26), $"<size=16>{h.StatusLine}</size>", label);
            Bar(new Rect(r.x + 16, r.y + 74, 370, 22), h.hp / h.maxHp, new Color(.3f, .9f, .35f));
            GUI.Label(new Rect(r.x + 20, r.y + 71, 370, 26), $"<size=15><color=#0b1a0b><b>{h.hp:0} / {h.maxHp:0}</b></color></size>", label);
            // XP: the bar that matters most here, every fill is an upgrade card.
            float xf = h.level >= Hero.MaxLevel ? 1 : h.xp / h.XpToNext;
            Bar(new Rect(r.x + 16, r.y + 104, 370, 20), xf, new Color(.55f, .8f, 1f));
            GUI.Label(new Rect(r.x + 20, r.y + 101, 370, 26), $"<size=15><color=#0a1020><b>XP  {(h.level >= Hero.MaxLevel ? "MAX" : $"{h.xp:0} / {h.XpToNext:0}")}</b></color></size>", label);
            GUI.Label(new Rect(r.x + 16, r.y + 130, 380, 40), $"<size=14>Cards: {gm.PickLog.Count} · Rerolls left: {gm.rerolls}\n{(gm.Meta.controlScheme == 1 ? "WASD to move" : "Click or tap the hilltop to move")}</size>", label);

            // Abilities: keys, or click / tap the button (auto-aims at the biggest threat).
            var keys = Hero.KeyNames;
            for (int i = 0; i < 4; i++)
            {
                var ar = new Rect(r.x + 404 + i * 98, r.y + 12, 90, 152);
                bool locked = h.rank[i] == 0;
                bool ready = !locked && h.cd[i] <= 0;
                Fill(ar, locked ? new Color(.1f, .1f, .1f) : ready ? new Color(.32f, .2f, .1f) : new Color(.18f, .14f, .12f));
                if (ready) Outline(ar, new Color(1f, .75f, .25f, .7f), 2);
                if (h.cd[i] > 0)
                {
                    float f = Mathf.Clamp01(h.cd[i] / h.CdTotal(i));
                    Fill(new Rect(ar.x, ar.y + ar.height * (1 - f), ar.width, ar.height * f), new Color(0, 0, 0, .6f));
                }
                GUI.Label(new Rect(ar.x + 6, ar.y + 2, 80, 34), $"<b>{keys[i]}</b>", big);
                GUI.Label(new Rect(ar.x + 3, ar.y + 40, 84, 60), $"<size=15>{(locked ? "<color=#888>" + h.AbilityName(i) + "</color>" : h.AbilityName(i))}</size>", new GUIStyle(small) { fontSize = 15, alignment = TextAnchor.UpperCenter });
                if (locked) GUI.Label(new Rect(ar.x + 2, ar.y + 100, 86, 40), i == 3 && h.level < Hero.UltLevel ? $"<size=13>card from Lv {Hero.UltLevel}</size>" : "<size=13><color=#ffd040>needs its card</color></size>", new GUIStyle(small) { fontSize = 13, alignment = TextAnchor.UpperCenter });
                int mr = Hero.MaxRank(i);
                for (int k = 0; k < mr; k++)
                    Fill(new Rect(ar.x + 45 - mr * 7 + k * 14, ar.y + 136, 10, 8), k < h.rank[i] ? new Color(1f, .75f, .2f) : new Color(.3f, .28f, .25f));
                if (h.cd[i] > 0) GUI.Label(new Rect(ar.x, ar.y + 100, 90, 22), $"<color=#ffaa55>{h.cd[i]:0.0}</color>", center);
                if (!locked && Btn(ar, "", GUIStyle.none, gm.InMatch && !gm.Choosing)) h.SmartCast(i);
            }
        }

        // ---------- level-up cards ----------
        void CardPick(GameManager gm, float vw)
        {
            fullscreenUI = true;
            Fill(new Rect(0, 0, vw, VH), new Color(0.02f, 0.01f, 0.02f, 0.72f));
            GUI.Label(new Rect(0, 90, vw, 80), $"<color=#ffd060>LEVEL {gm.Hero.level}!</color>", huge);
            GUI.Label(new Rect(0, 168, vw, 40), "Choose an upgrade" + (gm.pendingCards > 1 ? $"  <color=#ffaa55>({gm.pendingCards} picks waiting)</color>" : ""), center);
            int n = gm.Offer.Count;
            float w = 400, gap = 40, total = n * w + (n - 1) * gap, y = 240, hgt = 520;
            for (int i = 0; i < n; i++)
            {
                var c = gm.Offer[i];
                var cr = new Rect(vw / 2 - total / 2 + i * (w + gap), y, w, hgt);
                var kc = Cards.KindColor(c.kind);
                bool hover = cr.Contains(Event.current.mousePosition) && !Inp.UsingTouch;
                Fill(new Rect(cr.x - 4, cr.y - 4, cr.width + 8, cr.height + 8), hover ? kc : kc * 0.6f);
                Fill(cr, new Color(.09f, .07f, .08f, .97f));
                Fill(new Rect(cr.x, cr.y, cr.width, 56), new Color(kc.r * .45f, kc.g * .45f, kc.b * .45f, 1f));
                GUI.Label(new Rect(cr.x, cr.y + 6, cr.width, 44), $"<size=22><b><color=#{Hex(kc)}>{Cards.KindName(c.kind)}</color></b></size>", center);
                GUI.Label(new Rect(cr.x + 20, cr.y + 80, cr.width - 40, 110), c.Title(gm), cardTitle);
                Fill(new Rect(cr.x + 60, cr.y + 200, cr.width - 120, 2), kc * .7f);
                GUI.Label(new Rect(cr.x + 28, cr.y + 226, cr.width - 56, 200), c.Text(gm), cardText);
                string count = c.Count(gm);
                if (count != "") GUI.Label(new Rect(cr.x, cr.y + 420, cr.width, 30), $"<size=18><color=#999>{count}</color></size>", center);
                GUI.Label(new Rect(cr.x, cr.y + 460, cr.width, 40), $"<size=24><b>{i + 1}</b></size>", center);
                if (Btn(cr, "", GUIStyle.none)) { gm.PickCard(i); return; }
            }
            var rr = new Rect(vw / 2 - 170, y + hgt + 40, 340, 60);
            if (Btn(rr, gm.rerolls > 0 ? $"<b>Reroll</b> (X)  <size=15>{gm.rerolls} left</size>" : "<size=15>No rerolls left (more from the Chapel)</size>", gm.rerolls > 0)) gm.Reroll();
        }

        // ---------- build ----------
        void BuildPanel(GameManager gm)
        {
            var r = new Rect(10, VH - 560, 470, 550);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 14, r.y + 8, 330, 34), "<b>BUILD</b>", big);
            if (Btn(new Rect(r.xMax - 120, r.y + 8, 106, 36), "Close <size=13>(B)</size>")) { gm.buildMode = false; gm.selectedPad = null; return; }
            var pad = gm.selectedPad;
            if (pad == null)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 52, 440, 220), "Click or tap a build pad.\n\n<color=#88dd88>Green ledges</color>: turrets & support. They cover their own road and the turn above.\n<color=#e08050>Orange road pads</color>: walls & traps.\n\nGamepad: LB / RB step through the pads, D-pad picks, A builds.", small);
                return;
            }
            if (pad.Empty)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 46, 440, 26), pad.lanePad ? "<color=#e08050>ROAD PAD</color>: walls & traps" : "<color=#88dd88>LEDGE</color>: turrets & support", small);
                float y = r.y + 78;
                for (int i = 0; i < gm.Buildables.Count; i++)
                {
                    var d = gm.Buildables[i];
                    if (d.lanePad != pad.lanePad) continue;
                    var why = gm.CanBuild(pad, d);
                    bool sel = Inp.Pad != null && gm.padChoice == i;
                    string txt = $"<b>{i + 1}</b>  {d.name}  <color=#d8c890>{d.cost}</color>\n<size=14>{d.desc}</size>";
                    if (Btn(new Rect(r.x + 14, y, 440, 62), (sel ? "> " : "") + txt, why == null)) gm.TryBuild(pad, d);
                    y += 66;
                }
            }
            else
            {
                var b = pad.building;
                GUI.Label(new Rect(r.x + 14, r.y + 50, 440, 30), $"<b>{b.def.name}</b>  Tier {b.tier + 1}/{b.MaxTier + 1}", label);
                GUI.Label(new Rect(r.x + 14, r.y + 82, 440, 80), $"HP {b.hp:0}/{b.maxHp:0}\n" + (b.Shoots ? $"Damage {b.Damage:0} · Range {b.Range:0.0} · {1f / b.def.fireInterval:0.0} shots/s" : b.def.desc), small);
                if (b.CanUpgrade && Btn(new Rect(r.x + 14, r.y + 150, 440, 62), $"<b>U</b>  Upgrade  <color=#d8c890>{b.UpgradeCost}</color>\n<size=14>" +
                        (b.Shoots ? $"Damage {b.Damage:0} > {b.NextDamage:0} · Range {b.Range:0.0} > {b.NextRange:0.0} · HP {b.maxHp:0} > {b.NextMaxHp:0}" : $"HP {b.maxHp:0} > {b.NextMaxHp:0}") + "</size>", gm.Scrap >= b.UpgradeCost)) gm.TryUpgrade(b);
                if (Btn(new Rect(r.x + 14, r.y + 218, 440, 56), b.CanRepair ? $"<b>H</b>  Repair  <color=#d8c890>{b.RepairCost}</color>" : "<b>H</b>  Repair  <size=14>(full health)</size>", b.CanRepair && gm.Scrap > 0)) gm.TryRepair(b);
                if (Btn(new Rect(r.x + 14, r.y + 280, 440, 56), $"<b>X</b>  Sell  <color=#d8c890>+{b.SellValue}</color>")) gm.TrySell(b);
            }
        }

        // ---------- briefing / enclave ----------
        void Briefing(GameManager gm, float vw)
        {
            fullscreenUI = true;
            Fill(new Rect(0, 0, vw, VH), new Color(0.03f, 0.02f, 0.02f, 0.55f));
            GUI.Label(new Rect(80, 30, 1700, 110), "<color=#ff7a2a>TOWER DEFENSE FORCE</color><color=#d02010>: HELL</color>", title);
            GUI.Label(new Rect(84, 136, 1200, 50), "<i>The last house on the hill. They're coming up the road.</i>", label);

            var m = new Rect(80, 200, 820, 560);
            PanelRect(m);
            GUI.Label(new Rect(m.x + 20, m.y + 10, 780, 30), "<b>LEVEL</b>", label);
            for (int i = 0; i < gm.MissionCount && i < 2; i++)
            {
                bool sel = gm.mission == i, open = gm.MissionUnlocked(i);
                string txt = open ? (sel ? $"<b>{gm.MissionName(i)}</b>" : gm.MissionName(i)) : "<size=15>LOCKED: kill the boss in 1-1</size>";
                var br = new Rect(m.x + 20 + i * 395, m.y + 42, 385, 52);
                if (sel) Outline(br, Ember, 3);
                if (Btn(br, $"<size=17>{txt}</size>", open)) gm.SelectMission(i);
            }
            GUI.Label(new Rect(m.x + 20, m.y + 104, 780, 30), "<b>HERO</b>", label);
            string[] heroes = { "GUNNY  <size=14>Guns, turrets, artillery</size>", "VEX  <size=14>Knives, fire, blade storm</size>" };
            for (int i = 0; i < 2; i++)
            {
                bool sel = gm.Meta.selectedHero == i;
                var br = new Rect(m.x + 20 + i * 395, m.y + 136, 385, 52);
                if (sel) Outline(br, Ember, 3);
                if (Btn(br, sel ? $"<b>{heroes[i]}</b>" : heroes[i])) gm.SelectHero(i);
            }
            GUI.Label(new Rect(m.x + 20, m.y + 200, 780, 350),
                gm.Mission.brief + "\n\n" +
                $"<color=#ffaa55>HOW IT PLAYS</color>  Demons climb the spiral road to the house. Your hero holds the hilltop and fires on their own. Build turrets on the ledges with Scrap from kills. Every level-up, pick one of three upgrade cards.\n" +
                $"<color=#ffaa55>TO WIN</color>  {gm.BossName} comes up the road at {Clock(gm.Mission.cocoonTime)}. Kill him. If the house falls, you lose.\n" +
                $"<color=#ffaa55>HERO</color>  {gm.Hero.DisplayName}: {gm.Hero.Tagline}\n" +
                $"<color=#ffaa55>TONIGHT</color>  {gm.modifier.name}: {gm.modifier.desc}", small);

            var e = new Rect(940, 200, 900, 560);
            PanelRect(e);
            GUI.Label(new Rect(e.x + 20, e.y + 14, 860, 40), $"<b>THE ENCLAVE</b>   <color=#d8c890>{gm.Meta.supplies} Supplies</color>   <color=#ff8040>{gm.Meta.embers} Embers</color>", big);
            GUI.Label(new Rect(e.x + 20, e.y + 54, 860, 26), $"<size=16>Runs {gm.Meta.runs} · Wins {gm.Meta.wins} · Best wave {gm.Meta.bestWave} · Best level {gm.Meta.bestLevel} · Butchers slain {gm.Meta.bossKills}</size>", label);
            GUI.Label(new Rect(e.x + 20, e.y + 80, 860, 26), "<size=15>Permanent upgrades, bought with what each run brings home:</size>", label);
            var ups = gm.Meta.Upgrades();
            for (int i = 0; i < ups.Length; i++)
            {
                var u = ups[i];
                bool maxed = u.level >= u.max;
                bool afford = u.embersCurrency ? gm.Meta.embers >= u.cost : gm.Meta.supplies >= u.cost;
                string cost = maxed ? "MAX" : $"{u.cost} {(u.embersCurrency ? "Embers" : "Supplies")}";
                if (Btn(new Rect(e.x + 20, e.y + 110 + i * 66, 860, 60), $"<b>{u.name}</b> {u.level}/{u.max}  —  {u.desc}   <color=#d8c890>{cost}</color>", !maxed && afford))
                {
                    if (gm.Meta.TryBuy(i)) { Sfx.Play(Sfx.I.build, .6f); gm.Restart(); }
                }
            }
            int unlocked = Mathf.Min(MetaSave.RadioLogs.Length, 2 + gm.Meta.TotalUpgrades + gm.Meta.wins);
            GUI.Label(new Rect(e.x + 20, e.y + 450, 860, 100), $"<color=#88aacc>RADIO LOG {unlocked}/{MetaSave.RadioLogs.Length}</color>  <size=15>{MetaSave.RadioLogs[unlocked - 1]}</size>", small);

            if (Btn(new Rect(vw / 2 - 200, 790, 400, 84), "<size=34><b>DEFEND THE HILL</b></size>\n<size=15>Enter / Start / tap</size>")) gm.Deploy();
            var cr = new Rect(vw / 2 + 230, 802, 360, 60);
            Outline(cr, new Color(.4f, .8f, 1f), 2);
            if (Btn(cr, $"<b>CONTROLS:</b> {gm.ControlsName}\n<size=14>click to switch</size>")) gm.ToggleControls();
            GUI.Label(new Rect(80, 900, vw - 160, 140), "<size=17>" + ControlsLine(gm) + "\nTouch: tap the hilltop to move, tap a pad to build, tap an ability to fire it at the nearest threat, tap a card to pick it.\nGamepad: L-stick move · X Y B RB abilities · D-pad Up build · LB/RB pads · <> choose · A place · R-stick camera · Select start</size>", small);
        }

        static string ControlsLine(GameManager gm) => gm.Meta.controlScheme == 1
            ? "WASD move · your hero auto-fires (at the demon nearest the cursor) · LMB a demon to focus it · Q E F R abilities aim at the cursor · click a pad to build · 1-9 build · U upgrade · H repair · X sell · 1/2/3 pick a card · T speed · Scroll zoom · MMB turn · Space send wave · Esc pause · F1 help"
            : "Left-click the hilltop to move (or right-click anywhere) · your hero auto-fires · click a demon to focus it · Q W E R abilities aim at the cursor · click a pad to build · 1-9 build · U upgrade · H repair · X sell · 1/2/3 pick a card · T speed · Scroll zoom · MMB turn · Space send wave · Esc pause · F1 help";

        void Debrief(GameManager gm, float vw)
        {
            fullscreenUI = true;
            bool won = gm.phase == Phase.Victory;
            Fill(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.6f));
            var r = new Rect(vw / 2 - 450, 200, 900, 640);
            PanelRect(r);
            string head = won ? $"{gm.BossName.ToUpper()} IS DEAD" : "THE HOUSE HAS FALLEN";
            GUI.Label(new Rect(r.x, r.y + 30, r.width, 90), won ? $"<size=56><color=#ffd060>{head}</color></size>" : $"<size=50><color=#ff3a20>{head}</color></size>", huge);
            string bossLine = gm.bossSlain ? $"\n<color=#ffd060>{gm.BossName} was slain.</color>"
                : gm.Boss != null ? $"\n{gm.BossName} had {gm.Boss.hp / gm.Boss.maxHp * 100:0}% health left." : $"\n{gm.BossName} never even showed up.";
            GUI.Label(new Rect(r.x + 80, r.y + 150, 740, 360),
                $"Waves survived: <b>{gm.wave}</b>\nDemons killed: <b>{gm.kills}</b>   (elites {gm.eliteKills})\n{gm.Hero.DisplayName} reached level <b>{gm.Hero.level}</b> ({gm.PickLog.Count} upgrade cards)\nTime: {Clock(gm.matchTime)}{bossLine}\n\n" +
                $"<color=#d8c890>+{gm.rewardSupplies} Supplies</color>{(won ? "" : "  (halved on a loss)")}\n<color=#ff8040>+{gm.rewardEmbers} Embers</color>\n\n<size=18>Spend them in the Enclave to come back stronger.</size>", label);
            if (Btn(new Rect(r.x + 250, r.y + 540, 400, 70), "<size=26><b>BACK TO THE ENCLAVE</b></size>\n<size=14>Enter / A / tap</size>")) gm.Restart();
        }

        void Pause(GameManager gm, float vw)
        {
            fullscreenUI = true;
            Fill(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.6f));
            var r = new Rect(vw / 2 - 220, 300, 440, 430);
            PanelRect(r);
            GUI.Label(new Rect(r.x, r.y + 20, r.width, 60), "PAUSED", huge);
            if (Btn(new Rect(r.x + 40, r.y + 110, 360, 60), "<b>Resume</b>")) gm.SetPaused(false);
            if (Btn(new Rect(r.x + 40, r.y + 180, 360, 60), $"<b>Controls:</b> {gm.ControlsName}\n<size=14>click to switch</size>")) gm.ToggleControls();
            if (Btn(new Rect(r.x + 40, r.y + 250, 360, 60), "<b>Abandon the hill</b> (back to the Enclave)")) gm.Restart();
            if (Application.platform != RuntimePlatform.WebGLPlayer && Btn(new Rect(r.x + 40, r.y + 320, 360, 60), "<b>Quit game</b>")) Application.Quit();
        }

        static string K(int i) => Hero.KeyNames[i];

        void Help(float vw)
        {
            var r = new Rect(vw / 2 - 450, 120, 900, 720);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 24, r.y + 16, 850, 40), "<b>HOW TO HOLD THE HILL</b>  <size=16>(F1 to close)</size>", big);
            GUI.Label(new Rect(r.x + 24, r.y + 70, 850, 640),
                "<color=#ffaa55>Goal</color>: demons pour out of the hell portal at the foot of the hill and climb the spiral road to the house on top. Survive until the boss comes up the road, then kill it. If the house falls, you lose.\n" +
                "<color=#ffaa55>Your hero</color> holds the hilltop and fires automatically at the closest demon in reach. Move around the top to cover different sides. Click a demon to focus it.\n" +
                "<color=#ffaa55>Level-up cards</color>: every level pauses the fight for a pick of three: hero power, new abilities and ranks, turret boosts, Scrap, house upgrades. One reroll per run (more from the Chapel).\n" +
                $"  <b>Gunny</b>  {K(0)} Weapon Swap · {K(1)} Field Turret · {K(2)} Frag Out · {K(3)} Danger Close. Turrets near him fire 15% faster.\n" +
                $"  <b>Vex</b>  {K(0)} Fan of Knives · {K(1)} Molotov · {K(2)} Tumble · {K(3)} Thousand Cuts. Every 3rd knife ricochets.\n" +
                "  Keys aim at the cursor; clicking or tapping an ability button aims it at the biggest threat.\n" +
                "<color=#ffaa55>Turrets</color>: click a green ledge beside the road and pick one (1-9). A turret covers its own stretch of road and the turn above it. Upgrade (U) twice, repair (H), sell (X) for 70%. Orange road pads take walls and traps.\n" +
                "<color=#ffaa55>Demons</color>: Damned Souls stream past turrets straight for the house. Siegebreakers wreck turrets. Brutes and Hell Knights are armored: use Snipers. Imps throw fire uphill.\n" +
                "<color=#ffaa55>The Butcher</color>: his hook can drag your hero to the edge. His red ring is a slam. He calls the horde at 66% and 33%.\n" +
                "<color=#ffaa55>Between runs</color>: Supplies and Embers buy permanent Enclave upgrades. T toggles 2x speed.", small);
        }
    }
}
