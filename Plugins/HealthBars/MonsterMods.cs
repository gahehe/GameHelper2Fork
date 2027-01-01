// <copyright file="MonsterMods.cs" company="PlaceholderCompany">
// Copyright (c) PlaceholderCompany. All rights reserved.
// </copyright>

namespace HealthBars
{
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>A named modifier of rare and unique monsters.</summary>
    /// <param name="Name">Name as the game shows it, in English.</param>
    /// <param name="IsDefault">Whether the plugin warns about it unless the user turns it off.</param>
    /// <param name="Description">Effect from the game's keyword and buff texts or poe2db. Empty when the name says it all or neither explains it.</param>
    internal sealed record MonsterMod(string Name, bool IsDefault, string Description);

    /// <summary>
    ///     Named monster modifiers from the game's ArchnemesisMods, KeywordPopups and BuffDefinitions tables (1.0.1).
    ///     A family is the Mods.dat row id without its variant number.
    /// </summary>
    internal static class MonsterMods
    {
        private static readonly Dictionary<string, string?> FamilyById = [];

        /// <summary>Gets the modifiers by family, sorted by name.</summary>
        public static IReadOnlyDictionary<string, MonsterMod> All { get; } = new Dictionary<string, MonsterMod>
        {
            ["MonsterIncreasedAccuracy"] = new("Accurate", false, "Monster has 200% increased Accuracy Rating."),
            ["MonsterAdditionalProjectiles"] = new("Additional Projectiles", false, "Monster fires 4 additional Projectiles."),
            ["MonsterFreezeDamageIncrease"] = new("All Damage Chills", false, ""),
            ["MonsterIgniteChanceIncrease"] = new("All Damage Ignites", false, ""),
            ["MonsterImpaleChance"] = new("All Damage Impales", false, ""),
            ["MonsterShockChanceIncrease"] = new("All Damage Shocks", false, ""),
            ["MonsterAlwaysBleed"] = new("Always Bleeds", false, ""),
            ["MonsterAlwaysPoison"] = new("Always Poisons", false, ""),
            ["MonsterAbyssLightlessFaction"] = new("Amanamu's Void", true, "Damage can only be dealt to targets inside the Void."),
            ["MonsterExtraArmour"] = new("Armoured", false, "Monster gains extra Armour based off of their Strength."),
            ["MonsterAvariceGrasp"] = new("Avarice's Grasp", false, ""),
            ["MonsterBlindingAura"] = new("Blinding Aura", false, "Aura: blinds you near the monster."),
            ["MonsterVampireSpinningScythes"] = new("Blood Harvest", false, ""),
            ["MonsterSpecialBloodbound"] = new("Bloodbound to Romira", false, "15% more attack and cast speed, 30% more hit damage against low life enemies and 20% of spell damage leeched as life."),
            ["MonsterBombardier"] = new("Bombardier", false, "Periodically fires barrages of fire projectiles."),
            ["MonsterBoneArmour"] = new("Bone Armour", true, "Takes no hit damage until the armour is broken. Each hit removes a stack."),
            ["MonsterBrambleVolatiles"] = new("Bramble Volatiles", false, ""),
            ["MonsterArmourPenetration"] = new("Breaks Armour", false, "Monster Breaks Armour equal to 1000% of Physical Damage dealt."),
            ["MonsterAbyssPustuleGround"] = new("Bubonic Trail", false, ""),
            ["MonsterBurningGroundOnDeathMinion"] = new("Burning Ground on Death", false, ""),
            ["MonsterChaosResistance"] = new("Chaos Resistant", false, "Monster has +50% to Chaos Resistance."),
            ["MonsterChilledGroundOnDeathMinion"] = new("Chilled Ground on Death", false, ""),
            ["MonsterMinionFrostBeacons"] = new("Cold Explosion on Death", false, ""),
            ["MonsterColdResistance"] = new("Cold Resistant", false, "Monster has +50% to Cold Resistance and +10% to Maximum Cold Resistance."),
            ["MonsterVampireHypnoticGaze"] = new("Compulsive Glare", true, "Its gaze gives you 90% reduced damage and 25% reduced action speed."),
            ["MonsterElementalWaller"] = new("Conjures Elemental Hazards", false, ""),
            ["MonsterFlamewaller"] = new("Conjures Flamewalls", false, "Monster creates circular walls of Fire that deal damage to enemies standing in them."),
            ["MonsterGlacialPrison"] = new("Conjures Ice Prisons", true, "Monster creates circular walls of Ice around enemies."),
            ["MonsterLightningStorms"] = new("Conjures Lightning Storms", false, ""),
            ["MonsterIvoryLegionImmunityAura"] = new("Covered in Ivory", true, "Aura: whoever is covered in ivory cannot be damaged."),
            ["MonsterModReducedCritMulti"] = new("Crit Resistant", false, "Hits against this monster have 80% reduced critical damage bonus."),
            ["MonsterAbyssalCrystalMineWall"] = new("Crystalline Barrier", false, ""),
            ["MonsterMinionsTakeLifeInstead"] = new("Damage Taken From Minions First", false, "50% of the damage it takes is taken from its pack minions instead."),
            ["MonsterDarkWings"] = new("Dark Wings", false, ""),
            ["MonsterSmokeSplit"] = new("Echoes", false, ""),
            ["MonsterResistanceAura"] = new("Elemental Resistance Aura", false, "Monster creates an Aura that grants +35% to all Elemental Resistances to Allies within 5 metres."),
            ["MonsterMinionStrongerMinions"] = new("Empowered", false, "Monster has 25% increased Damage and 50% increased Life"),
            ["MonsterEnergyShieldAura"] = new("Energy Shield Aura", false, "Monster creates an Aura that grants 20% of Maximum life as added Energy Shield to Allies within 5 metres."),
            ["MonsterAbyssSoulcano"] = new("Eruption of Souls", false, ""),
            ["MonsterExtraEvasion"] = new("Evasive", false, "Monster gains extra Evasion based off of their Dexterity."),
            ["MonsterVampireCorpseRevenge"] = new("Every Last Drop", true, "Extracts the remaining lifeforce of nearby corpses and launches it at you."),
            ["MonsterCorpseExploder"] = new("Explodes Nearby Corpses", false, ""),
            ["MonsterDamageGainedAsChaos"] = new("Extra Chaos Damage", false, "Monster Gains 40% of damage as extra Chaos damage."),
            ["MonsterDamageGainedAsCold"] = new("Extra Cold Damage", false, "Monster Gains 40% of damage as extra Cold damage."),
            ["MonsterCriticalStrikeChance"] = new("Extra Crits", false, "Monster has 300% increased chance to Critically Hit."),
            ["MonsterExtraEnergyShield"] = new("Extra Energy Shield", false, "Monster gains 25% of Maximum life as added Energy Shield."),
            ["MonsterDamageGainedAsFire"] = new("Extra Fire Damage", false, "Monster Gains 40% of damage as extra Fire damage."),
            ["MonsterDamageGainedAsLightning"] = new("Extra Lightning Damage", false, "Monster Gains 40% of damage as extra Lightning damage."),
            ["MonsterPhysicalDamageAura"] = new("Extra Physical Damage Aura", false, "Monster creates an Aura that grants 40% increased Physical Damage to Allies within 5 metres."),
            ["MonsterMinionFlameBeacons"] = new("Fire Explosion on Death", false, ""),
            ["MonsterFireResistance"] = new("Fire Resistant", false, "Monster has +50% to Fire Resistance and +10% to Maximum Fire Resistance."),
            ["MonsterVampireCorruptedBloodAura"] = new("Forced Transfusion", false, "Aura: inflicts Corrupted Blood on you."),
            ["MonsterIncreasedSpeedAura"] = new("Haste Aura", false, "Monster creates an Aura that grants 20% increased Attack and Cast speed and 10% increased Movement speed to Allies within 5 metres."),
            ["MonsterIncreasedSpeed"] = new("Hasted", false, "Monster has 30% increased Attack, Cast and Movement speed."),
            ["MonsterHealingNova"] = new("Heals Allies and Suppresses Foe Recovery", true, "Monster releases a nova that reduces Enemy Life and Energy Shield Recovery Rate by 60% and causes Allies to Regenerate 5.5% of Maximum Life per second for 4 seconds within 5 metres every 8 seconds."),
            ["MonsterHinderAura"] = new("Hinder Aura", false, "Monster creates an Aura that Hinders enemies within 3.6 metres."),
            ["MonsterVampireBatWalker"] = new("I am the Night", false, ""),
            ["MonsterAreaOfEffect"] = new("Increased Area of Effect", false, "Monster has 100% Increased Area of Effect."),
            ["MonsterImmuneAuraMinion"] = new("Increased Life", false, "Monster has 50% increased Life."),
            ["MonsterImmuneToStun"] = new("Increased Stun Threshold", false, "Monster cannot be Stunned."),
            ["MonsterInfestation"] = new("Infestation", false, ""),
            ["MonsterAbyssApparitionBeamcaster"] = new("Kulemak's Desecration", false, "Its beam deals physical damage over time."),
            ["MonsterAbyssLastGasp"] = new("Kurgal's Last Gasp", false, "Revives a monster, empowered for a while."),
            ["MonsterAbyssLeechAura"] = new("Lifestealer Aura", false, ""),
            ["MonsterMinionLightningBeacons"] = new("Lightning Explosion on Death", false, ""),
            ["MonsterLightningMirage"] = new("Lightning Mirage When Hit", true, "Monster creates a Mirage when Hit that moves towards enemies and explodes when it gets close enough, dealing Lightning Damage."),
            ["MonsterLightningResistance"] = new("Lightning Resistant", false, "Monster has +50% to Lightning Resistance and +10% to Maximum Lightning Resistance."),
            ["MonsterAbyssFactionRunes"] = new("Lithomantic Runes", false, ""),
            ["MonsterMagmaBarrier"] = new("Magma Barrier", true, "Monster creates a 90% damage absorption barrier that explodes after taking a certain amount of damage, dealing Fire Damage."),
            ["MonsterAbyssMeteor"] = new("Meteoric Demise", false, ""),
            ["MonsterFrostBeacons"] = new("Periodic Cold Explosions", false, ""),
            ["MonsterPrismaticBeacons"] = new("Periodic Elemental Explosions", false, ""),
            ["MonsterFlameBeacons"] = new("Periodic Fire Explosions", false, ""),
            ["MonsterImmuneAura"] = new("Periodic Invulnerability Aura", true, "Monster releases a nova that makes Allies invulnerable for 5 seconds while the monster is alive within 5 metres every 12 seconds."),
            ["MonsterLightningBeacons"] = new("Periodic Lightning Explosions", false, ""),
            ["MonsterPeriodicEnrage"] = new("Periodically Enrages", true, "Monster periodically Enrages; gaining 30% increased Damage, 25% increased Skill and Movement Speed and 33% less damage taken for 5 seconds every 10 seconds."),
            ["MonsterBurningGroundOnDeath"] = new("Periodically unleashes Fire", false, ""),
            ["MonsterChilledGroundOnDeath"] = new("Periodically unleashes Ice", false, ""),
            ["MonsterShockedGroundOnDeath"] = new("Periodically unleashes Lightning", false, ""),
            ["MonsterStrongerMinions"] = new("Powerful Minions", false, "Monster's Pack Minions have 25% increased Damage and 50% increased Life."),
            ["MonsterPreventRecoveryAura"] = new("Prevents Recovery Above 50%", true, "Monster creates an Aura that Debuffs enemies within 4.2 metres, causing their Life and Energy Shield to not be able to recover past 50%."),
            ["MonsterProximalTangibility"] = new("Proximal Tangibility", true, "Monster cannot be damaged by enemies any further than 3 metres from them."),
            ["MonsterBloodPustules"] = new("Pustules of Blood", false, ""),
            ["MonsterVampireEnragedLeech"] = new("Quenchless Thirst", false, "Leeches life from all damage it deals."),
            ["MonsterVampireBloodMoon"] = new("Red Tides", false, ""),
            ["MonsterLifeRegenerationRatePercentage"] = new("Regenerates Life", false, "Monster Regenerates 2% of Maximum Life per second."),
            ["MonsterDivineRelic"] = new("Resonating Relic", false, ""),
            ["MonsterVampireRevengeance"] = new("Revengeance", false, ""),
            ["MonsterRevivesMinions"] = new("Reviving Minions", false, "Monster periodically revives Pack Minions."),
            ["MonsterVampireBloodFusillade"] = new("Sanguine Storm", false, ""),
            ["MonsterAbyssShadeWalker"] = new("Shade Walker", false, ""),
            ["MonsterJadeShards"] = new("Shards of Jade", false, ""),
            ["MonsterShockedGroundOnDeathMinion"] = new("Shocked Ground on Death", false, ""),
            ["MonsterShroudWalker"] = new("Shroud Walker", false, "Monster periodically teleports to an enemy they can see, creating a Smoke Cloud where they leave and where they teleport to."),
            ["MonsterFlaskRemovalAura"] = new("Siphons Flask Charges", true, "Monster creates an Aura that removes 3 Flask and Charm charges from enemies every 3 seconds within 3.6 metres."),
            ["MonsterManaSiphonAura"] = new("Siphons Mana and Deals Lightning Damage", true, "Monster creates a circular effect that drains Mana and deals Lightning Damage over time to enemies near the edge of the circle."),
            ["MonsterImmuneToSlow"] = new("Slow Resistant", false, "Monster has 50% reduced Slowing Potency of Debuffs on them."),
            ["MonsterSoulEater"] = new("Soul Eater", false, "Eats the souls of monsters that die near it. Each soul gives 1% increased skill speed, up to 50 souls."),
            ["MonsterAbyssSiphonAura"] = new("Soul Siphoner", true, "Deals physical damage over time to you. In the inner part you deal less damage, in the outer part you lose skill speed as you use skills."),
            ["MonsterAbyssGeyserWalls"] = new("Soulflame Geysers", false, ""),
            ["MonsterGhostCannon"] = new("Spectral Cannons", false, ""),
            ["MonsterStunResilience"] = new("Stun Resistant", false, "Monster has 250% increased Stun Threshold."),
            ["MonsterStunDamageIncrease"] = new("Stuns", false, "Monster has 100% increased Stun buildup."),
            ["MonsterTemporalAura"] = new("Temporal Bubble", true, "Monster creates an Aura that Debuffs Enemies within 3.2 metres; Slowing by 25%, making effects expire 40% slower and reducing Cooldown Recovery Rate by 60%."),
            ["MonsterTwilightOrderChains"] = new("Test of Virtue", true, "Tethers you with a chain. Moving too far slows you and then breaks the chain, which applies Holy Vengeance."),
            ["MonsterBurningGroundTrail"] = new("Trail of Fire", false, ""),
            ["MonsterChilledGroundTrail"] = new("Trail of Ice", false, ""),
            ["MonsterShockedGroundTrail"] = new("Trail of Lightning", false, "Monster leaves a trail of Shocked Ground as they move."),
            ["MonsterAbyssPitSplitting"] = new("Ulaman's Legion", false, ""),
            ["MonsterAbyssImmuneAura"] = new("Undying Will", true, "Aura: allies near the monster cannot take damage."),
            ["MonsterAbyssApparitionMirage"] = new("Unstable Revenants", false, ""),
            ["MonsterVampireBatSwarms"] = new("Vampiric Swarms", false, ""),
            ["MonsterVolatileRocks"] = new("Volatile Crag", true, "Monster periodically creates Volatile Crag that moves towards enemies; exploding when they get close enough; dealing Fire Damage."),
            ["MonsterLivingCrystals"] = new("Volatile Crystals", true, "Monster creates Volatile Crystals when Hit, which explode upon the Monster's death, dealing Chaos damage."),
            ["MonsterVolatilePlants"] = new("Volatile Plants", true, "Monster periodically creates Volatile Plants, releasing orbs that move towards enemies; exploding when they get close enough; dealing Chaos Damage."),
            ["MonsterAbyssVolatileRocks"] = new("Volatile Souls", false, ""),
            ["MonsterSpawningWatchers"] = new("Watchers", false, ""),
        };

        /// <summary>Modifiers that change how to fight: immunity, denied recovery or resources, traps and explosions.</summary>
        public static HashSet<string> Defaults() => All.Where(mod => mod.Value.IsDefault).Select(mod => mod.Key).ToHashSet();

        /// <summary>Family of a Mods.dat row id, or null when it is not a named modifier.</summary>
        public static string? FamilyOf(string id)
        {
            if (!FamilyById.TryGetValue(id, out var family))
            {
                family = id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                family = All.ContainsKey(family) ? family : null;
                FamilyById[id] = family;
            }

            return family;
        }
    }
}
