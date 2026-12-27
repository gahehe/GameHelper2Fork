// <copyright file="ConquerorAdvisor.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>How the current army compares with the suggested one.</summary>
    internal enum ArmyVerdict
    {
        Good,
        CanImprove,
        Weak,
    }

    /// <summary>A suggested army for one enemy layout. It stays the same while the player fills the army.</summary>
    internal sealed record ArmyAdvice(TroopStack[] Suggested, BattleEstimate SuggestedEstimate, TroopStack[] Enemy, int Reserved)
    {
        /// <summary>A change must save at least this share of the enemy's power to be worth suggesting.</summary>
        private const double MinimumGain = 0.03;

        /// <summary>Checks that a slot holds the suggested troop, with at least the suggested number of units.</summary>
        public bool IsPlaced(TroopStack[] army, int slot) =>
            slot == this.Reserved || this.Suggested[slot].IsEmpty ||
            (army[slot].Troop == this.Suggested[slot].Troop && army[slot].Count >= this.Suggested[slot].Count);

        public bool Matches(TroopStack[] army) =>
            Enumerable.Range(0, ConquerorBattle.Slots).All(i => this.IsPlaced(army, i));

        public ArmyVerdict Judge(BattleEstimate current) => !current.Win ? ArmyVerdict.Weak
            : IsWorthIt(current, this.SuggestedEstimate, this.Enemy) ? ArmyVerdict.CanImprove : ArmyVerdict.Good;

        public BattleEstimate Estimate(TroopStack[] army) => ConquerorBattle.Fight(WithoutReserved(army, this.Reserved), this.Enemy);

        public static bool IsWorthIt(BattleEstimate current, BattleEstimate better, TroopStack[] enemy) =>
            better.Score > current.Score + (enemy.Sum(s => s.Power) * MinimumGain);

        /// <summary>The troop in the Catapult's slot cannot fight.</summary>
        public static TroopStack[] WithoutReserved(TroopStack[] army, int reserved)
        {
            var layout = (TroopStack[])army.Clone();
            if (reserved >= 0)
            {
                layout[reserved] = default;
            }

            return layout;
        }
    }

    /// <summary>Searches for a better army off the render thread, once per enemy layout.</summary>
    internal sealed class ConquerorAdvisor
    {
        private const int BudgetMs = 600;
        private const int Row = 4;

        private readonly Dictionary<string, (string Owned, ArmyAdvice? Advice)> results = new();
        private (string Key, string Owned) running;
        private Task<ArmyAdvice?>? task;

        /// <summary>Returns the advice for this enemy, or null while it is being worked out.</summary>
        /// <param name="army">Current army slots, the starting point of the search.</param>
        /// <param name="pool">Troops that may be used, whole stacks. Null keeps the army and only reorders it.</param>
        /// <param name="enemy">Enemy slots.</param>
        /// <param name="reserved">Slot the Catapult takes, or -1.</param>
        /// <param name="keep">Keep a finished suggestion even when the owned troops look different.</param>
        /// <param name="token">Cancels the search.</param>
        public ArmyAdvice? Get(
            TroopStack[] army, IReadOnlyList<TroopStack>? pool, TroopStack[] enemy, int reserved, bool keep, CancellationToken token)
        {
            if (this.task is { IsCompleted: true })
            {
                if (this.task.Exception != null)
                {
                    Console.WriteLine($"[ConquerorHelper] Army search failed: {this.task.Exception.InnerException?.Message}");
                }

                this.results[this.running.Key] = (this.running.Owned, this.task.IsCompletedSuccessfully ? this.task.Result : null);
                this.task = null;
            }

            // Moving troops between reserve and army changes neither the key nor the owned totals.
            var key = Key(enemy, reserved) + (pool == null ? "|" + Signature(army) : string.Empty);
            var owned = pool == null ? string.Empty : Owned(pool);
            if (this.results.TryGetValue(key, out var result) && (keep || result.Owned == owned))
            {
                return result.Advice;
            }

            if (this.task == null)
            {
                this.running = (key, owned);
                var stacks = (pool ?? army).Where(s => !s.IsEmpty).ToArray();
                this.task = Task.Run(() => Search(army, stacks, enemy, reserved, token), token);
            }

            return null;
        }

        /// <summary>Returns a finished suggestion for this enemy without starting a search.</summary>
        public ArmyAdvice? Find(TroopStack[] enemy, int reserved) => this.results.GetValueOrDefault(Key(enemy, reserved)).Advice;

        /// <summary>Waits for a running search, so the plugin can be unloaded.</summary>
        public void Stop()
        {
            try
            {
                this.task?.Wait(2000);
            }
            catch (AggregateException)
            {
            }

            this.task = null;
            this.results.Clear();
        }

        /// <summary>
        ///     Hill climbing with restarts. The first start is the current army. Ranged troops stay in the
        ///     back row while there are melee troops for the front: how they hold up there is not measured.
        /// </summary>
        internal static ArmyAdvice? Search(TroopStack[] army, TroopStack[] pool, TroopStack[] enemy, int reserved, CancellationToken token)
        {
            if (enemy.All(s => s.IsEmpty))
            {
                return null;
            }

            army = ArmyAdvice.WithoutReserved(army, reserved);
            var open = Enumerable.Range(0, ConquerorBattle.Slots).Where(i => i != reserved).ToArray();
            var current = ConquerorBattle.Fight(army, enemy);
            var best = army;
            var bestEstimate = current;
            var random = new Random(1);
            var rangedInFront = Math.Max(0, open.Count(i => i < Row) - pool.Count(s => s.Troop!.Is(TroopTags.Melee)));
            var watch = Stopwatch.StartNew();
            var start = Fill(Match(army, pool), pool, open, random);
            while (watch.ElapsedMilliseconds < BudgetMs && !token.IsCancellationRequested)
            {
                var layout = start;
                var estimate = ConquerorBattle.Fight(layout, enemy);
                for (var misses = 0; misses < 150 && watch.ElapsedMilliseconds < BudgetMs; misses++)
                {
                    var next = Change(layout, pool, open, rangedInFront, random);
                    var nextEstimate = ConquerorBattle.Fight(next, enemy);
                    if (nextEstimate.Score > estimate.Score)
                    {
                        layout = next;
                        estimate = nextEstimate;
                        misses = 0;
                    }
                }

                if (estimate.Score > bestEstimate.Score)
                {
                    best = layout;
                    bestEstimate = estimate;
                }

                start = RandomLayout(pool, open, random);
            }

            if (token.IsCancellationRequested)
            {
                return null;
            }

            return ArmyAdvice.IsWorthIt(current, bestEstimate, enemy)
                ? new ArmyAdvice(best, bestEstimate, enemy, reserved)
                : new ArmyAdvice(army, current, enemy, reserved);
        }

        /// <summary>The army built from pool stacks, which can hold more units than the army slots do now.</summary>
        private static TroopStack[] Match(TroopStack[] army, TroopStack[] pool)
        {
            var layout = new TroopStack[army.Length];
            var left = pool.ToList();
            foreach (var i in Enumerable.Range(0, army.Length).Where(i => !army[i].IsEmpty).OrderByDescending(i => pool.Contains(army[i])))
            {
                var index = left.IndexOf(army[i]);
                index = index >= 0 ? index : left.FindIndex(s => s.Troop == army[i].Troop);
                if (index >= 0)
                {
                    layout[i] = left[index];
                    left.RemoveAt(index);
                }
            }

            return layout;
        }

        /// <summary>Pool stacks that are not in the layout. Two equal stacks count as two.</summary>
        private static List<TroopStack> Unused(TroopStack[] layout, TroopStack[] pool)
        {
            var left = pool.ToList();
            foreach (var stack in layout)
            {
                left.Remove(stack);
            }

            return left;
        }

        /// <summary>Puts unused troops in the empty slots. An empty slot loses nothing, so the search would keep it.</summary>
        private static TroopStack[] Fill(TroopStack[] army, TroopStack[] pool, int[] open, Random random)
        {
            var layout = (TroopStack[])army.Clone();
            foreach (var i in open)
            {
                if (layout[i].IsEmpty)
                {
                    layout[i] = Unused(layout, pool).Where(p => i >= Row || !p.Troop!.Is(TroopTags.Ranged))
                        .OrderBy(_ => random.Next()).FirstOrDefault();
                }
            }

            return layout;
        }

        private static TroopStack[] Change(TroopStack[] layout, TroopStack[] pool, int[] open, int rangedInFront, Random random)
        {
            var next = (TroopStack[])layout.Clone();
            var unused = Unused(layout, pool);
            var slot = open[random.Next(open.Length)];
            if (unused.Count > 0 && random.Next(2) == 0)
            {
                next[slot] = unused[random.Next(unused.Count)];
            }
            else
            {
                var other = open[random.Next(open.Length)];
                (next[slot], next[other]) = (next[other], next[slot]);
            }

            return next.Take(Row).Count(s => !s.IsEmpty && s.Troop!.Is(TroopTags.Ranged)) > rangedInFront ? layout : next;
        }

        private static TroopStack[] RandomLayout(TroopStack[] pool, int[] open, Random random)
        {
            var layout = new TroopStack[ConquerorBattle.Slots];
            var shuffled = (TroopStack[])pool.Clone();
            random.Shuffle(shuffled);
            var frontSlots = open.Where(i => i < Row).ToArray();
            var backSlots = open.Where(i => i >= Row).ToArray();
            random.Shuffle(frontSlots);
            random.Shuffle(backSlots);
            var meleeFirst = shuffled.OrderBy(s => s.Troop!.Is(TroopTags.Ranged)).ToArray();
            var rest = meleeFirst.Skip(frontSlots.Length).ToArray();
            random.Shuffle(rest);
            foreach (var (stack, slot) in meleeFirst.Zip(frontSlots).Concat(rest.Zip(backSlots)))
            {
                layout[slot] = stack;
            }

            return layout;
        }

        private static string Key(TroopStack[] enemy, int reserved) => Signature(enemy) + "|" + reserved;

        private static string Owned(IReadOnlyList<TroopStack> pool) => Signature(pool.GroupBy(s => s.Troop)
            .OrderBy(g => g.Key!.Number).Select(g => new TroopStack(g.Key, g.Sum(s => s.Count))));

        private static string Signature(IEnumerable<TroopStack> stacks) =>
            string.Join(',', stacks.Select(s => s.IsEmpty ? "0" : $"{s.Troop!.Number}x{s.Count}"));
    }
}
