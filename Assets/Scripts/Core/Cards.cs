using System.Collections.Generic;
using UnityEngine;

namespace TDFH
{
    public enum CardKind { Hero, Ability, Turret, House }

    /// <summary>One level-up upgrade. Ability cards (ability >= 0) unlock or rank up one of the hero's four abilities.</summary>
    public class CardDef
    {
        public string id, name, desc;
        public CardKind kind;
        public int max = 5;
        public int ability = -1;
        public System.Func<GameManager, bool> extra;
        public System.Action<GameManager> apply;

        public string Title(GameManager gm)
        {
            if (ability < 0) return name;
            var h = gm.Hero;
            return h.rank[ability] == 0 ? $"{h.AbilityName(ability)}" : $"{h.AbilityName(ability)} {h.rank[ability] + 1}";
        }

        public string Text(GameManager gm)
        {
            if (ability < 0) return desc;
            var h = gm.Hero;
            return h.rank[ability] == 0
                ? $"<b>UNLOCK</b> ({Hero.KeyNames[ability]}): {h.AbilityBlurb(ability)}"
                : $"Rank {h.rank[ability] + 1} of {Hero.MaxRank(ability)}: more damage, shorter cooldown.";
        }

        public string Count(GameManager gm)
        {
            if (ability >= 0) return $"{gm.Hero.rank[ability]}/{Hero.MaxRank(ability)}";
            return max >= 50 ? "" : $"{gm.TakenCount(id)}/{max}";
        }
    }

    /// <summary>Level-up upgrade cards: every hero level pauses the action for a pick of three.</summary>
    public static class Cards
    {
        public static Color KindColor(CardKind k) =>
            k == CardKind.Hero ? new Color(.35f, .85f, 1f) : k == CardKind.Ability ? new Color(1f, .8f, .25f) :
            k == CardKind.Turret ? new Color(1f, .55f, .2f) : new Color(.45f, 1f, .5f);

        public static string KindName(CardKind k) =>
            k == CardKind.Hero ? "HERO" : k == CardKind.Ability ? "ABILITY" : k == CardKind.Turret ? "TURRETS" : "HOUSE";

        static List<CardDef> pool;

        public static List<CardDef> Pool
        {
            get
            {
                if (pool != null) return pool;
                pool = new List<CardDef>
                {
                    new CardDef { id="hollow", name="Hollow Points", desc="+25% hero damage.", kind=CardKind.Hero, max=6, apply=g => { g.Hero.cardDmg += .25f; g.Hero.Recalc(); } },
                    new CardDef { id="rapid", name="Rapid Fire", desc="+20% attack speed.", kind=CardKind.Hero, max=5, apply=g => { g.Hero.cardAtkSpd += .2f; g.Hero.Recalc(); } },
                    new CardDef { id="barrel", name="Long Barrel", desc="+2.5 attack range: reach further down the hill.", kind=CardKind.Hero, max=3, apply=g => { g.Hero.cardRange += 2.5f; g.Hero.Recalc(); } },
                    new CardDef { id="doubletap", name="Double Tap", desc="Every attack also hits one more demon.", kind=CardKind.Hero, max=3, apply=g => g.Hero.multishot++ },
                    new CardDef { id="ap", name="Armor Piercing", desc="Your hero ignores 30% more armor. Brutes and the boss hate this.", kind=CardKind.Hero, max=2, apply=g => { g.Hero.cardPierce += .3f; g.Hero.Recalc(); } },
                    new CardDef { id="skin", name="Thick Skin", desc="+250 max HP and +8% armor.", kind=CardKind.Hero, max=4, apply=g => { g.Hero.cardHp += 250; g.Hero.cardArmor += .08f; g.Hero.Recalc(); g.Hero.Heal(250); } },
                    new CardDef { id="blood", name="Blood Price", desc="Your hero heals 5 HP for every demon it kills.", kind=CardKind.Hero, max=3, apply=g => g.Hero.lifesteal += 5 },
                    new CardDef { id="ab0", kind=CardKind.Ability, ability=0, apply=g => g.Hero.GainRank(0) },
                    new CardDef { id="ab1", kind=CardKind.Ability, ability=1, apply=g => g.Hero.GainRank(1) },
                    new CardDef { id="ab2", kind=CardKind.Ability, ability=2, apply=g => g.Hero.GainRank(2) },
                    new CardDef { id="ab3", kind=CardKind.Ability, ability=3, apply=g => g.Hero.GainRank(3) },
                    new CardDef { id="heavy", name="Heavy Rounds", desc="All turrets deal +25% damage.", kind=CardKind.Turret, max=5, apply=g => g.turretDmgBonus += .25f },
                    new CardDef { id="overclock", name="Overclock", desc="All turrets fire 20% faster.", kind=CardKind.Turret, max=5, apply=g => g.turretRateBonus += .2f },
                    new CardDef { id="supply", name="Supply Drop", desc="+250 Scrap right now. Build something.", kind=CardKind.Turret, max=99, apply=g => g.Scrap += 250 },
                    new CardDef { id="scavenger", name="Scavenger", desc="+35% Scrap from every kill.", kind=CardKind.Turret, max=3, apply=g => g.scrapBonus += .35f },
                    new CardDef { id="walls", name="Reinforced Walls", desc="The house gets +30% max HP and is fully repaired.", kind=CardKind.House, max=3, apply=g => { g.houseHpBonus += .3f; if (g.Core != null) { g.Core.maxHp = g.CoreHp; g.Core.hp = g.Core.maxHp; } } },
                    new CardDef { id="rooftop", name="Rooftop Guns", desc="The house's own gun deals +60% damage.", kind=CardKind.House, max=3, apply=g => g.houseGunBonus += .6f },
                    new CardDef { id="holy", name="Holy Ground", desc="Demons on the top turn of the road move 25% slower.", kind=CardKind.House, max=2, apply=g => g.holyGround++ },
                    new CardDef { id="nova", name="Shockwave", desc="Every level-up blast hits twice as hard and twice as wide.", kind=CardKind.Hero, max=2, apply=g => g.novaBonus += 1f },
                };
                return pool;
            }
        }

        public static bool Eligible(GameManager gm, CardDef c)
        {
            if (c.ability >= 0)
            {
                var h = gm.Hero;
                if (h.rank[c.ability] >= Hero.MaxRank(c.ability)) return false;
                if (c.ability == 3 && h.level < Hero.UltLevel) return false;
                return true;
            }
            if (gm.TakenCount(c.id) >= c.max) return false;
            return c.extra == null || c.extra(gm);
        }

        static readonly List<CardDef> tmp = new List<CardDef>();

        /// <summary>Deals three different cards. While the hero still has locked abilities, one of them is always on offer.</summary>
        public static void Roll(GameManager gm, List<CardDef> offer, int n = 3)
        {
            offer.Clear();
            tmp.Clear();
            foreach (var c in Pool) if (Eligible(gm, c)) tmp.Add(c);
            for (int i = tmp.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (tmp[i], tmp[j]) = (tmp[j], tmp[i]); }
            foreach (var c in tmp) if (c.ability >= 0 && gm.Hero.rank[c.ability] == 0) { offer.Add(c); break; }
            foreach (var c in tmp) { if (offer.Count >= n) break; if (!offer.Contains(c)) offer.Add(c); }
        }
    }
}
