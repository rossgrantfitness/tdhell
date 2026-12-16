using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    /// <summary>Immediate-mode HUD laid out on a virtual 1920x1080 canvas. Placeholder until real UI art exists.</summary>
    public class HUD : MonoBehaviour
    {
        const float VW = 1920;
        static float VH = 1080; // virtual height: 1080, or taller on windows narrower than 16:9
        static readonly List<Rect> uiRects = new List<Rect>();
        static float scale = 1;
        static bool fullscreenUI;

        GUIStyle label, small, big, huge, title, button, box, center;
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
            if (gm != null && !gm.paused) DamageNumbers.Tick(Time.unscaledDeltaTime * Mathf.Min(Juice.BaseScale, 1.5f));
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
            box = new GUIStyle(GUI.skin.box);
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }
        void Outline(Rect r, Color c, float t) { Fill(new Rect(r.x - t, r.y - t, r.width + 2 * t, t), c); Fill(new Rect(r.x - t, r.yMax, r.width + 2 * t, t), c); Fill(new Rect(r.x - t, r.y, t, r.height), c); Fill(new Rect(r.xMax, r.y, t, r.height), c); }
        void PanelRect(Rect r) { Fill(r, Panel); Fill(new Rect(r.x, r.y, r.width, 2), new Color(Ember.r, Ember.g, Ember.b, .5f)); uiRects.Add(r); }
        void Bar(Rect r, float f, Color c) { Fill(r, new Color(0, 0, 0, .7f)); Fill(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(f), r.height - 2), c); }
        bool Btn(Rect r, string text, bool enabled = true)
        {
            var o = GUI.enabled; GUI.enabled = enabled;
            bool b = GUI.Button(r, text, button);
            GUI.enabled = o;
            return b;
        }
        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        void OnGUI()
        {
            var gm = GameManager.I;
            if (gm == null) return;
            Styles();
            // Fit a 1920x1080 virtual canvas inside the window (narrow browser windows scale by width instead).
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
            if (gm.buildMode) BuildPanel(gm);
            if (gm.shopOpen) Shop(gm, vw);
            if (gm.Hero != null && gm.Hero.attackMovePending) GUI.Label(new Rect(vw / 2 - 200, VH - 260, 400, 30), "<color=#ff6644>ATTACK-MOVE: left-click a spot</color>", center);

            if (gm.announceT > 0 && gm.InMatch)
            {
                var c = huge.normal.textColor; huge.normal.textColor = new Color(1f, .7f, .3f, Mathf.Clamp01(gm.announceT * 2));
                GUI.Label(new Rect(0, 150, vw, 90), gm.announce, huge);
                huge.normal.textColor = c;
            }
            if (gm.Hero != null && gm.Hero.Dead && gm.InMatch)
                GUI.Label(new Rect(0, 400, vw, 60), $"<color=#ff5544>Respawning in {gm.Hero.respawnT:0.0}s</color>", huge);

            if (gm.phase == Phase.Victory || gm.phase == Phase.Defeat) Debrief(gm, vw);
            if (gm.paused) Pause(gm, vw);
            if (gm.showHelp) Help(vw);
            if (gm.showFps) GUI.Label(new Rect(vw - 330, 70, 320, 30), $"<b>{fpsSmooth:0} FPS</b>  ·  {Enemy.All.Count} demons  <size=14>(F3)</size>", label);
        }

        // ---------- in-world health bars ----------
        void WorldBars(GameManager gm)
        {
            var cam = Camera.main;
            if (cam == null) return;
            void Draw(Unit u, Color c, float w)
            {
                var sp = cam.WorldToScreenPoint(u.Pos + Vector3.up * u.barHeight);
                if (sp.z < 0) return;
                float x = sp.x / scale, y = (Screen.height - sp.y) / scale;
                if (x < -50 || y < -50 || x > Screen.width / scale + 50 || y > VH + 50) return;
                Bar(new Rect(x - w / 2, y, w, 6), u.hp / u.maxHp, c);
            }
            foreach (var e in Enemy.All)
            {
                if (e.def.boss) continue; // has its own big bar at the top
                if (e.def.hp < 40) continue; // swarm fodder dies in a hit or two; bars would just be noise
                if (e.hp < e.maxHp || e.def.elite) Draw(e, e.def.elite ? new Color(1f, .5f, 0f) : new Color(.85f, .15f, .1f), e.def.elite ? 90 : Mathf.Clamp(e.maxHp / 8f, 26, 60));
            }
            foreach (var u in Unit.Players)
            {
                if (!u.Alive) continue;
                if (u is Hero) Draw(u, new Color(.3f, .95f, .4f), 70);
                else if (u.hp < u.maxHp || u is Building b && (b.isCore || b.def.kind == BuildKind.LaneTower)) Draw(u, new Color(.3f, .7f, 1f), u is Building bb && bb.isCore ? 140 : u is Squad ? 26 : 50);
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
        void TopBar(GameManager gm, float vw)
        {
            var r = new Rect(vw / 2 - 520, 0, 1040, 64);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 20, 14, 200, 36), $"<color=#{Hex(new Color(.85f, .8f, .55f))}>SCRAP</color> <b>{gm.Scrap}</b>", label);
            GUI.Label(new Rect(r.x + 200, 14, 200, 36), $"<color=#ffd040>GOLD</color> <b>{gm.Gold}</b>", label);

            string phase = gm.phase == Phase.Prep ? (gm.wave == 0 ? "PREP" : "BREAK") : gm.phase == Phase.Defense ? (gm.wave == gm.TotalWaves ? "<color=#ff4422>HELLSTORM</color>" : "DEFENSE") : gm.phase.ToString().ToUpper();
            string wave = $"WAVE {Mathf.Max(gm.wave, 0)}/{gm.TotalWaves}";
            GUI.Label(new Rect(r.x + 390, 8, 260, 30), $"<b>{phase}</b>  {wave}", center);
            if (gm.phase == Phase.Prep)
                GUI.Label(new Rect(r.x + 390, 34, 260, 26), $"<color=#ffaa55>{gm.timer:0}s</color>  <size=15>(SPACE / Select: start now)</size>", center);
            else if (gm.phase == Phase.Defense)
                GUI.Label(new Rect(r.x + 390, 34, 260, 26), $"<size=17>Demons: {Enemy.All.Count}</size>", center);

            GUI.Label(new Rect(r.x + 680, 8, 120, 30), "CORE", label);
            if (gm.Core != null) Bar(new Rect(r.x + 750, 16, 270, 18), gm.Core.hp / gm.Core.maxHp, new Color(.35f, .75f, 1f));
            GUI.Label(new Rect(r.x + 680, 36, 340, 26), $"<size=15>{gm.modifier.name}  ·  F1 help  ·  P shop  ·  B build</size>", label);
        }

        // ---------- boss ----------
        void BossBar(GameManager gm, float vw)
        {
            var b = gm.Boss;
            if (b == null || !b.Alive) return;
            var r = new Rect(vw / 2 - 420, 74, 840, 46);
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
            var r = new Rect(vw / 2 - 380, VH - 170, 760, 170);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 16, r.y + 8, 300, 34), $"<b>{h.DisplayName.ToUpper()}</b>  <color=#{Hex(Ember)}>Lv {h.level}</color>{(h.ascended ? " <color=#ffe070>ASCENDED</color>" : "")}{(h.Stunned ? " <color=#ff5040>STUNNED</color>" : "")}", big);
            GUI.Label(new Rect(r.x + 16, r.y + 44, 340, 26), $"<size=17>{h.StatusLine}</size>", label);
            Bar(new Rect(r.x + 16, r.y + 76, 330, 20), h.hp / h.maxHp, new Color(.3f, .9f, .35f));
            GUI.Label(new Rect(r.x + 20, r.y + 73, 330, 26), $"<size=15><color=#0b1a0b><b>{h.hp:0} / {h.maxHp:0}</b></color></size>", label);
            Bar(new Rect(r.x + 16, r.y + 102, 330, 10), h.level >= 100 ? 1 : h.xp / h.XpToNext, new Color(.5f, .8f, 1f));
            // items
            for (int i = 0; i < 6; i++)
            {
                var ir = new Rect(r.x + 16 + i * 55, r.y + 120, 50, 40);
                Fill(ir, new Color(.15f, .13f, .12f));
                if (i < h.items.Count) GUI.Label(ir, $"<size=12>{h.items[i].name}</size>", new GUIStyle(small) { fontSize = 12, alignment = TextAnchor.MiddleCenter });
            }
            // abilities
            var keys = Hero.KeyNames;
            for (int i = 0; i < 4; i++)
            {
                var ar = new Rect(r.x + 370 + i * 96, r.y + 14, 88, 140);
                bool locked = i == 3 && h.rank[3] == 0;
                Fill(ar, locked ? new Color(.1f, .1f, .1f) : new Color(.2f, .15f, .12f));
                if (h.cd[i] > 0)
                {
                    float f = Mathf.Clamp01(h.cd[i] / (h.CdMax[i] * h.CdMult));
                    Fill(new Rect(ar.x, ar.y + ar.height * (1 - f), ar.width, ar.height * f), new Color(0, 0, 0, .6f));
                }
                GUI.Label(new Rect(ar.x + 6, ar.y + 2, 80, 34), $"<b>{keys[i]}</b>", big);
                GUI.Label(new Rect(ar.x + 4, ar.y + 40, 82, 60), $"<size=15>{h.AbilityName(i)}</size>", new GUIStyle(small) { fontSize = 15, alignment = TextAnchor.UpperCenter });
                GUI.Label(new Rect(ar.x + 4, ar.y + 100, 82, 22), locked ? "<size=13>Lv 25</size>" : $"<size=14>Rank {h.rank[i]}</size>", center);
                if (h.cd[i] > 0) GUI.Label(new Rect(ar.x, ar.y + 116, 88, 22), $"<color=#ffaa55>{h.cd[i]:0.0}</color>", center);
            }
        }

        // ---------- build ----------
        void BuildPanel(GameManager gm)
        {
            var r = new Rect(10, VH - 470, 470, 460);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 14, r.y + 8, 440, 34), "<b>BUILD</b>  <size=16>(B / Esc to close)</size>", big);
            var pad = gm.selectedPad;
            if (pad == null)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 52, 440, 200), "Left-click a build pad.\n\n<color=#c9a060>Side pads</color>: turrets & support.\n<color=#c06030>Road pads</color>: walls & traps.\n\nGamepad: the pad nearest your hero is selected. D-pad < > picks, A builds.", small);
                return;
            }
            if (pad.Empty)
            {
                GUI.Label(new Rect(r.x + 14, r.y + 44, 440, 26), pad.lanePad ? "<color=#e08050>ROAD PAD</color>: walls & traps" : "<color=#d0c080>SIDE PAD</color>: turrets & support", small);
                float y = r.y + 74;
                for (int i = 0; i < gm.Buildables.Count; i++)
                {
                    var d = gm.Buildables[i];
                    var why = gm.CanBuild(pad, d);
                    bool fits = d.lanePad == pad.lanePad;
                    if (!fits) continue;
                    bool sel = Inp.Pad != null && gm.padChoice == i;
                    string txt = $"<b>{i + 1}</b>  {d.name}  <color=#d8c890>{d.cost}</color>\n<size=14>{d.desc}</size>";
                    if (Btn(new Rect(r.x + 14, y, 440, 60), (sel ? "> " : "") + txt, why == null)) gm.TryBuild(pad, d);
                    y += 64;
                }
            }
            else
            {
                var b = pad.building;
                GUI.Label(new Rect(r.x + 14, r.y + 50, 440, 30), $"<b>{b.def.name}</b>  Tier {b.tier + 1}/3", label);
                GUI.Label(new Rect(r.x + 14, r.y + 82, 440, 80), $"HP {b.hp:0}/{b.maxHp:0}\n" + (b.Shoots ? $"Damage {b.Damage:0} · Range {b.Range:0.0}" : b.def.desc), small);
                if (b.CanUpgrade && Btn(new Rect(r.x + 14, r.y + 170, 440, 56), $"<b>U</b>  Upgrade  <color=#d8c890>{b.UpgradeCost}</color>", gm.Scrap >= b.UpgradeCost)) gm.TryUpgrade(b);
                if (!pad.fixedPad && Btn(new Rect(r.x + 14, r.y + 234, 440, 56), $"<b>X</b>  Sell  <color=#d8c890>+{b.SellValue}</color>")) gm.TrySell(b);
                if (pad.fixedPad) GUI.Label(new Rect(r.x + 14, r.y + 240, 440, 40), "<size=15>Lane towers can be upgraded but not moved.</size>", small);
            }
        }

        // ---------- shop ----------
        void Shop(GameManager gm, float vw)
        {
            var h = gm.Hero;
            var r = new Rect(vw - 500, 80, 490, 820);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 14, r.y + 8, 460, 34), $"<b>SHOP</b>   <color=#ffd040>{gm.Gold} Gold</color>   <size=16>{h.items.Count}/6 slots</size>", big);
            float y = r.y + 54;
            for (int i = 0; i < gm.Cfg.items.Count; i++)
            {
                var it = gm.Cfg.items[i];
                bool sel = Inp.Pad != null && gm.shopIndex == i;
                if (Btn(new Rect(r.x + 14, y, 460, 64), $"{(sel ? "> " : "")}<b>{it.name}</b>  <color=#ffd040>{it.cost}</color>\n<size=14>{it.desc}</size>", h.CanBuy(it))) h.Buy(it);
                y += 68;
            }
        }

        // ---------- briefing / enclave ----------
        void Briefing(GameManager gm, float vw)
        {
            fullscreenUI = true;
            Fill(new Rect(0, 0, vw, VH), new Color(0.03f, 0.02f, 0.02f, 0.66f));
            GUI.Label(new Rect(80, 40, 1700, 110), "<color=#ff7a2a>TOWER DEFENSE FORCE</color><color=#d02010>: HELL</color>", title);
            GUI.Label(new Rect(84, 150, 1000, 60), "<i>Ashford, one year after the sky opened.</i>", label);

            var m = new Rect(80, 230, 820, 520);
            PanelRect(m);
            GUI.Label(new Rect(m.x + 20, m.y + 10, 780, 30), "<b>MISSION</b>", label);
            for (int i = 0; i < 2; i++)
            {
                bool sel = gm.mission == i, open = gm.MissionUnlocked(i);
                string txt = open ? (sel ? $"<b>{GameManager.MissionNames[i]}</b>" : GameManager.MissionNames[i])
                                  : $"<size=15>LOCKED: reach wave {GameManager.BossUnlockWave} in 1-1</size>";
                var br = new Rect(m.x + 20 + i * 395, m.y + 42, 385, 52);
                if (sel) Outline(br, Ember, 3);
                if (Btn(br, $"<size=17>{txt}</size>", open)) gm.SelectMission(i);
            }
            GUI.Label(new Rect(m.x + 20, m.y + 104, 780, 30), "<b>HERO</b>", label);
            string[] heroes = { "GUNNY  <size=14>Gunner / builder</size>", "VEX  <size=14>Thrower / skirmisher</size>" };
            for (int i = 0; i < 2; i++)
            {
                bool sel = gm.Meta.selectedHero == i;
                var br = new Rect(m.x + 20 + i * 395, m.y + 136, 385, 52);
                if (sel) Outline(br, Ember, 3);
                if (Btn(br, sel ? $"<b>{heroes[i]}</b>" : heroes[i])) gm.SelectHero(i);
            }
            string brief = gm.mission == 1
                ? "The thing with the meat hook has crawled out of the subway, and it is coming for the Enclave.\n" +
                  $"<color=#ffaa55>OBJECTIVE</color>  Survive {gm.TotalWaves} waves. <color=#ff4422>The Butcher</color> arrives with the last. Kill him.\n" +
                  "<color=#ffaa55>INTEL</color>  A red line means the hook is coming: step aside. He slams anything close, calls the horde at 66% and 33% health, and enrages below 40%.\n"
                : "Two hell gates have torn open on the North and South roads. The demons will march on the Enclave Core.\n" +
                  $"<color=#ffaa55>OBJECTIVE</color>  The Core must survive {gm.TotalWaves} waves. The last wave is the <color=#ff4422>Hellstorm</color>.\n";
            GUI.Label(new Rect(m.x + 20, m.y + 200, 780, 310),
                brief +
                $"<color=#ffaa55>HERO</color>  {gm.Hero.DisplayName}: {gm.Hero.Tagline}\n" +
                $"<color=#ffaa55>THREAT</color>  {gm.modifier.name}: {gm.modifier.desc}\n\n" +
                "Spend <b>Scrap</b> on defenses (B) and <b>Gold</b> on gear (P). Survivor squads march out every 30 seconds. " +
                "Your hero levels 1->100 during the mission. Win or lose, you keep Supplies and Embers for the Enclave.", small);

            var e = new Rect(940, 230, 900, 520);
            PanelRect(e);
            GUI.Label(new Rect(e.x + 20, e.y + 14, 860, 40), $"<b>THE ENCLAVE</b>   <color=#d8c890>{gm.Meta.supplies} Supplies</color>   <color=#ff8040>{gm.Meta.embers} Embers</color>", big);
            GUI.Label(new Rect(e.x + 20, e.y + 54, 860, 26), $"<size=16>Runs {gm.Meta.runs} · Wins {gm.Meta.wins} · Best wave {gm.Meta.bestWave} · Best level {gm.Meta.bestLevel} · Butchers slain {gm.Meta.bossKills}</size>", label);
            var ups = gm.Meta.Upgrades();
            for (int i = 0; i < ups.Length; i++)
            {
                var u = ups[i];
                bool maxed = u.level >= u.max;
                bool afford = u.embersCurrency ? gm.Meta.embers >= u.cost : gm.Meta.supplies >= u.cost;
                string cost = maxed ? "MAX" : $"{u.cost} {(u.embersCurrency ? "Embers" : "Supplies")}";
                if (Btn(new Rect(e.x + 20, e.y + 90 + i * 66, 860, 60), $"<b>{u.name}</b> {u.level}/{u.max}  —  {u.desc}   <color=#d8c890>{cost}</color>", !maxed && afford))
                {
                    if (gm.Meta.TryBuy(i)) { Sfx.Play(Sfx.I.build, .6f); gm.Restart(); }
                }
            }
            int unlocked = Mathf.Min(MetaSave.RadioLogs.Length, 2 + gm.Meta.TotalUpgrades + gm.Meta.wins);
            GUI.Label(new Rect(e.x + 20, e.y + 430, 860, 80), $"<color=#88aacc>RADIO LOG {unlocked}/{MetaSave.RadioLogs.Length}</color>  <size=15>{MetaSave.RadioLogs[unlocked - 1]}</size>", small);

            if (Btn(new Rect(vw / 2 - 200, 790, 400, 80), "<size=34><b>DEPLOY</b></size>\n<size=15>Enter / Start</size>")) gm.Deploy();
            var cr = new Rect(vw / 2 + 230, 800, 360, 60);
            Outline(cr, new Color(.4f, .8f, 1f), 2);
            if (Btn(cr, $"<b>CONTROLS:</b> {gm.ControlsName}\n<size=14>click to switch</size>")) gm.ToggleControls();
            GUI.Label(new Rect(80, 900, vw - 160, 140), "<size=17>" + ControlsLine(gm) + "\nGamepad: L-stick move · RT attack · X Y B RB abilities · D-pad Up build · <> choose · A place · Start shop · R-stick camera · Select start wave</size>", small);
        }

        static string ControlsLine(GameManager gm) => gm.Meta.controlScheme == 1
            ? "WASD move · aim with the mouse (auto-fires at the demon nearest the cursor) · LMB focus a target · Q E F R abilities · B build · 1-9 place · U upgrade · X sell · P shop · Tab map · Scroll zoom · MMB rotate · Space start wave · Esc pause · F1 help"
            : "RMB move / attack · A + LMB attack-move · Q W E R abilities · B build · 1-9 place · U upgrade · X sell · P shop · Tab map · Scroll zoom · MMB rotate · Space start wave · Esc pause · F1 help";

        void Debrief(GameManager gm, float vw)
        {
            fullscreenUI = true;
            bool won = gm.phase == Phase.Victory;
            Fill(new Rect(0, 0, vw, VH), new Color(0, 0, 0, 0.6f));
            var r = new Rect(vw / 2 - 450, 220, 900, 600);
            PanelRect(r);
            string head = won ? (gm.mission == 1 ? "THE BUTCHER IS DEAD" : "THE LINE HOLDS") : "THE ENCLAVE HAS FALLEN";
            GUI.Label(new Rect(r.x, r.y + 30, r.width, 90), won ? $"<size=56><color=#ffd060>{head}</color></size>" : $"<size=50><color=#ff3a20>{head}</color></size>", huge);
            int waves = won ? gm.wave : Mathf.Max(0, gm.wave - 1);
            string bossLine = gm.mission == 1 ? (gm.bossSlain ? "\n<color=#ffd060>The Butcher was slain.</color>" : gm.Boss != null ? $"\nThe Butcher had {gm.Boss.hp / gm.Boss.maxHp * 100:0}% health left." : "") : "";
            GUI.Label(new Rect(r.x + 80, r.y + 150, 740, 330),
                $"Waves held: <b>{waves}/{gm.TotalWaves}</b>\nDemons killed: <b>{gm.kills}</b>   (elites {gm.eliteKills})\n{gm.Hero.DisplayName} reached level <b>{gm.Hero.level}</b>\nTime: {Mathf.FloorToInt(gm.matchTime / 60)}:{Mathf.FloorToInt(gm.matchTime % 60):00}{bossLine}\n\n" +
                $"<color=#d8c890>+{gm.rewardSupplies} Supplies</color>{(won ? "" : "  (halved on a loss)")}\n<color=#ff8040>+{gm.rewardEmbers} Embers</color>\n\n<size=18>Spend them in the Enclave to come back stronger.</size>", label);
            if (Btn(new Rect(r.x + 250, r.y + 500, 400, 70), "<size=26><b>RETURN TO ENCLAVE</b></size>\n<size=14>Enter / A</size>")) gm.Restart();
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
            if (Btn(new Rect(r.x + 40, r.y + 250, 360, 60), "<b>Abandon mission</b> (back to Enclave)")) gm.Restart();
            if (Application.platform != RuntimePlatform.WebGLPlayer && Btn(new Rect(r.x + 40, r.y + 320, 360, 60), "<b>Quit game</b>")) Application.Quit();
        }

        static string K(int i) => Hero.KeyNames[i];

        void Help(float vw)
        {
            var r = new Rect(vw / 2 - 450, 120, 900, 760);
            PanelRect(r);
            GUI.Label(new Rect(r.x + 24, r.y + 16, 850, 40), "<b>HOW TO HOLD THE LINE</b>  <size=16>(F1 to close)</size>", big);
            GUI.Label(new Rect(r.x + 24, r.y + 70, 850, 680),
                "<color=#ffaa55>Goal</color>: keep the Enclave Core (left) alive. Demons pour out of the two hell gates (right) along the roads.\n\n" +
                (GameManager.I != null && GameManager.I.Meta.controlScheme == 1
                    ? "<color=#ffaa55>Your hero</color> (WASD scheme): WASD to move, the hero fires on the move at the demon nearest your cursor. Left-click a demon to focus it. Abilities on Q E F R (aimed at the cursor). Ultimates unlock at level 25. Switch schemes in the pause menu.\n"
                    : "<color=#ffaa55>Your hero</color>: right-click to move, right-click a demon to attack it. Press A then left-click to attack-move. Heroes auto-attack when standing still. Ultimates (R) unlock at level 25. Prefer WASD? Switch in the pause menu.\n") +
                $"  <b>Gunny</b>  {K(0)} Weapon Swap (Shotgun / Rifle / LMG) · {K(1)} Field Turret · {K(2)} Frag Out · {K(3)} Danger Close. Turrets near him fire 15% faster.\n" +
                $"  <b>Vex</b>  {K(0)} Fan of Knives · {K(1)} Molotov (burning ground) · {K(2)} Tumble (dash, next knife empowered) · {K(3)} Thousand Cuts. Every 3rd knife ricochets.\n" +
                "<color=#ffaa55>The Butcher</color>: a red line is his hook: sidestep it. Don't stand next to him when the red ring appears.\n\n" +
                "<color=#ffaa55>Building</color>: click a pad, then pick with 1-9. Side pads take turrets, road pads take walls and traps.\n" +
                "  Walls stop the horde. Siegebreakers wreck them. Hellhounds sprint past everything but walls.\n" +
                "  Brutes shrug off light guns: use Sniper Perches. Mortars and flamers melt crowds.\n" +
                "  Upgrade (U) twice per building, sell (X) for 70%.\n\n" +
                "<color=#ffaa55>Gold</color> comes from kills (+50% if your hero lands the kill). Buy items in the shop (P), 6 slots.\n" +
                "<color=#ffaa55>Hell Knights</color> lead waves and buff demons around them. Focus them down.\n" +
                "<color=#ffaa55>Between runs</color>: Supplies and Embers buy permanent Enclave upgrades.", small);
        }
    }
}
