// <copyright file="ChaosTrialRating.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>How dangerous a modifier is.</summary>
    public enum TrialRating
    {
        /// <summary>Use the plugin's own rating.</summary>
        Auto,

        /// <summary>Helps more than it hurts.</summary>
        Good,

        /// <summary>Usually manageable.</summary>
        Safe,

        /// <summary>Depends on the build.</summary>
        Caution,

        /// <summary>Refuse it when possible.</summary>
        Avoid,
    }

    /// <summary>The character's defences. A stat the game does not list is 0.</summary>
    internal sealed record TrialDefences
    {
        public const int DefaultMaxResistance = 75;

        public (int Value, int Max)[] Elemental { get; init; } = [(0, DefaultMaxResistance), (0, DefaultMaxResistance), (0, DefaultMaxResistance)];

        public int Chaos { get; init; }

        public int Life { get; init; }

        public int EnergyShield { get; init; }

        /// <summary>Gets a value indicating whether the character has Chaos Inoculation, which sets maximum life to 1.</summary>
        public bool IsChaosInoculated => this.Life == 1;
    }

    /// <summary>A modifier the plugin knows.</summary>
    /// <param name="Name">English name for the settings.</param>
    /// <param name="Rating">Default rating.</param>
    /// <param name="Reason">Short reason in English.</param>
    /// <param name="Description">Effect from the lowest to the highest tier, in English. The game's own text is only loaded during a trial.</param>
    internal sealed record TrialRule(string Name, TrialRating Rating, string Reason, string Description);

    /// <summary>The plugin's view of one choice.</summary>
    /// <param name="Verdict">Rating to show, or Auto when the plugin does not know the modifier.</param>
    /// <param name="Danger">Danger this choice adds to the run. Lower is better.</param>
    /// <param name="Key">Localization key of the reason.</param>
    /// <param name="Reason">Reason in English.</param>
    /// <param name="Amount">Number for the reason's placeholder.</param>
    /// <param name="Replaces">The held modifier this one replaces.</param>
    internal sealed record TrialVerdict(TrialRating Verdict, double Danger, string Key, string Reason, int Amount, TrialModifier? Replaces);

    /// <summary>Rates the offered modifiers.</summary>
    internal static class ChaosTrialRating
    {
        private const double CautionFrom = 20;
        private const double AvoidFrom = 70;

        private static readonly int[] ResistanceLoss = [15, 25, 35, 45, 55];
        private static readonly int[] MaxResistanceLoss = [0, 0, 5, 10, 15];
        private static readonly int[] DefenceLoss = [20, 35, 50, 65, 80];
        private static readonly int[] ExtraChaos = [5, 11, 17, 23, 29];
        private static readonly int[] ExtraElemental = [10, 15, 20, 25, 30];

        /// <summary>
        ///     Gets the known modifiers by family. Default ratings follow the gamertagmythras.com Trial of
        ///     Chaos guide for 1.0.1. It has no verdict for Temple Traps and Blood Mist, so those are Caution.
        /// </summary>
        public static IReadOnlyDictionary<string, TrialRule> Rules { get; } = new Dictionary<string, TrialRule>
        {
            ["MonsterBuffRareMonsterMods"] = new("Lethal Rare Monsters", TrialRating.Good, "more loot, nothing in boss rounds",
                "30% to 100% increased rare monsters. At the top tier they also get an extra modifier"),
            ["FireTurrets"] = new("Burning Turrets", TrialRating.Safe, "mild with fire resistance",
                "Fire turrets stand in the area and fire projectiles. Higher tiers add more turrets"),
            ["LightningTurrets"] = new("Shocking Turrets", TrialRating.Safe, "mild with lightning resistance",
                "Lightning turrets stand in the area and fire projectiles. Higher tiers add more turrets"),
            ["MonsterBuffElementalDamage"] = new("Prismatic Monsters", TrialRating.Safe, "mild with capped resistances",
                "Monsters deal 10% to 30% of their damage as extra damage of a random element"),
            ["MonsterBuffEnergyShield"] = new("Shielding Monsters", TrialRating.Safe, "slower kills",
                "Monsters gain 10% to 50% of their life as extra energy shield"),
            ["LightningRuneDaemon"] = new("Stormcaller Runes", TrialRating.Safe, "step off the rune",
                "Runes appear on the ground and call lightning storms if you stay in them"),
            ["BloodOrbsDaemon"] = new("Blood Globules", TrialRating.Safe, "easy to dodge",
                "Blood globules follow you and fall on you for physical damage. Tier II leaves damaging ground"),
            ["RotatingPyramidDaemon"] = new("Pyramid Beams", TrialRating.Safe, "roll through the beams",
                "Pyramids appear with four rotating lasers that inflict Corrupted Blood. Tier II rotates faster"),
            ["MonsterBuffCannotBeSlowed"] = new("Unstoppable Monsters", TrialRating.Safe, "only hurts slow and stun builds",
                "Slows are 30% to 75% weaker on monsters and their stun threshold is 30% to 75% higher"),
            ["PlayerDebuffResistances"] = new("Reduced Resistances", TrialRating.Caution, "needs spare resistances",
                "You lose 15% to 55% elemental resistances. From tier III you also lose 5% to 15% maximum resistances"),
            ["MonsterBuffChaosDamage"] = new("Chaotic Monsters", TrialRating.Caution, "needs Chaos resistance",
                "Monsters deal 5% to 29% of their damage as extra Chaos damage"),
            ["MonsterBuffPoisonAndBleed"] = new("Toxic Monsters", TrialRating.Caution, "needs good recovery",
                "Monsters have a 10% to 50% chance to make you bleed or poison you"),
            ["PlayerDebuffDefences"] = new("Damaged Defences", TrialRating.Caution, "worst for energy shield builds",
                "You have 20% to 80% less armour, evasion and energy shield"),
            ["MonsterBuffResistances"] = new("Resistant Monsters", TrialRating.Caution, "hurts elemental and Chaos damage",
                "Monsters have +10% to +50% to all resistances"),
            ["MonsterNoFlaskCharges"] = new("Drought", TrialRating.Caution, "bad if you rely on flasks",
                "Monsters give 20% to 80% fewer flask and charm charges. Tier V gives none"),
            ["PlayerDebuffAreaAndProjectileSpeed"] = new("Lessened Reach", TrialRating.Caution, "bad for area and projectile builds",
                "You have 20% to 80% less area of effect and projectile speed"),
            ["PlayerDebuffBuffsExpireFasterDebuffsExpireSlower"] = new("Time Paradox", TrialRating.Caution, "bad if you rely on buffs",
                "Your buffs expire 50% to 200% faster and debuffs on you expire 25% to 100% slower"),
            ["MonsterBuffCriticalStrikes"] = new("Deadly Monsters", TrialRating.Caution, "bad if single big hits kill you",
                "Monsters have 100% to 500% increased critical hit chance"),
            ["MonsterBuffAcceleratingSpeed"] = new("Monster Speed", TrialRating.Caution, "worst against bosses",
                "Monsters have 10% to 20% increased skill speed and movement speed"),
            ["MonsterBuffVinesOnHit"] = new("Entangling Monsters", TrialRating.Caution, "bad in melee",
                "Monster hits inflict Grasping Vines on you"),
            ["BindingChainsDaemon"] = new("Heart Tethers", TrialRating.Caution, "bad if you are slow",
                "Bloody hearts tether and slow you for 3 to 5 seconds. Breaking a tether stuns you and you take 5% to 15% more damage for a while"),
            ["OmnitectDaemon"] = new("Vaal Omnitect", TrialRating.Caution, "overlaps with boss fights",
                "An ancient Vaal machine attacks you when you are near it. Higher tiers add more attacks"),
            ["StalkingShade"] = new("Stalking Shade", TrialRating.Caution, "7 Ruin ends the run, ranged from tier 2",
                "An invulnerable shade follows you and its hits inflict Ruin. It gains more skills at higher tiers"),
            ["SpikedGround"] = new("Temple Traps", TrialRating.Caution, "no guide verdict",
                "Floor spikes deal physical damage when you step on them. Tier II has many more"),
            ["BloodFog"] = new("Blood Mist", TrialRating.Caution, "no guide verdict",
                "Blood mist covers the area, and monsters inside it are immune to damage"),
            ["PlayerDebuffRecoveryReduction"] = new("Reduced Recovery", TrialRating.Avoid, "cuts all recovery",
                "Your life, mana and energy shield recover 20% to 80% slower"),
            ["MonsterBuffEnragedBosses"] = new("Enraged Bosses", TrialRating.Avoid, "bosses are already the hardest rounds",
                "Bosses have 30% to 100% increased toughness and 10% to 30% increased damage"),
            ["PetrificationStatues"] = new("Petrification Statues", TrialRating.Avoid, "being frozen in a crowd kills",
                "Statues petrify you if you stand in their gaze for a while"),
            ["MonsterVolatileOnDeath"] = new("Volatile Fiends", TrialRating.Avoid, "fast clearing creates many at once",
                "Monsters have a 10% to 50% chance to release deadly volatiles when they die. Rare monsters leave larger ones"),
            ["ExpandingDonutsDaemon"] = new("Impending Doom", TrialRating.Avoid, "hits hard without high armour",
                "Rings grow on the ground and explode for physical damage. Tier II adds circles"),
            ["PlayerDebuffIncreasingVulnerability"] = new("Escalating Damage Taken", TrialRating.Avoid, "up to 50% more damage in long rooms",
                "In each room, damage you take rises by 1% every 2.5 seconds, up to 50%. Tier III rises every second"),
            ["PlayerDebuffRandomProjectileDirection"] = new("Random Projectiles", TrialRating.Avoid, "ruins projectile builds",
                "Your projectiles fly in random directions"),
            ["PlayerDebuffUltimatumDealNoDamageFor2SecondEvery8Seconds"] = new("Occasional Impotence", TrialRating.Avoid, "no damage for 2 of every 8 seconds",
                "You and your minions deal no damage for 2 seconds every 8 seconds"),
        };

        /// <summary>Rates every choice of an offer.</summary>
        public static TrialVerdict[] Evaluate(TrialOffer offer, TrialDefences defences, IReadOnlyDictionary<string, TrialRating> overrides)
            => offer.Choices.Select(c => Rate(c.Modifier, offer.Held, defences, overrides)).ToArray();

        /// <summary>Index of the least dangerous choice. A tie goes to the one that replaces a held modifier. -1 when a choice is not rated.</summary>
        public static int Best(TrialVerdict[] verdicts)
            => verdicts.Any(v => v.Verdict == TrialRating.Auto)
                ? -1
                : Enumerable.Range(0, verdicts.Length)
                    .OrderBy(i => verdicts[i].Danger)
                    .ThenBy(i => verdicts[i].Replaces == null)
                    .First();

        private static TrialVerdict Rate(
            TrialModifier modifier, TrialModifier[] held, TrialDefences defences, IReadOnlyDictionary<string, TrialRating> overrides)
        {
            if (!Rules.TryGetValue(modifier.Family, out var rule))
            {
                return new TrialVerdict(TrialRating.Auto, 0, "reason.unknown", "not rated", 0, null);
            }

            // A higher tier replaces the held one, so only the difference counts.
            var replaces = held.FirstOrDefault(h => h.Family == modifier.Family);
            var oldTier = replaces?.Tier ?? 0;
            var custom = overrides.GetValueOrDefault(modifier.Family);
            if (custom == TrialRating.Auto && Live(modifier, oldTier, defences) is { } live)
            {
                return new TrialVerdict(Verdict(live.Danger), live.Danger, live.Key, live.Reason, (int)Math.Round(live.Danger), replaces);
            }

            var rating = custom == TrialRating.Auto ? rule.Rating : custom;
            if (custom == TrialRating.Auto && modifier is { Family: "StalkingShade", Tier: > 1 })
            {
                rating = TrialRating.Avoid;
            }

            var danger = Points(rating, modifier.Tier) - Points(rating, oldTier);
            return new TrialVerdict(
                rating == TrialRating.Avoid ? rating : Verdict(danger), danger, "reason." + modifier.Family, rule.Reason, 0, replaces);
        }

        /// <summary>Ratings worked out from the character. Danger is the extra damage taken in percent.</summary>
        private static (double Danger, string Key, string Reason)? Live(TrialModifier modifier, int oldTier, TrialDefences defences)
        {
            switch (modifier.Family)
            {
                case "PlayerDebuffResistances":
                    return (defences.Elemental.Max(r => ResistanceDanger(r.Value, r.Max, modifier.Tier, oldTier)), "reason.live.resistances", "{0}% more elemental damage taken");

                case "MonsterBuffChaosDamage" or "MonsterBuffPoisonAndBleed" when defences.IsChaosInoculated:
                    return (0, "reason.live.inoculated", "Chaos Inoculation ignores it");

                case "MonsterBuffChaosDamage":
                    return (At(ExtraChaos, modifier.Tier, oldTier) * (100 - defences.Chaos) / 100.0, "reason.live.chaos", "hits deal {0}% more as Chaos");

                case "MonsterBuffElementalDamage":
                    var lowest = defences.Elemental.Min(r => Math.Min(r.Value, r.Max));
                    return (At(ExtraElemental, modifier.Tier, oldTier) * (100 - lowest) / 100.0, "reason.live.elemental", "hits deal up to {0}% more as elemental");

                case "PlayerDebuffDefences" when defences.EnergyShield > defences.Life:
                    var left = (100.0 - DefenceLoss[modifier.Tier - 1]) / (oldTier == 0 ? 100 : 100 - DefenceLoss[oldTier - 1]);
                    var pool = defences.Life + defences.EnergyShield;
                    var danger = 100 * ((pool / (defences.Life + (defences.EnergyShield * left))) - 1);
                    return (danger, "reason.live.shield", "lost energy shield acts like {0}% more damage taken");

                default:
                    return null;
            }
        }

        private static double ResistanceDanger(int value, int max, int tier, int oldTier)
        {
            var before = Math.Min(value, max);
            var after = Math.Min(value - At(ResistanceLoss, tier, oldTier), max - At(MaxResistanceLoss, tier, oldTier));
            return 100 * (((100.0 - after) / Math.Max(100 - before, 1)) - 1);
        }

        private static int At(int[] byTier, int tier, int oldTier) => byTier[tier - 1] - (oldTier == 0 ? 0 : byTier[oldTier - 1]);

        private static double Points(TrialRating rating, int tier)
        {
            if (tier == 0)
            {
                return 0;
            }

            var first = rating switch
            {
                TrialRating.Good => 0,
                TrialRating.Safe => 8,
                TrialRating.Caution => 30,
                _ => 80,
            };
            return first * (1 + (0.5 * (tier - 1)));
        }

        private static TrialRating Verdict(double danger)
            => danger >= AvoidFrom ? TrialRating.Avoid : danger >= CautionFrom ? TrialRating.Caution : danger > 0 ? TrialRating.Safe : TrialRating.Good;
    }
}
