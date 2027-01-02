// <copyright file="ExpeditionPlanner.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Numerics;
    using System.Threading;

    /// <summary>Something an explosive can dig up.</summary>
    /// <param name="Position">grid position.</param>
    /// <param name="Value">value that the player gives to it.</param>
    /// <param name="IsRemnant">whether it improves everything dug up by the same and by later explosives.</param>
    /// <param name="Reward">value that no remnant improves, like the inscribed reward of a remnant.</param>
    internal readonly record struct PlanTarget(Vector2 Position, float Value, bool IsRemnant, float Reward = 0f);

    /// <summary>One explosive of a plan.</summary>
    /// <param name="Position">grid position.</param>
    /// <param name="Fuse">corners of the fuse, from the previous explosive to the position.</param>
    /// <param name="Targets">number of new targets in the blast.</param>
    /// <param name="Remnants">number of new remnants in the blast.</param>
    /// <param name="Reward">rewards of the new remnants.</param>
    internal sealed record PlanStep(Vector2 Position, IReadOnlyList<Vector2> Fuse, int Targets, int Remnants, float Reward);

    /// <summary>The best route with a certain number of remnants.</summary>
    /// <param name="Steps">explosives to place, in order.</param>
    /// <param name="Value">value of everything that the route digs up.</param>
    internal sealed record PlanRoute(IReadOnlyList<PlanStep> Steps, float Value)
    {
        /// <summary>Gets the number of targets that the route digs up.</summary>
        public int Targets => this.Steps.Sum(step => step.Targets);

        /// <summary>Gets the number of remnants that the route digs up.</summary>
        public int Remnants => this.Steps.Sum(step => step.Remnants);
    }

    /// <summary>What the planner needs to know.</summary>
    /// <param name="Terrain">the ground.</param>
    /// <param name="Start">the detonator.</param>
    /// <param name="Placed">explosives placed so far, in order.</param>
    /// <param name="Remaining">explosives left.</param>
    /// <param name="Targets">everything in the expedition.</param>
    /// <param name="Radius">blast radius in grid units.</param>
    /// <param name="Range">longest fuse in grid units.</param>
    /// <param name="RemnantBonus">value that each remnant adds to what comes with and after it. 0.5 is 50% more.</param>
    internal sealed record PlanRequest(
        ExpeditionTerrain Terrain,
        Vector2 Start,
        IReadOnlyList<Vector2> Placed,
        int Remaining,
        IReadOnlyList<PlanTarget> Targets,
        float Radius,
        float Range,
        float RemnantBonus);

    /// <summary>
    ///     Finds the chain of explosives with the highest value. The order matters, because a remnant only
    ///     improves what the same and later explosives dig up. It runs on the calling thread only, so that
    ///     a low priority keeps the game smooth.
    /// </summary>
    internal static class ExpeditionPlanner
    {
        private const int BeamWidth = 240;
        private const int ChoicesPerState = 80;

        // A valuable remnant would otherwise push out every route that gets to it later. So only some
        // choices may dig up a new one, and the routes compete only with those that have the same ones.
        private const int RemnantChoicesPerState = 30;
        private const int SameRemnantsWidth = 60;
        private const int SpotSpacing = 3;
        private const int RegionSize = 8;

        // Looks at spots with a remnant earlier, because its value only shows later.
        private const float RemnantOrder = 20f;

        // With many explosives, stop trying other ways after this time and take the best one found.
        private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(6);

        // Of two routes that are this close in value, the one with more remnants is better.
        private const float EqualShare = 0.97f;

        // How much a chain is judged by what it can still reach. Few explosives need the best start,
        // many explosives need the best end, so each is tried and the best plan is taken.
        private static readonly float[] Foresights = [0.1f, 0.5f];

        // How strongly the search is pulled towards remnants, as a share of the value of all targets.
        // It finds routes with few and with many remnants. Their real values are compared afterwards.
        private static readonly float[] RemnantPulls = [0.1f, 0f, 0.3f, 1f];

        // The player does not hit a spot exactly.
        public const float RadiusMargin = 1f;
        private const float RangeMargin = 1f;

        /// <summary>Calculates the plan.</summary>
        /// <param name="request">the expedition.</param>
        /// <param name="cancel">stops the search.</param>
        /// <returns>the best route first, then the best ones with another number of remnants.</returns>
        public static List<PlanRoute> Plan(PlanRequest request, CancellationToken cancel)
        {
            if (request.Remaining <= 0 || request.Targets.Count == 0)
            {
                return [];
            }

            var search = new Search(request, cancel);
            return search.Run();
        }

        /// <summary>Calculates the value of a chain of explosives.</summary>
        public static float ValueOf(PlanRequest request, IEnumerable<Vector2> chain, float radius)
        {
            var done = new bool[request.Targets.Count];
            var remnants = 0;
            return chain.Sum(position => Explode(request, done, ref remnants, position, radius, out _, out _, out _));
        }

        private static float Explode(PlanRequest request, bool[] done, ref int remnants, Vector2 position, float radius, out int count, out int newRemnants, out float reward)
        {
            var value = 0f;
            reward = 0f;
            count = newRemnants = 0;
            for (var i = 0; i < done.Length; i++)
            {
                if (!done[i] && Vector2.Distance(request.Targets[i].Position, position) <= radius)
                {
                    done[i] = true;
                    value += request.Targets[i].Value;
                    reward += request.Targets[i].Reward;
                    count++;
                    newRemnants += request.Targets[i].IsRemnant ? 1 : 0;
                }
            }

            remnants += newRemnants;
            return (value * (1f + (request.RemnantBonus * remnants))) + reward;
        }

        private sealed class State
        {
            public required Vector2 Position { get; init; }

            public required State? Previous { get; init; }

            public required ulong[] Done { get; init; }

            public required int Remnants { get; init; }

            public required float Value { get; init; }

            /// <summary>Gets a number that is the same for states with the same things dug up.</summary>
            public required ulong Hash { get; init; }

            /// <summary>Gets the same, but only for the remnants.</summary>
            public required ulong RemnantHash { get; init; }
        }

        /// <summary>A possible next explosive. Most are dropped, so it is small.</summary>
        /// <param name="From">the state before it.</param>
        /// <param name="Spot">index of the spot.</param>
        /// <param name="Remnants">remnants dug up so far.</param>
        /// <param name="Value">value so far.</param>
        /// <param name="Rank">value with a reward for being close to what is left, to cross empty ground.</param>
        /// <param name="Hash">see <see cref="State.Hash" />.</param>
        /// <param name="RemnantHash">see <see cref="State.RemnantHash" />.</param>
        private readonly record struct Choice(State From, int Spot, int Remnants, float Value, float Rank, ulong Hash, ulong RemnantHash);

        private sealed class Search
        {
            private readonly PlanRequest request;
            private readonly CancellationToken cancel;
            private readonly float radius;
            private readonly float range;
            private readonly List<(Vector2 Position, int[] Targets)> spots = [];
            private readonly ExpeditionTerrain.Fuses fuses;

            // Whether the fuse from a position reaches each spot: 0 unknown, 1 yes, 2 no.
            private readonly Dictionary<Vector2, byte[]> reach = [];
            private readonly List<(float Order, float Value, int Remnants, int Spot)> values = [];
            private readonly List<Choice> choices = [];
            private readonly HashSet<(int X, int Y, int Remnants, ulong Hash)> regions = [];
            private readonly Dictionary<ulong, int> sameRemnants = [];
            private readonly ulong[] hashes;
            private readonly ulong[] done;
            private readonly bool[] hit;
            private float pull;

            public Search(PlanRequest request, CancellationToken cancel)
            {
                this.request = request;
                this.cancel = cancel;
                this.radius = request.Radius - RadiusMargin;
                this.range = request.Range - RangeMargin;
                this.fuses = new ExpeditionTerrain.Fuses(request.Terrain, this.range);
                var random = new Random(1);
                this.hashes = request.Targets.Select(_ => (ulong)random.NextInt64()).ToArray();
                this.done = new ulong[(request.Targets.Count / 64) + 1];
                this.hit = new bool[request.Targets.Count];
                var min = request.Targets.Select(t => t.Position).Append(request.Start).Aggregate(Vector2.Min) - new Vector2(this.radius);
                var max = request.Targets.Select(t => t.Position).Append(request.Start).Aggregate(Vector2.Max) + new Vector2(this.radius);
                for (var y = MathF.Floor(min.Y) + 0.5f; y <= max.Y; y += SpotSpacing)
                {
                    for (var x = MathF.Floor(min.X) + 0.5f; x <= max.X; x += SpotSpacing)
                    {
                        var position = new Vector2(x, y);
                        if (request.Terrain.IsWalkable(position))
                        {
                            this.spots.Add((position, this.TargetsAt(position)));
                        }
                    }
                }
            }

            public List<PlanRoute> Run()
            {
                var all = this.request.Targets.Sum(target => target.Value + target.Reward);
                var routes = new Dictionary<int, PlanRoute>();
                var watch = Stopwatch.StartNew();
                foreach (var pull in RemnantPulls)
                {
                    this.pull = pull * all;
                    foreach (var foresight in Foresights)
                    {
                        if (routes.Count == 0 || watch.Elapsed < SearchTime)
                        {
                            this.Keep(routes, this.FindChain(foresight));
                        }
                    }

                    if (!this.request.Targets.Any(target => target.IsRemnant))
                    {
                        break;
                    }
                }

                // Improve the best chain of each kind. The pull keeps its remnants in place.
                this.pull = all;
                foreach (var chain in routes.Values.Select(route => route.Steps.Select(step => step.Position).ToList()).ToList())
                {
                    this.Relocate(chain);
                    this.Refine(chain);
                    this.Keep(routes, chain);
                }

                var highest = routes.Values.Select(route => route.Value).DefaultIfEmpty(0f).Max();
                return routes.Values
                    .OrderByDescending(route => route.Value >= highest * EqualShare)
                    .ThenByDescending(route => route.Value >= highest * EqualShare ? route.Remnants : route.Value)
                    .ToList();
            }

            private void Keep(Dictionary<int, PlanRoute> routes, List<Vector2> chain)
            {
                this.DropUseless(chain);
                var route = new PlanRoute(this.Describe(chain), this.NewValue(chain));
                if (route.Steps.Count > 0 && (!routes.TryGetValue(route.Remnants, out var known) || route.Value > known.Value))
                {
                    routes[route.Remnants] = route;
                }
            }

            /// <summary>Tries every spot for each explosive, as long as that gives more.</summary>
            private void Relocate(List<Vector2> chain)
            {
                var best = this.Score(chain);
                for (var round = 0; round < 4; round++)
                {
                    var before = best;
                    for (var i = 0; i < chain.Count; i++)
                    {
                        this.cancel.ThrowIfCancellationRequested();
                        var previous = i > 0 ? chain[i - 1] : this.request.Placed.Count > 0 ? this.request.Placed[^1] : this.request.Start;
                        Vector2? next = i + 1 < chain.Count ? chain[i + 1] : null;
                        var old = chain[i];
                        var position = old;
                        foreach (var spot in this.spots)
                        {
                            if (Vector2.Distance(spot.Position, previous) > this.range || (next is { } n && Vector2.Distance(spot.Position, n) > this.range))
                            {
                                continue;
                            }

                            chain[i] = spot.Position;
                            if (this.Score(chain) is var score && score > best + 0.001f && this.IsAllowed(chain, i))
                            {
                                best = score;
                                position = spot.Position;
                            }
                        }

                        chain[i] = position;
                    }

                    if (best <= before + 0.001f)
                    {
                        break;
                    }
                }
            }

            /// <summary>Value that the chain adds to what is placed.</summary>
            private float NewValue(List<Vector2> chain) =>
                ValueOf(this.request, this.request.Placed.Concat(chain), this.radius) - ValueOf(this.request, this.request.Placed, this.radius);

            private List<Vector2> FindChain(float foresight)
            {
                var beam = new List<State> { this.Begin() };
                for (var step = 0; step < this.request.Remaining; step++)
                {
                    this.choices.Clear();
                    foreach (var state in beam)
                    {
                        this.cancel.ThrowIfCancellationRequested();
                        this.AddChoices(state, foresight);
                    }

                    if (this.choices.Count == 0)
                    {
                        break;
                    }

                    beam = this.KeepBest();
                }

                var chain = new List<Vector2>();
                for (var state = beam.MaxBy(s => s.Value + (this.pull * s.Remnants)); state?.Previous != null; state = state.Previous)
                {
                    chain.Add(state.Position);
                }

                chain.Reverse();
                this.Refine(chain);
                return chain;
            }

            /// <summary>Keeps the best choices, but only one for the same things dug up and the same region.</summary>
            private List<State> KeepBest()
            {
                this.choices.Sort((a, b) => b.Rank != a.Rank ? b.Rank.CompareTo(a.Rank) : a.Spot.CompareTo(b.Spot));
                this.regions.Clear();
                this.sameRemnants.Clear();
                var kept = new List<State>(BeamWidth);
                foreach (var choice in this.choices)
                {
                    var spot = this.spots[choice.Spot];
                    var same = this.sameRemnants.GetValueOrDefault(choice.RemnantHash);
                    if (same >= SameRemnantsWidth)
                    {
                        continue;
                    }

                    if (!this.regions.Add(((int)spot.Position.X / RegionSize, (int)spot.Position.Y / RegionSize, choice.Remnants, choice.Hash)))
                    {
                        continue;
                    }

                    this.sameRemnants[choice.RemnantHash] = same + 1;
                    var done = (ulong[])choice.From.Done.Clone();
                    foreach (var target in spot.Targets)
                    {
                        done[target / 64] |= 1UL << (target % 64);
                    }

                    kept.Add(new State { Position = spot.Position, Previous = choice.From, Done = done, Remnants = choice.Remnants, Value = choice.Value, Hash = choice.Hash, RemnantHash = choice.RemnantHash });
                    if (kept.Count >= BeamWidth)
                    {
                        break;
                    }
                }

                return kept;
            }

            private State Begin()
            {
                var done = new ulong[(this.request.Targets.Count / 64) + 1];
                var remnants = 0;
                foreach (var placed in this.request.Placed)
                {
                    foreach (var target in this.TargetsAt(placed))
                    {
                        if ((done[target / 64] & (1UL << (target % 64))) == 0)
                        {
                            done[target / 64] |= 1UL << (target % 64);
                            remnants += this.request.Targets[target].IsRemnant ? 1 : 0;
                        }
                    }
                }

                var start = this.request.Placed.Count > 0 ? this.request.Placed[^1] : this.request.Start;
                return new State { Position = start, Previous = null, Done = done, Remnants = remnants, Value = 0f, Hash = 0, RemnantHash = 0 };
            }

            private int[] TargetsAt(Vector2 position) => Enumerable.Range(0, this.request.Targets.Count)
                .Where(i => Vector2.Distance(this.request.Targets[i].Position, position) <= this.radius).ToArray();

            private void AddChoices(State state, float foresight)
            {
                this.values.Clear();
                for (var i = 0; i < this.spots.Count; i++)
                {
                    var (position, targets) = this.spots[i];
                    if (Vector2.DistanceSquared(position, state.Position) > this.range * this.range || this.IsTooClose(state, position))
                    {
                        continue;
                    }

                    var sum = 0f;
                    var reward = 0f;
                    var total = state.Remnants;
                    foreach (var target in targets)
                    {
                        if ((state.Done[target / 64] & (1UL << (target % 64))) == 0)
                        {
                            sum += this.request.Targets[target].Value;
                            reward += this.request.Targets[target].Reward;
                            total += this.request.Targets[target].IsRemnant ? 1 : 0;
                        }
                    }

                    sum = (sum * (1f + (this.request.RemnantBonus * total))) + reward;
                    this.values.Add((sum + (((this.request.RemnantBonus * RemnantOrder) + this.pull) * total), sum, total, i));
                }

                // The fuse is the slow part, so only look at it for spots that are good enough.
                this.values.Sort((a, b) => b.Order != a.Order ? b.Order.CompareTo(a.Order) : a.Spot.CompareTo(b.Spot));
                if (!this.reach.TryGetValue(state.Position, out var known))
                {
                    known = this.reach[state.Position] = new byte[this.spots.Count];
                }

                var found = 0;
                var foundRemnants = 0;
                foreach (var (_, value, remnants, index) in this.values)
                {
                    var spot = this.spots[index];
                    if (remnants > state.Remnants && foundRemnants >= RemnantChoicesPerState)
                    {
                        continue;
                    }

                    if (known[index] == 0)
                    {
                        known[index] = (byte)(this.IsReachable(state.Position, spot.Position) ? 1 : 2);
                    }

                    if (known[index] == 2)
                    {
                        continue;
                    }

                    state.Done.CopyTo(this.done, 0);
                    var hash = state.Hash;
                    var remnantHash = state.RemnantHash;
                    foreach (var target in spot.Targets)
                    {
                        if ((this.done[target / 64] & (1UL << (target % 64))) == 0)
                        {
                            this.done[target / 64] |= 1UL << (target % 64);
                            hash ^= this.hashes[target];
                            remnantHash ^= this.request.Targets[target].IsRemnant ? this.hashes[target] : 0;
                        }
                    }

                    var total = state.Value + value;
                    this.choices.Add(new Choice(state, index, remnants, total, total + (this.pull * remnants) + (this.Attraction(spot.Position, remnants) * foresight), hash, remnantHash));
                    foundRemnants += remnants > state.Remnants ? 1 : 0;
                    if (++found >= ChoicesPerState)
                    {
                        break;
                    }
                }
            }

            /// <summary>Value of what is not in <see cref="done" />, less for what is far away.</summary>
            private float Attraction(Vector2 position, int remnants)
            {
                var bonus = 1f + (this.request.RemnantBonus * remnants);
                var sum = 0f;
                for (var i = 0; i < this.request.Targets.Count; i++)
                {
                    if ((this.done[i / 64] & (1UL << (i % 64))) == 0)
                    {
                        var target = this.request.Targets[i];
                        var value = (target.Value * bonus) + target.Reward + (target.IsRemnant ? this.pull : 0f);
                        sum += value / (1f + (Vector2.Distance(target.Position, position) / this.radius));
                    }
                }

                return sum;
            }

            /// <summary>The game refuses an explosive that stands inside the blast of another one.</summary>
            private bool IsTooClose(State state, Vector2 position)
            {
                for (var s = state; s?.Previous != null; s = s.Previous)
                {
                    if (Vector2.Distance(s.Position, position) < this.request.Radius)
                    {
                        return true;
                    }
                }

                foreach (var placed in this.request.Placed)
                {
                    if (Vector2.Distance(placed, position) < this.request.Radius)
                    {
                        return true;
                    }
                }

                return false;
            }

            private bool IsReachable(Vector2 from, Vector2 to)
            {
                if (this.request.Terrain.IsStraight(from, to))
                {
                    return Vector2.Distance(from, to) <= this.range;
                }

                this.fuses.StartAt(from);
                return !float.IsPositiveInfinity(this.fuses.LengthTo(to));
            }

            /// <summary>Moves each explosive a little, as long as that gives more.</summary>
            private void Refine(List<Vector2> chain)
            {
                var best = this.Score(chain);
                for (var round = 0; round < 3; round++)
                {
                    var before = best;
                    for (var i = 0; i < chain.Count; i++)
                    {
                        this.cancel.ThrowIfCancellationRequested();
                        var center = chain[i];
                        for (var dy = -6; dy <= 6; dy += 2)
                        {
                            for (var dx = -6; dx <= 6; dx += 2)
                            {
                                var old = chain[i];
                                chain[i] = center + new Vector2(dx, dy);
                                if (this.Score(chain) is var score && score > best + 0.001f && this.IsAllowed(chain, i))
                                {
                                    best = score;
                                }
                                else
                                {
                                    chain[i] = old;
                                }
                            }
                        }
                    }

                    if (best <= before + 0.001f)
                    {
                        break;
                    }
                }
            }

            /// <summary>The value, and as a tie-break how far the targets are inside the blasts.</summary>
            private float Score(List<Vector2> chain)
            {
                var remnants = 0;
                var value = 0f;
                var inside = 0f;
                Array.Clear(this.hit);
                var placed = this.request.Placed.Count;
                for (var step = 0; step < placed + chain.Count; step++)
                {
                    var position = step < placed ? this.request.Placed[step] : chain[step - placed];
                    var sum = 0f;
                    for (var i = 0; i < this.hit.Length; i++)
                    {
                        var target = this.request.Targets[i];
                        if (!this.hit[i] && Vector2.Distance(target.Position, position) is var distance && distance <= this.radius)
                        {
                            this.hit[i] = true;
                            sum += target.Value;
                            value += target.Reward;
                            inside += (this.radius - distance) * (target.Value + target.Reward);
                            remnants += target.IsRemnant ? 1 : 0;
                        }
                    }

                    value += sum * (1f + (this.request.RemnantBonus * remnants));
                }

                return value + (this.pull * remnants) + (inside * 0.0005f);
            }

            private bool IsAllowed(List<Vector2> chain, int index)
            {
                var all = this.request.Placed.Prepend(this.request.Start).Concat(chain).ToList();
                var at = this.request.Placed.Count + 1 + index;
                return this.request.Terrain.IsWalkable(all[at]) &&
                       !all.Skip(1).Where((position, i) => i + 1 != at && Vector2.Distance(position, all[at]) < this.request.Radius).Any() &&
                       this.IsReachable(all[at - 1], all[at]) &&
                       (at + 1 >= all.Count || this.IsReachable(all[at], all[at + 1]));
            }

            private void DropUseless(List<Vector2> chain)
            {
                while (chain.Count > 0 && this.request.Placed.Concat(chain) is var all &&
                       ValueOf(this.request, all, this.radius) <= ValueOf(this.request, all.SkipLast(1), this.radius))
                {
                    chain.RemoveAt(chain.Count - 1);
                }
            }

            private List<PlanStep> Describe(List<Vector2> chain)
            {
                var done = new bool[this.request.Targets.Count];
                var remnants = 0;
                foreach (var placed in this.request.Placed)
                {
                    Explode(this.request, done, ref remnants, placed, this.radius, out _, out _, out _);
                }

                var steps = new List<PlanStep>();
                var previous = this.request.Placed.Count > 0 ? this.request.Placed[^1] : this.request.Start;
                foreach (var position in chain)
                {
                    Explode(this.request, done, ref remnants, position, this.radius, out var count, out var newRemnants, out var reward);
                    this.fuses.StartAt(previous);
                    steps.Add(new PlanStep(position, [previous, .. this.fuses.PathTo(position)], count, newRemnants, reward));
                    previous = position;
                }

                return steps;
            }
        }
    }
}
