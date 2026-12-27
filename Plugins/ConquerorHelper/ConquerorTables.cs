// <copyright file="ConquerorTables.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;

    /// <summary>Troop tags. Names match ConquerorsTroopTags.dat.</summary>
    [Flags]
    internal enum TroopTags
    {
        None = 0,
        Ranged = 1,
        Melee = 2,
        Beast = 4,
        Undead = 8,
        Human = 16,
        Lightweight = 32,
        Gargantuan = 64,
    }

    /// <summary>Troop properties used by the battle estimate. Names match ConquerorsTroopProperties.dat.</summary>
    [Flags]
    internal enum TroopTraits
    {
        None = 0,
        BlocksRanged = 1 << 0,
        BuffsAllies = 1 << 1,
        EffectiveBeasts = 1 << 2,
        EffectiveHumans = 1 << 3,
        EffectiveUndead = 1 << 4,
        EffectiveLightweight = 1 << 5,
        EffectiveGargantuan = 1 << 6,
        Intangible = 1 << 7,
        TargetsBackLine = 1 << 8,
        ImmunityUndeadMagic = 1 << 9,
        UnholyMagic = 1 << 10,
        DamageFire = 1 << 11,
        DamageLightning = 1 << 12,
        DamageCold = 1 << 13,
        EmpowersMeleeWithFire = 1 << 14,
        EmpowersWithLightning = 1 << 15,
        ArmourBreaking = 1 << 16,
        MotivatingPercent = 1 << 17,
        HitsTwice = 1 << 18,
        Sturdy = 1 << 19,
        ThrownWeapon = 1 << 20,
        SiphoningShot = 1 << 21,
        BuffAlliedLife = 1 << 22,
        AlliesIntangible = 1 << 23,
        NeverRemoved = 1 << 24,
        AlwaysRemoved = 1 << 25,
        Vampiric = 1 << 26,
        Unleashed = 1 << 27,
    }

    /// <summary>Troop resistances. Names match ConquerorsTroopResistances.dat.</summary>
    [Flags]
    internal enum TroopResistances
    {
        None = 0,
        FireResistant = 1,
        ColdResistant = 2,
        LightningResistant = 4,
        FireVulnerable = 8,
        ColdVulnerable = 16,
        LightningVulnerable = 32,
    }

    /// <summary>One troop type. Two are equal when their number is, even after the game reloads the table.</summary>
    internal sealed record Troop
    {
        public long Row { get; init; }

        public int Number { get; init; }

        public string Name { get; init; } = string.Empty;

        public int Power { get; init; }

        /// <summary>Gets the life of one unit, rank bonus included.</summary>
        public double Life { get; init; }

        /// <summary>Gets the damage of one unit, rank bonus included.</summary>
        public double Damage { get; init; }

        /// <summary>Gets the room one unit takes in its rank, in world units.</summary>
        public double Spacing { get; init; }

        public TroopTags Tags { get; init; }

        public TroopTraits Traits { get; init; }

        public TroopResistances Resistances { get; init; }

        /// <summary>Gets the metadata path of the units on the battlefield.</summary>
        public string MonsterPath { get; init; } = string.Empty;

        public bool Has(TroopTraits trait) => (this.Traits & trait) != 0;

        public bool Is(TroopTags tag) => (this.Tags & tag) != 0;

        public bool Equals(Troop? other) => other?.Number == this.Number;

        public override int GetHashCode() => this.Number;
    }

    /// <summary>A number of units of one troop type. An empty slot has no troop.</summary>
    internal readonly record struct TroopStack(Troop? Troop, int Count)
    {
        public bool IsEmpty => this.Troop == null || this.Count <= 0;

        public int Power => this.IsEmpty ? 0 : this.Troop!.Power * this.Count;
    }

    /// <summary>Troop data read from the game's own ConquerorsTroopTypes table.</summary>
    internal sealed class ConquerorTables
    {
        private const string TablePath = "Data/Balance/ConquerorsTroopTypes.dat";
        private const int RowSize = 0x136;
        private const double WorldUnitsPerSpacing = 23.3;

        private ConquerorTables(long file, long first)
        {
            this.File = file;
            this.First = first;
        }

        public long File { get; }

        public Dictionary<long, Troop> ByRow { get; } = new();

        public Dictionary<int, Troop> ByNumber { get; } = new();

        private long First { get; }

        /// <summary>Checks that a pointer still is the troop table and that the rows have not moved.</summary>
        public bool IsCurrent(ConquerorMemory memory, long file) =>
            file == this.File && memory.I64(memory.I64(file + 0x28)) == this.First;

        /// <summary>Loads the table. Null when the pointer is not the troop table or the layout changed.</summary>
        public static ConquerorTables? TryLoad(ConquerorMemory memory, long file)
        {
            if (memory.Utf16(memory.I64(file + 0x08)) != TablePath)
            {
                return null;
            }

            var table = memory.I64(file + 0x28);
            var rows = memory.Vector(table, RowSize, 1000);
            if (rows == null)
            {
                return null;
            }

            var first = memory.I64(table);
            var result = new ConquerorTables(file, first);
            for (var offset = 0; offset < rows.Length; offset += RowSize)
            {
                var unit = BitConverter.ToInt64(rows, offset + 0x3D);
                var stats = memory.Read(unit + 0x18, 13);
                var name = memory.Utf16(BitConverter.ToInt64(rows, offset + 0x1D));
                if (stats == null || name.Length == 0)
                {
                    return null;
                }

                var bonus = memory.Utf16(memory.I64(BitConverter.ToInt64(rows, offset + 0xED))) switch
                {
                    "Veteran" => 1.5,
                    "Elite" => 2.0,
                    _ => 1.0,
                };
                var troop = new Troop
                {
                    Row = first + offset,
                    Number = BitConverter.ToInt32(rows, offset + 0x18),
                    Name = bonus switch { 1.5 => "Veteran " + name, 2.0 => "Elite " + name, _ => name },
                    Power = BitConverter.ToInt32(rows, offset + 0x4D),
                    Life = BitConverter.ToInt32(stats, 4) * bonus,
                    Damage = BitConverter.ToInt32(stats, 8) * bonus,
                    Spacing = stats[12] * WorldUnitsPerSpacing,
                    Tags = ReadFlags<TroopTags>(memory, rows, offset + 0xDD),
                    Traits = ReadFlags<TroopTraits>(memory, rows, offset + 0x2D),
                    Resistances = ReadFlags<TroopResistances>(memory, rows, offset + 0x101),
                    MonsterPath = memory.Utf16(memory.I64(memory.I64(unit + 0x08))),
                };
                if (troop.Power <= 0 || troop.Life <= 0 || troop.Spacing <= 0)
                {
                    return null;
                }

                result.ByRow[troop.Row] = troop;
                result.ByNumber[troop.Number] = troop;
            }

            return result;
        }

        /// <summary>A list is a 64-bit count followed by a pointer to 16-byte row references.</summary>
        private static T ReadFlags<T>(ConquerorMemory memory, byte[] rows, int offset)
            where T : struct, Enum
        {
            var flags = 0;
            var count = BitConverter.ToInt64(rows, offset);
            var list = BitConverter.ToInt64(rows, offset + 8);
            for (var i = 0; i < count && i < 16; i++)
            {
                if (Enum.TryParse<T>(memory.Utf16(memory.I64(memory.I64(list + (16 * i)))), out var flag))
                {
                    flags |= Convert.ToInt32(flag);
                }
            }

            return (T)Enum.ToObject(typeof(T), flags);
        }
    }
}
