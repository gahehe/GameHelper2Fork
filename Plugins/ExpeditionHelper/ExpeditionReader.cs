// <copyright file="ExpeditionReader.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Numerics;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;

    /// <summary>What a marker stands for.</summary>
    public enum ExpeditionKind
    {
        /// <summary>A small flag.</summary>
        Monsters,

        /// <summary>A large flag.</summary>
        Elite,

        /// <summary>A marker of a common chest, with a signpost.</summary>
        CommonChest,

        /// <summary>A marker of an uncommon chest.</summary>
        UncommonChest,

        /// <summary>A marker of a rare chest.</summary>
        RareChest,

        /// <summary>A chest marker that was not seen opened yet.</summary>
        Chest,

        /// <summary>A Verisium Remnant.</summary>
        Remnant,

        /// <summary>A marker with an unknown model.</summary>
        Other,
    }

    /// <summary>A marker or remnant.</summary>
    /// <param name="Id">id of the entity.</param>
    /// <param name="Position">grid position.</param>
    /// <param name="Kind">what it stands for.</param>
    /// <param name="Reward">price of the reward of a remnant, when it is known.</param>
    internal sealed record ExpeditionMarker(uint Id, Vector2 Position, ExpeditionKind Kind, RewardPrice? Reward = null);

    /// <summary>The expedition of the current area, as far as it is known.</summary>
    internal sealed class ExpeditionReader : IDisposable
    {
        /// <summary>Pointer in GameUi to the window with the explosives button.</summary>
        public const int ButtonWindow = 0x3B8;

        private const string PathPrefix = "Metadata/MiscellaneousObjects/Expedition";
        private const int ElementChildren = 0x10;
        private const int ElementText = 0x358;
        private const int AreaStats = 0x148;

        // Without bonuses. Measured on 2027-01-02: five fuses were 90 long, and a marker 28.6 away was
        // in the blast while one 30.4 away was not.
        private const float BaseRadius = 30f;
        private const float BaseRange = 90f;

        // An entity this close to the player is loaded, so a missing one is really gone.
        private const float LoadedDistance = 70f;

        // Reading the flags of every marker is the slowest part, so do it rarely and stop when the radius is known.
        private const int FlagIntervalMs = 1000;
        private const float RadiusPrecision = 3f;

        private static readonly int[] CounterPath = [10, 17, 1, 1, 0, 0, 0];

        private readonly ExpeditionMemory memory;
        private readonly Dictionary<uint, ExpeditionMarker> markers = [];
        private readonly SortedDictionary<uint, Vector2> explosives = [];
        private readonly Dictionary<uint, long> placedMs = [];
        private long nextFlagsMs;
        private float insideMax;
        private float outsideMin = float.MaxValue;

        /// <summary>Initializes a new instance of the <see cref="ExpeditionReader" /> class.</summary>
        public ExpeditionReader(uint pid)
        {
            this.memory = new ExpeditionMemory(pid);
        }

        /// <summary>Gets the process that is read.</summary>
        public uint Pid => this.memory.Pid;

        /// <summary>Gets the detonator.</summary>
        public Vector2? Detonator { get; private set; }

        /// <summary>Gets a value indicating whether the explosives were set off.</summary>
        public bool IsDetonated { get; private set; }

        /// <summary>Gets a value indicating whether any explosive is placed, even when it is too far away to be known.</summary>
        public bool HasPlaced { get; private set; }

        /// <summary>Gets the explosives left and placed together.</summary>
        public int Total { get; private set; }

        /// <summary>Gets the explosives left, or null when the counter cannot be read.</summary>
        public int? Remaining { get; private set; }

        /// <summary>Gets the blast radius in grid units.</summary>
        public float Radius { get; private set; } = BaseRadius;

        /// <summary>Gets the longest fuse in grid units.</summary>
        public float Range { get; private set; } = BaseRange;

        /// <summary>Gets a value indicating whether the bonuses of the area were found.</summary>
        public bool HasAreaStats { get; private set; }

        /// <summary>Gets the markers and remnants seen so far.</summary>
        public IReadOnlyCollection<ExpeditionMarker> Markers => this.markers.Values;

        /// <summary>Gets the placed explosives in the order they were placed.</summary>
        public IReadOnlyCollection<Vector2> Explosives => this.explosives.Values;

        /// <inheritdoc/>
        public void Dispose() => this.memory.Dispose();

        /// <summary>Forgets the previous area.</summary>
        public void Reset()
        {
            this.markers.Clear();
            this.explosives.Clear();
            this.placedMs.Clear();
            this.Detonator = null;
            this.IsDetonated = false;
            this.Remaining = null;
            this.Total = 0;
            this.HasPlaced = false;
            this.insideMax = 0f;
            this.outsideMin = float.MaxValue;
        }

        /// <summary>Reads the expedition again. Returns false when there is none.</summary>
        /// <param name="area">the current area.</param>
        /// <param name="withPrices">whether to look up the rewards of the remnants again, which takes longer.</param>
        public bool Update(AreaInstance area, bool withPrices)
        {
            var entities = new Dictionary<uint, Entity>();
            foreach (var entity in area.AwakeEntities.Values)
            {
                if (entity.IsValid && entity.Path.StartsWith(PathPrefix, StringComparison.Ordinal))
                {
                    entities[entity.Id] = entity;
                }
            }

            foreach (var (id, entity) in entities)
            {
                this.Add(id, entity, withPrices);
            }

            this.ReadAreaBonuses(area);
            if (this.Detonator == null)
            {
                return false;
            }

            if (area.Player.TryGetComponent<Render>(out var player))
            {
                this.RemoveMissing(entities, ToGrid(player));
            }

            this.Remaining = this.ReadCounter();
            this.ForgetTakenBack(entities);
            this.LearnRadius(entities);
            return true;
        }

        private static Vector2 ToGrid(Render render) => new(render.GridPosition.X, render.GridPosition.Y);

        private static ExpeditionKind KindOf(Entity entity)
        {
            // All markers are the same entity and differ only in their model.
            var model = entity.TryGetComponent<Animated>(out var animated) ? animated.Path : string.Empty;
            var name = model[(model.LastIndexOf('/') + 1)..];
            return name switch
            {
                _ when name.StartsWith("monstermarker", StringComparison.Ordinal) => ExpeditionKind.Monsters,
                _ when name.StartsWith("elitemarker", StringComparison.Ordinal) => ExpeditionKind.Elite,
                _ when name.StartsWith("chestmarker_signpost", StringComparison.Ordinal) => ExpeditionKind.CommonChest,
                _ when name.StartsWith("chestmarker2", StringComparison.Ordinal) => ExpeditionKind.UncommonChest,
                _ when name.StartsWith("chestmarker3", StringComparison.Ordinal) => ExpeditionKind.RareChest,
                _ when name.StartsWith("chestmarker", StringComparison.Ordinal) => ExpeditionKind.Chest,
                _ => ExpeditionKind.Other,
            };
        }

        private static long StateOf(Entity entity, string name) =>
            entity.TryGetComponent<StateMachine>(out var machine, shouldCache: false)
                ? machine.States.FirstOrDefault(state => state.Name == name)?.Value ?? 0
                : 0;

        private void Add(uint id, Entity entity, bool withPrices)
        {
            if (!entity.TryGetComponent<Render>(out var render))
            {
                return;
            }

            var position = ToGrid(render);
            switch (entity.Path[(entity.Path.LastIndexOf('/') + 1)..])
            {
                case "ExpeditionDetonator":
                    this.Detonator = position;
                    if (entity.TryGetComponent<StateMachine>(out var machine, shouldCache: false))
                    {
                        this.IsDetonated = machine.States.Any(state => state.Name == "activated" && state.Value != 0);

                        // The light is off without explosives, yellow with some and green with all of them.
                        this.HasPlaced = machine.States.Any(state => state.Name == "light_colour" && state.Value != 0);
                    }

                    break;
                case "ExpeditionExplosive":
                    this.explosives[id] = position;
                    this.placedMs.TryAdd(id, Environment.TickCount64);
                    break;
                case "ExpeditionMarker":
                    if (!this.markers.TryGetValue(id, out var known) || known.Kind == ExpeditionKind.Other)
                    {
                        this.markers[id] = new ExpeditionMarker(id, position, KindOf(entity));
                    }

                    break;
                case "Expedition2Encounter":
                    // Keep the last price, because the remnant is not loaded from far away.
                    if (withPrices || !this.markers.ContainsKey(id))
                    {
                        var reward = RewardPrices.ForRuneshape(entity) ?? this.markers.GetValueOrDefault(id)?.Reward;
                        this.markers[id] = new ExpeditionMarker(id, position, ExpeditionKind.Remnant, reward);
                    }

                    break;
            }
        }

        private void RemoveMissing(Dictionary<uint, Entity> entities, Vector2 player)
        {
            foreach (var id in this.explosives.Where(e => !entities.ContainsKey(e.Key) && Vector2.Distance(e.Value, player) < LoadedDistance).Select(e => e.Key).ToList())
            {
                this.explosives.Remove(id);
                this.placedMs.Remove(id);
            }

            foreach (var id in this.markers.Where(m => !entities.ContainsKey(m.Key) && Vector2.Distance(m.Value.Position, player) < LoadedDistance).Select(m => m.Key).ToList())
            {
                this.markers.Remove(id);
            }
        }

        /// <summary>Explosives can be taken back from far away, where they are not loaded. The counter tells how many are left.</summary>
        private void ForgetTakenBack(Dictionary<uint, Entity> entities)
        {
            if (this.Remaining is not { } remaining)
            {
                return;
            }

            if (!this.HasPlaced)
            {
                this.explosives.Clear();
                this.placedMs.Clear();
                this.Total = remaining;
                return;
            }

            this.Total = Math.Max(this.Total, remaining + this.explosives.Keys.Count(entities.ContainsKey));
            foreach (var id in this.explosives.Keys.Where(id => !entities.ContainsKey(id)).Reverse().Take(Math.Max(0, this.explosives.Count - (this.Total - remaining))).ToList())
            {
                this.explosives.Remove(id);
                this.placedMs.Remove(id);
            }
        }

        /// <summary>The area lists its bonuses, including those of the Atlas passives, as pairs of stat and value.</summary>
        private void ReadAreaBonuses(AreaInstance area)
        {
            var bonuses = new Dictionary<GameStats, int>();
            var previous = 0;
            foreach (var pair in this.memory.Vector(area.Address.ToInt64() + AreaStats, 4096))
            {
                var key = (int)(pair & 0xFFFFFFFF);
                if (key <= previous)
                {
                    // The list is sorted, so this is something else.
                    bonuses.Clear();
                    break;
                }

                previous = key;
                bonuses[(GameStats)key] = (int)(pair >> 32);
            }

            this.HasAreaStats = bonuses.Count > 0;
            float Factor(GameStats stat) => 1f + (bonuses.GetValueOrDefault(stat) / 100f);
            this.Range = BaseRange * Factor(GameStats.map_expedition_maximum_placement_distance_positive_percentage);
            this.Radius = BaseRadius *
                Factor(GameStats.map_expedition_explosion_radius_positive_percentage) *
                MathF.Sqrt(Math.Max(0f, Factor(GameStats.map_expedition_explosion_area_of_effect_positive_percentage)));
        }

        private int? ReadCounter()
        {
            var element = this.memory.Pointer(Core.States.InGameStateObject.GameUi.Address.ToInt64() + ButtonWindow);
            foreach (var index in CounterPath)
            {
                var children = this.memory.Vector(element + ElementChildren, 256);
                if (index >= children.Length)
                {
                    return null;
                }

                element = children[index];
            }

            return int.TryParse(this.memory.Text(element + ElementText), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;
        }

        /// <summary>
        ///     While the player aims, the game flags each marker that the placed explosives reach. That
        ///     corrects the radius when a bonus is missing from the list of the area.
        /// </summary>
        private void LearnRadius(Dictionary<uint, Entity> entities)
        {
            // The flags are only refreshed while aiming, so they are old right after placing.
            var now = Environment.TickCount64;
            if (now >= this.nextFlagsMs && this.outsideMin - this.insideMax > RadiusPrecision && this.explosives.Count > 0 && this.Remaining > 0 && this.placedMs.Values.All(ms => now - ms > 3000))
            {
                this.nextFlagsMs = now + FlagIntervalMs;
                var flags = this.markers.Values.Where(m => entities.ContainsKey(m.Id))
                    .Select(m => (Distance: this.explosives.Values.Min(e => Vector2.Distance(e, m.Position)), IsInside: StateOf(entities[m.Id], "in_range") != 0))
                    .ToList();
                if (flags.Any(f => f.IsInside))
                {
                    this.insideMax = Math.Max(this.insideMax, flags.Where(f => f.IsInside).Max(f => f.Distance));
                    this.outsideMin = Math.Min(this.outsideMin, flags.Where(f => !f.IsInside).Select(f => f.Distance).DefaultIfEmpty(float.MaxValue).Min());
                }
            }

            if (this.insideMax < this.outsideMin)
            {
                this.Radius = Math.Clamp(this.Radius, this.insideMax, this.outsideMin);
            }
        }
    }
}
