// <copyright file="MonsterMods.cs" company="PlaceholderCompany">
// Copyright (c) PlaceholderCompany. All rights reserved.
// </copyright>

namespace HealthBars
{
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>A named modifier of rare and unique monsters.</summary>
    /// <param name="Name">Name as the game shows it, in English.</param>
    /// <param name="Hint">Short effect for the label. Only the modifiers that are on by default have one.</param>
    /// <param name="Description">Effect from the game's keyword and buff texts or poe2db. Empty when the name says it all or neither explains it.</param>
    internal sealed record MonsterMod(string Name, string Hint, string Description);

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
            ["MonsterIncreasedAccuracy"] = new("Accurate", "", "Monster has 200% increased Accuracy Rating."),
            ["MonsterAdditionalProjectiles"] = new("Additional Projectiles", "", "Monster fires 4 additional Projectiles."),
            ["MonsterFreezeDamageIncrease"] = new("All Damage Chills", "", ""),
            ["MonsterIgniteChanceIncrease"] = new("All Damage Ignites", "", ""),
            ["MonsterImpaleChance"] = new("All Damage Impales", "", ""),
            ["MonsterShockChanceIncrease"] = new("All Damage Shocks", "", ""),
            ["MonsterAlwaysBleed"] = new("Always Bleeds", "", ""),
            ["MonsterAlwaysPoison"] = new("Always Poisons", "", ""),
            ["MonsterAbyssLightlessFaction"] = new("Amanamu's Void", "only takes damage inside the Void", "Damage can only be dealt to targets inside the Void."),
            ["MonsterExtraArmour"] = new("Armoured", "", "Monster gains extra Armour based off of their Strength."),
            ["MonsterAvariceGrasp"] = new("Avarice's Grasp", "", ""),
            ["MonsterBlindingAura"] = new("Blinding Aura", "", "Aura: blinds you near the monster."),
            ["MonsterVampireSpinningScythes"] = new("Blood Harvest", "", ""),
            ["MonsterSpecialBloodbound"] = new("Bloodbound to Romira", "", "15% more attack and cast speed, 30% more hit damage against low life enemies and 20% of spell damage leeched as life."),
            ["MonsterBombardier"] = new("Bombardier", "", "Periodically fires barrages of fire projectiles."),
            ["MonsterBoneArmour"] = new("Bone Armour", "immune until hits break the armour", "Takes no hit damage until the armour is broken. Each hit removes a stack."),
            ["MonsterBrambleVolatiles"] = new("Bramble Volatiles", "", ""),
            ["MonsterArmourPenetration"] = new("Breaks Armour", "", "Monster Breaks Armour equal to 1000% of Physical Damage dealt."),
            ["MonsterAbyssPustuleGround"] = new("Bubonic Trail", "", ""),
            ["MonsterBurningGroundOnDeathMinion"] = new("Burning Ground on Death", "", ""),
            ["MonsterChaosResistance"] = new("Chaos Resistant", "", "Monster has +50% to Chaos Resistance."),
            ["MonsterChilledGroundOnDeathMinion"] = new("Chilled Ground on Death", "", ""),
            ["MonsterMinionFrostBeacons"] = new("Cold Explosion on Death", "", ""),
            ["MonsterColdResistance"] = new("Cold Resistant", "", "Monster has +50% to Cold Resistance and +10% to Maximum Cold Resistance."),
            ["MonsterVampireHypnoticGaze"] = new("Compulsive Glare", "its gaze cuts your damage by 90%", "Its gaze gives you 90% reduced damage and 25% reduced action speed."),
            ["MonsterElementalWaller"] = new("Conjures Elemental Hazards", "", ""),
            ["MonsterFlamewaller"] = new("Conjures Flamewalls", "", "Monster creates circular walls of Fire that deal damage to enemies standing in them."),
            ["MonsterGlacialPrison"] = new("Conjures Ice Prisons", "walls you in with ice", "Monster creates circular walls of Ice around enemies."),
            ["MonsterLightningStorms"] = new("Conjures Lightning Storms", "", ""),
            ["MonsterIvoryLegionImmunityAura"] = new("Covered in Ivory", "aura of immunity to damage", "Aura: whoever is covered in ivory cannot be damaged."),
            ["MonsterModReducedCritMulti"] = new("Crit Resistant", "", "Hits against this monster have 80% reduced critical damage bonus."),
            ["MonsterAbyssalCrystalMineWall"] = new("Crystalline Barrier", "", ""),
            ["MonsterMinionsTakeLifeInstead"] = new("Damage Taken From Minions First", "", "50% of the damage it takes is taken from its pack minions instead."),
            ["MonsterDarkWings"] = new("Dark Wings", "", ""),
            ["MonsterSmokeSplit"] = new("Echoes", "", ""),
            ["MonsterResistanceAura"] = new("Elemental Resistance Aura", "", "Monster creates an Aura that grants +35% to all Elemental Resistances to Allies within 5 metres."),
            ["MonsterMinionStrongerMinions"] = new("Empowered", "", "Monster has 25% increased Damage and 50% increased Life"),
            ["MonsterEnergyShieldAura"] = new("Energy Shield Aura", "", "Monster creates an Aura that grants 20% of Maximum life as added Energy Shield to Allies within 5 metres."),
            ["MonsterAbyssSoulcano"] = new("Eruption of Souls", "", ""),
            ["MonsterExtraEvasion"] = new("Evasive", "", "Monster gains extra Evasion based off of their Dexterity."),
            ["MonsterVampireCorpseRevenge"] = new("Every Last Drop", "launches blood from corpses at you", "Extracts the remaining lifeforce of nearby corpses and launches it at you."),
            ["MonsterCorpseExploder"] = new("Explodes Nearby Corpses", "", ""),
            ["MonsterDamageGainedAsChaos"] = new("Extra Chaos Damage", "", "Monster Gains 40% of damage as extra Chaos damage."),
            ["MonsterDamageGainedAsCold"] = new("Extra Cold Damage", "", "Monster Gains 40% of damage as extra Cold damage."),
            ["MonsterCriticalStrikeChance"] = new("Extra Crits", "", "Monster has 300% increased chance to Critically Hit."),
            ["MonsterExtraEnergyShield"] = new("Extra Energy Shield", "", "Monster gains 25% of Maximum life as added Energy Shield."),
            ["MonsterDamageGainedAsFire"] = new("Extra Fire Damage", "", "Monster Gains 40% of damage as extra Fire damage."),
            ["MonsterDamageGainedAsLightning"] = new("Extra Lightning Damage", "", "Monster Gains 40% of damage as extra Lightning damage."),
            ["MonsterPhysicalDamageAura"] = new("Extra Physical Damage Aura", "", "Monster creates an Aura that grants 40% increased Physical Damage to Allies within 5 metres."),
            ["MonsterMinionFlameBeacons"] = new("Fire Explosion on Death", "", ""),
            ["MonsterFireResistance"] = new("Fire Resistant", "", "Monster has +50% to Fire Resistance and +10% to Maximum Fire Resistance."),
            ["MonsterVampireCorruptedBloodAura"] = new("Forced Transfusion", "", "Aura: inflicts Corrupted Blood on you."),
            ["MonsterIncreasedSpeedAura"] = new("Haste Aura", "", "Monster creates an Aura that grants 20% increased Attack and Cast speed and 10% increased Movement speed to Allies within 5 metres."),
            ["MonsterIncreasedSpeed"] = new("Hasted", "", "Monster has 30% increased Attack, Cast and Movement speed."),
            ["MonsterHealingNova"] = new("Heals Allies and Suppresses Foe Recovery", "heals allies, cuts your recovery", "Monster releases a nova that reduces Enemy Life and Energy Shield Recovery Rate by 60% and causes Allies to Regenerate 5.5% of Maximum Life per second for 4 seconds within 5 metres every 8 seconds."),
            ["MonsterHinderAura"] = new("Hinder Aura", "", "Monster creates an Aura that Hinders enemies within 3.6 metres."),
            ["MonsterVampireBatWalker"] = new("I am the Night", "", ""),
            ["MonsterAreaOfEffect"] = new("Increased Area of Effect", "", "Monster has 100% Increased Area of Effect."),
            ["MonsterImmuneAuraMinion"] = new("Increased Life", "", "Monster has 50% increased Life."),
            ["MonsterImmuneToStun"] = new("Increased Stun Threshold", "", "Monster cannot be Stunned."),
            ["MonsterInfestation"] = new("Infestation", "", ""),
            ["MonsterAbyssApparitionBeamcaster"] = new("Kulemak's Desecration", "", "Its beam deals physical damage over time."),
            ["MonsterAbyssLastGasp"] = new("Kurgal's Last Gasp", "", "Revives a monster, empowered for a while."),
            ["MonsterAbyssLeechAura"] = new("Lifestealer Aura", "", ""),
            ["MonsterMinionLightningBeacons"] = new("Lightning Explosion on Death", "", ""),
            ["MonsterLightningMirage"] = new("Lightning Mirage When Hit", "hits spawn chasing explosions", "Monster creates a Mirage when Hit that moves towards enemies and explodes when it gets close enough, dealing Lightning Damage."),
            ["MonsterLightningResistance"] = new("Lightning Resistant", "", "Monster has +50% to Lightning Resistance and +10% to Maximum Lightning Resistance."),
            ["MonsterAbyssFactionRunes"] = new("Lithomantic Runes", "", ""),
            ["MonsterMagmaBarrier"] = new("Magma Barrier", "shield explodes when broken, Fire", "Monster creates a 90% damage absorption barrier that explodes after taking a certain amount of damage, dealing Fire Damage."),
            ["MonsterAbyssMeteor"] = new("Meteoric Demise", "", ""),
            ["MonsterFrostBeacons"] = new("Periodic Cold Explosions", "", ""),
            ["MonsterPrismaticBeacons"] = new("Periodic Elemental Explosions", "", ""),
            ["MonsterFlameBeacons"] = new("Periodic Fire Explosions", "", ""),
            ["MonsterImmuneAura"] = new("Periodic Invulnerability Aura", "makes its allies invulnerable", "Monster releases a nova that makes Allies invulnerable for 5 seconds while the monster is alive within 5 metres every 12 seconds."),
            ["MonsterLightningBeacons"] = new("Periodic Lightning Explosions", "", ""),
            ["MonsterPeriodicEnrage"] = new("Periodically Enrages", "faster, stronger, tougher when enraged", "Monster periodically Enrages; gaining 30% increased Damage, 25% increased Skill and Movement Speed and 33% less damage taken for 5 seconds every 10 seconds."),
            ["MonsterBurningGroundOnDeath"] = new("Periodically unleashes Fire", "", ""),
            ["MonsterChilledGroundOnDeath"] = new("Periodically unleashes Ice", "", ""),
            ["MonsterShockedGroundOnDeath"] = new("Periodically unleashes Lightning", "", ""),
            ["MonsterStrongerMinions"] = new("Powerful Minions", "", "Monster's Pack Minions have 25% increased Damage and 50% increased Life."),
            ["MonsterPreventRecoveryAura"] = new("Prevents Recovery Above 50%", "no recovery past 50% near it", "Monster creates an Aura that Debuffs enemies within 4.2 metres, causing their Life and Energy Shield to not be able to recover past 50%."),
            ["MonsterProximalTangibility"] = new("Proximal Tangibility", "only takes damage within 3 m", "Monster cannot be damaged by enemies any further than 3 metres from them."),
            ["MonsterBloodPustules"] = new("Pustules of Blood", "", ""),
            ["MonsterVampireEnragedLeech"] = new("Quenchless Thirst", "", "Leeches life from all damage it deals."),
            ["MonsterVampireBloodMoon"] = new("Red Tides", "", ""),
            ["MonsterLifeRegenerationRatePercentage"] = new("Regenerates Life", "", "Monster Regenerates 2% of Maximum Life per second."),
            ["MonsterDivineRelic"] = new("Resonating Relic", "", ""),
            ["MonsterVampireRevengeance"] = new("Revengeance", "", ""),
            ["MonsterRevivesMinions"] = new("Reviving Minions", "", "Monster periodically revives Pack Minions."),
            ["MonsterVampireBloodFusillade"] = new("Sanguine Storm", "", ""),
            ["MonsterAbyssShadeWalker"] = new("Shade Walker", "", ""),
            ["MonsterJadeShards"] = new("Shards of Jade", "", ""),
            ["MonsterShockedGroundOnDeathMinion"] = new("Shocked Ground on Death", "", ""),
            ["MonsterShroudWalker"] = new("Shroud Walker", "", "Monster periodically teleports to an enemy they can see, creating a Smoke Cloud where they leave and where they teleport to."),
            ["MonsterFlaskRemovalAura"] = new("Siphons Flask Charges", "drains flasks near it", "Monster creates an Aura that removes 3 Flask and Charm charges from enemies every 3 seconds within 3.6 metres."),
            ["MonsterManaSiphonAura"] = new("Siphons Mana and Deals Lightning Damage", "ring drains mana, lightning damage", "Monster creates a circular effect that drains Mana and deals Lightning Damage over time to enemies near the edge of the circle."),
            ["MonsterImmuneToSlow"] = new("Slow Resistant", "", "Monster has 50% reduced Slowing Potency of Debuffs on them."),
            ["MonsterSoulEater"] = new("Soul Eater", "", "Eats the souls of monsters that die near it. Each soul gives 1% increased skill speed, up to 50 souls."),
            ["MonsterAbyssSiphonAura"] = new("Soul Siphoner", "drains you, weakens your damage", "Deals physical damage over time to you. In the inner part you deal less damage, in the outer part you lose skill speed as you use skills."),
            ["MonsterAbyssGeyserWalls"] = new("Soulflame Geysers", "", ""),
            ["MonsterGhostCannon"] = new("Spectral Cannons", "", ""),
            ["MonsterStunResilience"] = new("Stun Resistant", "", "Monster has 250% increased Stun Threshold."),
            ["MonsterStunDamageIncrease"] = new("Stuns", "", "Monster has 100% increased Stun buildup."),
            ["MonsterTemporalAura"] = new("Temporal Bubble", "slows you near it", "Monster creates an Aura that Debuffs Enemies within 3.2 metres; Slowing by 25%, making effects expire 40% slower and reducing Cooldown Recovery Rate by 60%."),
            ["MonsterTwilightOrderChains"] = new("Test of Virtue", "chains you, do not break the chain", "Tethers you with a chain. Moving too far slows you and then breaks the chain, which applies Holy Vengeance."),
            ["MonsterBurningGroundTrail"] = new("Trail of Fire", "", ""),
            ["MonsterChilledGroundTrail"] = new("Trail of Ice", "", ""),
            ["MonsterShockedGroundTrail"] = new("Trail of Lightning", "", "Monster leaves a trail of Shocked Ground as they move."),
            ["MonsterAbyssPitSplitting"] = new("Ulaman's Legion", "", ""),
            ["MonsterAbyssImmuneAura"] = new("Undying Will", "makes its allies invulnerable", "Aura: allies near the monster cannot take damage."),
            ["MonsterAbyssApparitionMirage"] = new("Unstable Revenants", "", ""),
            ["MonsterVampireBatSwarms"] = new("Vampiric Swarms", "", ""),
            ["MonsterVolatileRocks"] = new("Volatile Crag", "chasing rocks explode, Fire", "Monster periodically creates Volatile Crag that moves towards enemies; exploding when they get close enough; dealing Fire Damage."),
            ["MonsterLivingCrystals"] = new("Volatile Crystals", "crystals explode when it dies, Chaos", "Monster creates Volatile Crystals when Hit, which explode upon the Monster's death, dealing Chaos damage."),
            ["MonsterVolatilePlants"] = new("Volatile Plants", "chasing orbs explode, Chaos", "Monster periodically creates Volatile Plants, releasing orbs that move towards enemies; exploding when they get close enough; dealing Chaos Damage."),
            ["MonsterAbyssVolatileRocks"] = new("Volatile Souls", "", ""),
            ["MonsterSpawningWatchers"] = new("Watchers", "", ""),
        };

        /// <summary>Modifiers that change how to fight: immunity, denied recovery or resources, traps and explosions.</summary>
        public static HashSet<string> Defaults() => All.Where(mod => mod.Value.Hint.Length > 0).Select(mod => mod.Key).ToHashSet();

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
