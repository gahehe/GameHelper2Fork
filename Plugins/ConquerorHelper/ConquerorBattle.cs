// <copyright file="ConquerorBattle.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Linq;

    /// <summary>Estimated outcome of a battle.</summary>
    /// <param name="PowerLost">Power of the player's troops that fall.</param>
    /// <param name="EnemyPowerLeft">Enemy power still standing. Zero is a win.</param>
    /// <param name="LostShare">Share of each player slot that falls, 0 to 1.</param>
    internal sealed record BattleEstimate(double PowerLost, double EnemyPowerLeft, double[] LostShare)
    {
        public bool Win => this.EnemyPowerLeft <= 0;

        /// <summary>Gets the ranking value: win first, then lose as little as possible.</summary>
        public double Score => this.Win ? -this.PowerLost : -1_000_000 - this.EnemyPowerLeft;
    }

    /// <summary>
    ///     Estimates a battle between two 8-slot layouts. Slots 0-3 are the front row and 4-7 the back
    ///     row, left to right on screen, so slot i and i + 4 share a lane with the enemy's i and i + 4.
    ///     Stacks attack the nearest enemy: ranged troops from where they stand, melee after walking up.
    ///     Daze, corpse and healing effects are not modelled.
    /// </summary>
    internal static class ConquerorBattle
    {
        public const int Slots = 8;
        private const int Lanes = 4;
        private const int MaxTicks = 480;
        private const double SecondsPerTick = 0.25;

        // Measured on the Lost Men Ritual Site battlefield, in world units. Attacks are about one per second.
        private const double LaneDistance = 2413;
        private const double StackWidth = 1950;
        private const double WalkPerTick = 250 * SecondsPerTick;
        private const double MeleeReach = 300;
        private const double ThrownReach = 700;
        private static readonly double[] MyRows = [8451, 7342];
        private static readonly double[] EnemyRows = [10299, 11408];

        public static BattleEstimate Fight(TroopStack[] mine, TroopStack[] enemy)
        {
            var a = Build(mine, enemy, MyRows);
            var b = Build(enemy, mine, EnemyRows);
            var ab = Multipliers(a, b);
            var ba = Multipliers(b, a);
            var hitsOnA = new double[Slots];
            var hitsOnB = new double[Slots];
            for (var tick = 0; tick < MaxTicks; tick++)
            {
                if (!Attack(a, b, ab, hitsOnB) | !Attack(b, a, ba, hitsOnA))
                {
                    break;
                }

                Apply(a, hitsOnA);
                Apply(b, hitsOnB);
            }

            var lostShare = new double[Slots];
            var powerLost = 0.0;
            var enemyLeft = 0.0;
            for (var i = 0; i < Slots; i++)
            {
                if (a[i].Troop != null)
                {
                    var troop = a[i].Troop!;
                    lostShare[i] = troop.Has(TroopTraits.NeverRemoved) ? 0
                        : troop.Has(TroopTraits.AlwaysRemoved) ? 1
                        : 1 - (Math.Max(0, a[i].Life) / a[i].StartLife);
                    powerLost += lostShare[i] * mine[i].Power;
                }

                if (b[i].Troop != null && b[i].Life > 0)
                {
                    enemyLeft += enemy[i].Power * b[i].Life / b[i].StartLife;
                }
            }

            return new BattleEstimate(powerLost, enemyLeft, lostShare);
        }

        /// <summary>Slots directly in front, behind, left and right.</summary>
        public static bool AreAdjacent(int a, int b) =>
            a % Lanes == b % Lanes ? a != b : a / Lanes == b / Lanes && Math.Abs(a - b) == 1;

        /// <summary>Slots in the same row or the same lane.</summary>
        public static bool AreAligned(int a, int b) => a != b && (a % Lanes == b % Lanes || a / Lanes == b / Lanes);

        /// <summary>Damage multiplier of one troop against another, without buffs from other stacks.</summary>
        public static double Matchup(Troop attacker, Troop target) =>
            Multiplier(attacker, attacker.Traits, target, target.Traits);

        private static Unit[] Build(TroopStack[] side, TroopStack[] other, double[] rows)
        {
            var units = new Unit[Slots];
            var vampires = side.Count(s => !s.IsEmpty && s.Troop!.Has(TroopTraits.Vampiric));
            for (var i = 0; i < Slots; i++)
            {
                if (side[i].IsEmpty)
                {
                    continue;
                }

                var troop = side[i].Troop!;
                var life = troop.Life;
                var damage = troop.Damage;
                var traits = troop.Traits;
                var alone = true;
                var inspired = false;
                var endurance = false;
                for (var j = 0; j < Slots; j++)
                {
                    if (j == i || side[j].IsEmpty)
                    {
                        continue;
                    }

                    var ally = side[j].Troop!;
                    inspired |= ally.Has(TroopTraits.MotivatingPercent) && AreAligned(i, j);
                    if (!AreAdjacent(i, j))
                    {
                        continue;
                    }

                    alone = false;
                    endurance |= ally.Has(TroopTraits.BuffAlliedLife);
                    if (troop.Is(TroopTags.Melee))
                    {
                        traits |= ally.Has(TroopTraits.EmpowersMeleeWithFire) ? TroopTraits.DamageFire : 0;
                        traits |= ally.Has(TroopTraits.EmpowersWithLightning) ? TroopTraits.DamageLightning : 0;
                    }

                    if (j == i + Lanes)
                    {
                        damage *= ally.Has(TroopTraits.BuffsAllies) ? 2 : 1;
                        traits |= ally.Has(TroopTraits.AlliesIntangible) ? TroopTraits.Intangible : 0;
                    }
                }

                damage *= inspired ? 1.5 : 1;
                life *= endurance ? 1.5 : 1;
                if (troop.Has(TroopTraits.Vampiric))
                {
                    life *= 1 + (0.2 * (vampires - 1));
                    damage *= 1 + (0.2 * (vampires - 1));
                }

                if (alone && troop.Has(TroopTraits.Unleashed))
                {
                    life *= 2;
                    damage *= 2;
                }

                var lane = i % Lanes;
                if (HasTrait(other[lane], TroopTraits.SiphoningShot) || HasTrait(other[lane + Lanes], TroopTraits.SiphoningShot))
                {
                    life *= 0.5;
                }

                // An enemy next to a shield breaker cannot block. Only the facing front rows touch.
                if (i < Lanes && HasTrait(other[i], TroopTraits.ArmourBreaking))
                {
                    traits &= ~TroopTraits.BlocksRanged;
                }

                units[i] = new Unit
                {
                    Troop = troop,
                    Traits = traits,
                    UnitLife = life,
                    Damage = damage,
                    Life = life * side[i].Count,
                    StartLife = life * side[i].Count,
                    Reach = troop.Is(TroopTags.Ranged) ? double.MaxValue : troop.Has(TroopTraits.ThrownWeapon) ? ThrownReach : MeleeReach,
                    X = rows[i / Lanes],
                    Y = lane * LaneDistance,
                };
            }

            return units;
        }

        private static double[] Multipliers(Unit[] attackers, Unit[] targets)
        {
            var result = new double[Slots * Slots];
            for (var i = 0; i < Slots; i++)
            {
                for (var j = 0; j < Slots; j++)
                {
                    if (attackers[i].Troop != null && targets[j].Troop != null)
                    {
                        result[(i * Slots) + j] = Multiplier(
                            attackers[i].Troop!, attackers[i].Traits, targets[j].Troop!, targets[j].Traits);
                    }
                }
            }

            return result;
        }

        private static double Multiplier(Troop attacker, TroopTraits attackerTraits, Troop target, TroopTraits targetTraits)
        {
            bool A(TroopTraits t) => (attackerTraits & t) != 0;
            bool T(TroopTraits t) => (targetTraits & t) != 0;
            if (A(TroopTraits.UnholyMagic) && T(TroopTraits.ImmunityUndeadMagic))
            {
                return 0;
            }

            var m = A(TroopTraits.HitsTwice) ? 2.0 : 1.0;
            m *= (A(TroopTraits.EffectiveBeasts) && target.Is(TroopTags.Beast)) ||
                 (A(TroopTraits.EffectiveHumans) && target.Is(TroopTags.Human)) ||
                 (A(TroopTraits.EffectiveUndead) && target.Is(TroopTags.Undead)) ||
                 (A(TroopTraits.EffectiveLightweight) && target.Is(TroopTags.Lightweight)) ||
                 (A(TroopTraits.EffectiveGargantuan) && target.Is(TroopTags.Gargantuan)) ? 2 : 1;
            m *= Element(A(TroopTraits.DamageFire), target, TroopResistances.FireVulnerable, TroopResistances.FireResistant);
            m *= Element(A(TroopTraits.DamageCold), target, TroopResistances.ColdVulnerable, TroopResistances.ColdResistant);
            m *= Element(A(TroopTraits.DamageLightning), target, TroopResistances.LightningVulnerable, TroopResistances.LightningResistant);
            const TroopTraits elements = TroopTraits.DamageFire | TroopTraits.DamageCold | TroopTraits.DamageLightning;
            if (!attacker.Has(elements))
            {
                m *= T(TroopTraits.Intangible) ? 0.1 : 1;
                m *= T(TroopTraits.Sturdy) ? 0.5 : 1;
            }

            return attacker.Is(TroopTags.Ranged) && T(TroopTraits.BlocksRanged) ? m * 0.25 : m;
        }

        private static double Element(bool deals, Troop target, TroopResistances weak, TroopResistances strong) =>
            !deals ? 1 : (target.Resistances & weak) != 0 ? 2 : (target.Resistances & strong) != 0 ? 0.5 : 1;

        /// <summary>Collects one tick of damage and walking. False when one side has nothing left.</summary>
        private static bool Attack(Unit[] attackers, Unit[] targets, double[] multipliers, double[] hits)
        {
            Array.Clear(hits);
            Span<int> attacks = stackalloc int[Slots];
            Span<double> crowd = stackalloc double[Slots];
            crowd.Clear();
            var fighting = false;
            for (var i = 0; i < Slots; i++)
            {
                ref var unit = ref attackers[i];
                attacks[i] = -1;
                unit.StepX = unit.StepY = 0;
                if (unit.Troop == null || unit.Life <= 0)
                {
                    continue;
                }

                var target = FindTarget(unit, targets, out var distance);
                if (target < 0)
                {
                    return false;
                }

                fighting = true;
                if (distance <= unit.Reach)
                {
                    attacks[i] = target;
                    crowd[target] += unit.Reach < double.MaxValue ? unit.Alive * unit.Troop.Spacing : 0;
                    continue;
                }

                var step = Math.Min(WalkPerTick, distance) / distance;
                unit.StepX = (targets[target].X - unit.X) * step;
                unit.StepY = SideGap(unit, targets[target]) * step;
            }

            for (var i = 0; i < Slots; i++)
            {
                var target = attacks[i];
                if (target < 0)
                {
                    continue;
                }

                // Only one rank across the width of a stack can reach it. Ranged troops shoot over the others.
                ref var unit = ref attackers[i];
                var share = unit.Reach < double.MaxValue ? Math.Min(1, StackWidth / crowd[target]) : 1;
                hits[target] += unit.Alive * share * unit.Damage * multipliers[(i * Slots) + target] * SecondsPerTick;
            }

            return fighting;
        }

        /// <summary>The nearest enemy, or the farthest for troops that target the back line.</summary>
        private static int FindTarget(in Unit unit, Unit[] targets, out double distance)
        {
            var farthest = unit.Troop!.Has(TroopTraits.TargetsBackLine);
            var best = -1;
            distance = 0;
            for (var j = 0; j < Slots; j++)
            {
                if (targets[j].Troop == null || targets[j].Life <= 0)
                {
                    continue;
                }

                var x = targets[j].X - unit.X;
                var y = SideGap(unit, targets[j]);
                var d = Math.Sqrt((x * x) + (y * y));
                if (best < 0 || (farthest ? d > distance : d < distance))
                {
                    best = j;
                    distance = d;
                }
            }

            return best;
        }

        /// <summary>Signed gap between the sides of two stacks. Zero while they overlap.</summary>
        private static double SideGap(in Unit from, in Unit to)
        {
            var gap = to.Y - from.Y;
            return Math.Sign(gap) * Math.Max(0, Math.Abs(gap) - StackWidth);
        }

        private static void Apply(Unit[] units, double[] hits)
        {
            for (var i = 0; i < Slots; i++)
            {
                units[i].Life -= hits[i];
                units[i].X += units[i].StepX;
                units[i].Y += units[i].StepY;
            }
        }

        private static bool HasTrait(TroopStack stack, TroopTraits trait) => !stack.IsEmpty && stack.Troop!.Has(trait);

        private struct Unit
        {
            public Troop? Troop;
            public TroopTraits Traits;
            public double UnitLife;
            public double Damage;
            public double Life;
            public double StartLife;
            public double Reach;
            public double X;
            public double Y;
            public double StepX;
            public double StepY;

            public readonly double Alive => Math.Ceiling(this.Life / this.UnitLife);
        }
    }
}
