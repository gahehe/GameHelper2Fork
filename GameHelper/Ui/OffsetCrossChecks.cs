// <copyright file="OffsetCrossChecks.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Ui
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.Utils;
    using GameOffsets.Objects;
    using GameOffsets.Objects.Components;
    using GameOffsets.Objects.States;
    using GameOffsets.Objects.States.InGameState;
    using GameOffsets.Objects.UiElement;

    /// <summary>One cross-check with the part of the overlay it belongs to.</summary>
    /// <param name="Group">"Core" or the name of a plugin.</param>
    /// <param name="Check">The result.</param>
    internal sealed record GroupedOffsetCheck(string Group, OffsetCheck Check);

    /// <summary>
    ///     Checks that compare two places of the game's memory that have to agree. They cover what
    ///     <see cref="OffsetHelperEngine" /> cannot judge by looking at one structure: plain numbers,
    ///     windows, and values that stay plausible at a wrong offset. Most of them also report where the
    ///     value is now.
    /// </summary>
    internal static class OffsetCrossChecks
    {
        private const int FileSamples = 3000;
        private const int StatSamples = 300;
        private const int StatSearchRange = 60;
        private const int FileTable = 0x28;
        private const string StatsFile = "Data/Balance/Stats.dat";

        // Sizes read on 2027-01-01. They are in the game's own UI units, so they do not depend on the screen.
        private static readonly (string Name, string Field, WindowShape Shape)[] Windows =
        [
            ("Passive tree window", nameof(ImportantUiElementsOffsets.PassiveSkillTreePtr), new(6, new(20000f, 20000f), true, 2)),
            ("Atlas skills window", nameof(ImportantUiElementsOffsets.AtlasSkillsPtr), new(8, new(3000f, 10000f), true, 0)),
            ("World map window", nameof(ImportantUiElementsOffsets.WorldMapPtr), new(18, new(3008f, 1600f), false, 0, 5)),
            ("Ritual window", nameof(ImportantUiElementsOffsets.RitualPtr), new(14, new(1385f, 1272f))),
            ("Sekhemas trial map window", nameof(ImportantUiElementsOffsets.SekhemasTrialMapPtr), new(4, new(2260f, 1345f), false, 0)),
            ("Currency Exchange window", nameof(ImportantUiElementsOffsets.CurrencyExchangePtr), new(20, new(1140f, 1264f))),
            ("Temple window", nameof(ImportantUiElementsOffsets.TempleConsolePtr), new(10, new(2844f, 1600f), false, 0)),
        ];

        private static IntPtr statsFile;

        /// <summary>Runs every check of the core and of the enabled plugins.</summary>
        /// <param name="expectedXp">XP from the game's XP bar, or 0.</param>
        /// <returns>the results, and the structure fields they verified or found broken.</returns>
        internal static (List<GroupedOffsetCheck> Checks, Dictionary<string, OffsetCheckStatus> Fields) Run(uint expectedXp)
        {
            var checks = new List<GroupedOffsetCheck>();
            var fields = new Dictionary<string, OffsetCheckStatus>(StringComparer.Ordinal);

            void Add(string name, Func<OffsetCheck> check, params string[] verified)
            {
                var result = Guard(name, check);
                checks.Add(new GroupedOffsetCheck("Core", result));
                foreach (var field in verified)
                {
                    fields[field] = result.Status;
                }
            }

            Add("Current area", CheckAreaDetails);
            Add("Area loading: current area", CheckLoadingArea);
            Add("Area loading: flag", CheckLoadingFlag);
            Add("Area loading: time", CheckLoadingTime);
            Add("Loaded files: area counter", CheckLoadedFiles);
            Add(
                "Terrain",
                CheckTerrain,
                "AreaInstanceOffsets.TerrainMetadata.TotalTiles.X",
                "AreaInstanceOffsets.TerrainMetadata.TotalTiles.Y",
                "AreaInstanceOffsets.TerrainMetadata.BytesPerRow");
            Add(
                "Camera",
                CheckCamera,
                "RenderOffsets.CurrentWorldPosition.X",
                "RenderOffsets.CurrentWorldPosition.Y",
                "RenderOffsets.CurrentWorldPosition.Z");
            Add("League name", CheckLeague);
            Add("Stat ids", CheckStatIds);
            Add("Character level", CheckLevel, $"{nameof(PlayerOffsets)}.{nameof(PlayerOffsets.Level)}");
            Add("Character XP", () => CheckXp(expectedXp), $"{nameof(PlayerOffsets)}.{nameof(PlayerOffsets.Xp)}");
            Add("Life, mana, energy shield", CheckVitals, "LifeOffset.Health", "LifeOffset.Mana", "LifeOffset.EnergyShield");
            Add("Entity under the cursor", CheckMouseOver);
            Add("Large map and minimap", CheckMap);
            foreach (var (name, field, shape) in Windows)
            {
                Add(name, () => OffsetProbe.Window(name, OffsetOf(typeof(ImportantUiElementsOffsets), field), shape));
            }

            // A window is recognised by its size, so one good window proves where the size is.
            if (checks.Any(c => c.Check.Status == OffsetCheckStatus.Ok && Windows.Any(w => w.Name == c.Check.Name)))
            {
                fields["UiElementBaseOffset.UnscaledSize.X"] = fields["UiElementBaseOffset.UnscaledSize.Y"] = OffsetCheckStatus.Ok;
            }

            Add("Gemcutting windows", CheckGemcutting);

            foreach (var plugin in PManager.Plugins.ToArray().Where(p => p.Metadata.Enable))
            {
                try
                {
                    checks.AddRange(plugin.Plugin.CheckOffsets().Select(check => new GroupedOffsetCheck(plugin.Name, check)));
                }
                catch (Exception ex)
                {
                    checks.Add(new GroupedOffsetCheck(plugin.Name, new OffsetCheck("Plugin checks", OffsetCheckStatus.Broken, $"failed: {ex.Message}")));
                }
            }

            return (checks, fields);
        }

        private static OffsetCheck Guard(string name, Func<OffsetCheck> check)
        {
            try
            {
                return check() with { Name = name };
            }
            catch (Exception ex)
            {
                return new OffsetCheck(name, OffsetCheckStatus.Broken, $"failed: {ex.Message}");
            }
        }

        private static OffsetCheck Ok(string detail) => new(string.Empty, OffsetCheckStatus.Ok, detail);

        private static OffsetCheck Broken(string detail) => new(string.Empty, OffsetCheckStatus.Broken, detail);

        private static OffsetCheck NotChecked(string detail) => new(string.Empty, OffsetCheckStatus.NotChecked, detail);

        internal static int OffsetOf(Type type, string field) =>
            type.GetField(field)?.GetCustomAttribute<FieldOffsetAttribute>()?.Value ?? throw new MissingFieldException(type.Name, field);

        private static InGameStateParts Parts() => new(
            Core.States.InGameStateObject.CurrentAreaInstance, Core.States.InGameStateObject.CurrentWorldInstance);

        private static OffsetCheck CheckAreaDetails()
        {
            var area = Parts().World.AreaDetails;
            return area.Id.Length > 1 && area.Id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && area.Name.Length > 1 && area.Act is >= 0 and <= 20
                ? Ok($"{area.Id}, {area.Name}")
                : Broken($"no readable area at WorldData +0x{OffsetOf(typeof(WorldDataOffset), nameof(WorldDataOffset.WorldAreaDetailsPtr)):X}");
        }

        /// <summary>The loading state and the world data have to point to the same area row.</summary>
        private static OffsetCheck CheckLoadingArea()
        {
            var row = Parts().World.AreaDetails.Address;
            if (row == IntPtr.Zero)
            {
                return NotChecked("needs the current area");
            }

            var offset = OffsetOf(typeof(AreaLoadingStateOffset), nameof(AreaLoadingStateOffset.CurrentAreaDetailsPtr));
            var found = FindPointer(Core.States.AreaLoading.Address, 0x1800, row);
            return found.Contains(offset) ? Ok($"+0x{offset:X}") : Broken(OffsetProbe.Moved($"+0x{offset:X}", offset, found));
        }

        private static OffsetCheck CheckLoadingFlag()
        {
            var offset = OffsetOf(typeof(AreaLoadingStateOffset), nameof(AreaLoadingStateOffset.IsLoading));
            var value = Core.Process.Handle.ReadMemory<int>(Core.States.AreaLoading.Address + offset);
            return value == 0
                ? NotChecked($"+0x{offset:X} is 0 as expected outside a loading screen, which alone proves little")
                : Broken($"+0x{offset:X} is {value}, expected 0 outside a loading screen");
        }

        private static OffsetCheck CheckLoadingTime()
        {
            var offset = OffsetOf(typeof(AreaLoadingStateOffset), nameof(AreaLoadingStateOffset.TotalLoadingScreenTimeMs));
            var value = Core.Process.Handle.ReadMemory<uint>(Core.States.AreaLoading.Address + offset);
            return value is > 100 and < 36_000_000 ? Ok($"+0x{offset:X}, {value / 1000} s in total") : Broken($"+0x{offset:X} is {value}, expected milliseconds");
        }

        /// <summary>A file used in this area holds the live area counter, and no file holds a higher number.</summary>
        private static OffsetCheck CheckLoadedFiles()
        {
            var counter = Core.Process.Handle.ReadMemory<int>(Core.AreaChangeCounter.Address);
            if (counter is < 1 or > 100_000)
            {
                return Broken($"the area counter itself is {counter}");
            }

            if (counter <= FileInfoValueStruct.IGNORE_FIRST_X_AREAS)
            {
                return NotChecked("change the area a few times first");
            }

            const int first = 0x28;
            const int length = 0x60;
            var records = Core.CurrentAreaLoadedFiles.SampleRecords(FileSamples)
                .Select(address => Core.Process.Handle.ReadMemoryArray<int>(address + first, length / 4)).Where(r => r.Length == length / 4).ToList();
            if (records.Count < 100)
            {
                return Broken($"only {records.Count} file records are readable");
            }

            var offset = OffsetOf(typeof(FileInfoValueStruct), nameof(FileInfoValueStruct.AreaChangeCount));
            var found = Enumerable.Range(0, length / 4)
                .Where(i => records.Count(r => r[i] == counter) >= 5 && records.Count(r => r[i] < 0 || r[i] > counter) < records.Count / 100)
                .Select(i => first + (i * 4)).ToList();
            return found.Contains(offset) ? Ok($"+0x{offset:X}, counter {counter}") : Broken(OffsetProbe.Moved($"+0x{offset:X}", offset, found));
        }

        private static OffsetCheck CheckTerrain()
        {
            var area = Parts().Area;
            return area.GridWalkableData.Length > 0 && area.TgtTilesLocations.Count > 0
                ? Ok($"{area.GridWalkableData.Length:N0} bytes, {area.TgtTilesLocations.Count} tile types")
                : Broken("no walkable data or no tiles");
        }

        /// <summary>The camera has to put the character on the screen. The game keeps the matrix twice in a row.</summary>
        private static OffsetCheck CheckCamera()
        {
            var (area, world) = Parts();
            if (!area.Player.TryGetComponent<Render>(out var render))
            {
                return NotChecked("needs the character");
            }

            var offset = OffsetOf(typeof(WorldDataOffset), nameof(WorldDataOffset.CameraStructurePtr)) +
                         OffsetOf(typeof(CameraStructure), nameof(CameraStructure.WorldToScreenMatrix));
            var screen = world.WorldToScreen(render.WorldPosition);
            var window = Core.Process.WindowArea;
            if (screen.X > 0 && screen.Y > 0 && screen.X < window.Width && screen.Y < window.Height)
            {
                return Ok($"+0x{offset:X}, character at {screen.X:0}, {screen.Y:0}");
            }

            var values = Core.Process.Handle.ReadMemoryArray<float>(world.Address, 0x600 / 4);
            var found = Enumerable.Range(0, Math.Max(0, values.Length - 32))
                .Where(i => values.AsSpan(i, 16).SequenceEqual(values.AsSpan(i + 16, 16)) &&
                            values.AsSpan(i, 16).ToArray().Count(v => float.IsNormal(v) && Math.Abs(v) is > 0.001f and < 1e7f) >= 10)
                .Select(i => i * 4).ToList();
            return Broken(OffsetProbe.Moved($"+0x{offset:X} (character at {screen.X:0}, {screen.Y:0})", offset, found));
        }

        private static OffsetCheck CheckLeague()
        {
            var league = Parts().Area.ServerDataObject.League;
            return league.Length > 2 && league.All(c => !char.IsControl(c)) ? Ok(league) : Broken($"no readable text at ServerData +0x{ServerDataOffsets.LeagueName:X}");
        }

        /// <summary>
        ///     Opens the game's own list of stats. Its rows are numbered like <see cref="GameStats" />, starting
        ///     at 1, and each row starts with a pointer to the name.
        /// </summary>
        private static bool TryGetStatRows(out IntPtr first, out int rowSize, out int count)
        {
            first = IntPtr.Zero;
            rowSize = count = 0;
            var reader = Core.Process.Handle;
            if (statsFile == IntPtr.Zero || OffsetProbe.ReadText(statsFile + OffsetOf(typeof(FileInfoValueStruct), nameof(FileInfoValueStruct.Name))) != StatsFile)
            {
                statsFile = Core.CurrentAreaLoadedFiles.FindFile(StatsFile);
            }

            if (!reader.TryReadMemory<IntPtr>(statsFile + FileTable, out var table) || !reader.TryReadMemory<IntPtr>(table, out first) ||
                !reader.TryReadMemory<IntPtr>(table + 8, out var last))
            {
                return false;
            }

            var length = last.ToInt64() - first.ToInt64();
            if (length is <= 0 or > 100_000_000)
            {
                return false;
            }

            // The row size changes with patches, so it is measured with the second stat.
            for (var size = 0x20; size < 0x200; size++)
            {
                if (length % size == 0 && StatName(first, size, 1) == nameof(GameStats.item_drop_slots))
                {
                    rowSize = size;
                    count = (int)(length / size);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Gets the name of a stat, written like in <see cref="GameStats" />.</summary>
        private static string StatName(IntPtr first, int rowSize, int row) =>
            Core.Process.Handle.TryReadMemory<IntPtr>(first + (row * rowSize), out var name) && SafeMemoryHandle.IsValidAddress(name)
                ? Core.Process.Handle.ReadUnicodeString(name).Replace("+", "positive_").Replace("%", "percentage").Replace("-", "negative_")
                : string.Empty;

        /// <summary>The ids in <see cref="GameStats" /> have to match the game's own list, which grows with patches.</summary>
        private static OffsetCheck CheckStatIds()
        {
            if (!TryGetStatRows(out var first, out var rowSize, out var count))
            {
                return Broken($"cannot read {StatsFile}");
            }

            var known = Enum.GetValues<GameStats>();
            var step = Math.Max(1, known.Length / StatSamples);

            // ReadUnicodeString cuts long names, so those are compared by their beginning.
            bool IsSame(GameStats stat)
            {
                var name = (int)stat <= count ? StatName(first, rowSize, (int)stat - 1) : string.Empty;
                return name.Length > 0 && stat.ToString().StartsWith(name, StringComparison.Ordinal);
            }

            var samples = known.Where((_, i) => i % step == 0).ToList();
            var same = samples.Count(IsSame);
            return same == samples.Count
                ? Ok($"{same} of {samples.Count} sampled ids match, the game has {count} stats")
                : Broken($"only {same} of {samples.Count} sampled ids match. GameStats.cs has {known.Length} stats, the game has {count}: " +
                         $"write it again from {StatsFile} (row size 0x{rowSize:X})");
        }

        /// <summary>Gets the id that the game uses for a stat now, which may differ from <see cref="GameStats" />.</summary>
        private static GameStats? CurrentId(GameStats stat)
        {
            if (!TryGetStatRows(out var first, out var rowSize, out var count))
            {
                return null;
            }

            var row = (int)stat - 1;
            return Enumerable.Range(Math.Max(0, row - StatSearchRange), (StatSearchRange * 2) + 1)
                .Where(i => i < count && StatName(first, rowSize, i) == stat.ToString())
                .Select(i => (GameStats?)(i + 1)).FirstOrDefault();
        }

        /// <summary>The character's stats list the level as well.</summary>
        private static OffsetCheck CheckLevel()
        {
            var player = Parts().Area.Player;
            if (!player.TryGetComponent<Player>(out var component) || !player.TryGetComponent<Stats>(out var stats) ||
                !(stats.StatsChangedByBuffAndActions.TryGetValue(GameStats.level, out var level) || stats.StatsChangedByItems.TryGetValue(GameStats.level, out level)))
            {
                return NotChecked("the stats do not list a level");
            }

            var offset = OffsetOf(typeof(PlayerOffsets), nameof(PlayerOffsets.Level));
            if (component.Level == level)
            {
                return Ok($"+0x{offset:X}, level {level}");
            }

            const int first = 0x180;
            var bytes = Core.Process.Handle.ReadMemoryArray<byte>(component.Address + first, 0x180);
            var found = Enumerable.Range(0, bytes.Length).Where(i => bytes[i] == level && i % 4 == 0).Select(i => first + i).ToList();
            return Broken(OffsetProbe.Moved($"+0x{offset:X} (reads {component.Level}, the stats say {level})", offset, found));
        }

        /// <summary>The totals of the life component have to match the maximums in the stats.</summary>
        private static OffsetCheck CheckVitals()
        {
            var player = Parts().Area.Player;
            if (!player.TryGetComponent<Life>(out var life) || !player.TryGetComponent<Stats>(out var stats))
            {
                return NotChecked("needs the character");
            }

            // A stat that is 0 is not listed.
            int Stat(GameStats stat) =>
                CurrentId(stat) is { } id &&
                (stats.StatsChangedByBuffAndActions.TryGetValue(id, out var value) || stats.StatsChangedByItems.TryGetValue(id, out value)) ? value : 0;
            var vitals = new[]
            {
                (Name: "life", life.Health.Total, Stat: Stat(GameStats.maximum_life)),
                (Name: "mana", life.Mana.Total, Stat: Stat(GameStats.maximum_mana)),
                (Name: "energy shield", life.EnergyShield.Total, Stat: Stat(GameStats.maximum_energy_shield)),
            };
            if (vitals.All(v => v.Stat == 0))
            {
                return NotChecked("the stats do not list any maximum");
            }

            var wrong = vitals.Where(v => v.Stat != 0 && v.Total != v.Stat).Select(v => $"{v.Name} reads {v.Total}, the stats say {v.Stat}").ToList();
            return wrong.Count == 0
                ? Ok(string.Join(", ", vitals.Select(v => $"{v.Name} {v.Total}")))
                : Broken($"{string.Join("; ", wrong)}. To search for the position, enter the values under Recovery hints, or start the check with --life, --mana and --es");
        }

        private static OffsetCheck CheckXp(uint expected)
        {
            if (!Parts().Area.Player.TryGetComponent<Player>(out var component))
            {
                return NotChecked("needs the character");
            }

            var offset = OffsetOf(typeof(PlayerOffsets), nameof(PlayerOffsets.Xp));
            var xp = unchecked((uint)component.Xp);
            if (expected == 0)
            {
                return NotChecked($"reads {xp:N0}. Hover the XP bar in the game and enter Current Exp under Recovery hints, or start the check with --xp");
            }

            // Leave room for XP gained since the value was typed in.
            bool IsMatch(uint value) => value >= expected && value - expected <= expected / 50;
            if (IsMatch(xp))
            {
                return Ok($"+0x{offset:X}, {xp:N0}");
            }

            const int first = 0x180;
            var values = Core.Process.Handle.ReadMemoryArray<uint>(component.Address + first, 0x180 / 4);
            var found = Enumerable.Range(0, values.Length).Where(i => IsMatch(values[i])).Select(i => first + (i * 4)).ToList();
            return Broken(OffsetProbe.Moved($"+0x{offset:X} (reads {xp:N0})", offset, found));
        }

        private static OffsetCheck CheckMouseOver()
        {
            var entity = Core.States.InGameStateObject.MouseOverEntity;
            return entity.Address != IntPtr.Zero && entity.Path.StartsWith("Metadata/", StringComparison.Ordinal)
                ? Ok(entity.Path)
                : NotChecked("run the sweep while hovering a monster, a chest or an NPC");
        }

        /// <summary>The large map rests 20 units above the middle, at a zoom close to 0.5.</summary>
        private static OffsetCheck CheckMap()
        {
            var window = OffsetProbe.Window(
                string.Empty, OffsetOf(typeof(ImportantUiElementsOffsets), nameof(ImportantUiElementsOffsets.MapParentPtr)), new WindowShape(4, Vector2.Zero, true, 1));
            var map = Core.States.InGameStateObject.GameUi.LargeMap;
            if (map.Address != IntPtr.Zero && map.DefaultShift == new Vector2(0f, -20f) && map.Zoom is > 0.05f and < 10f)
            {
                return Ok(window.Detail);
            }

            // The window slots are searched for an element whose first child has the large map's resting position.
            var gameUi = Core.States.InGameStateObject.GameUi.Address;
            var shift = OffsetOf(typeof(MapUiElementOffset), nameof(MapUiElementOffset.DefaultShift));
            var found = Enumerable.Range(0, 0x1100 / 8).Select(i => 0x300 + (i * 8)).Where(slot =>
                Core.Process.Handle.TryReadMemory<IntPtr>(gameUi + slot, out var parent) &&
                Core.Process.Handle.TryReadMemory<UiElementBaseOffset>(parent, out var element) && element.Self == parent &&
                element.ChildrensPtr.TotalElements(IntPtr.Size) is >= 2 and < 50 &&
                Core.Process.Handle.TryReadMemory<IntPtr>(element.ChildrensPtr.First, out var child) &&
                Core.Process.Handle.TryReadMemory<Vector2>(child + shift, out var rest) && rest == new Vector2(0f, -20f)).ToList();
            var offset = OffsetOf(typeof(ImportantUiElementsOffsets), nameof(ImportantUiElementsOffsets.MapParentPtr));
            return Broken(OffsetProbe.Moved($"GameUi +0x{offset:X}", offset, found) + (found.Count == 0 ? $", or the map element changed (default shift +0x{shift:X})" : string.Empty));
        }

        /// <summary>Both windows have the same shape, so they are checked together and can only be told apart by their order.</summary>
        private static OffsetCheck CheckGemcutting()
        {
            var shape = new WindowShape(8, new Vector2(1020f, 1200f), false, 3);
            var skill = OffsetProbe.Window(string.Empty, OffsetOf(typeof(ImportantUiElementsOffsets), nameof(ImportantUiElementsOffsets.GemcuttingPtr)), shape);
            var support = OffsetProbe.Window(string.Empty, OffsetOf(typeof(ImportantUiElementsOffsets), nameof(ImportantUiElementsOffsets.SupportGemcuttingPtr)), shape);
            return skill.Status == OffsetCheckStatus.Ok && support.Status == OffsetCheckStatus.Ok
                ? Ok($"{skill.Detail}, {support.Detail}")
                : Broken($"skill: {skill.Detail}; support: {support.Detail}");
        }

        private static List<int> FindPointer(IntPtr address, int length, IntPtr value)
        {
            var values = Core.Process.Handle.ReadMemoryArray<IntPtr>(address, length / 8);
            return Enumerable.Range(0, values.Length).Where(i => values[i] == value).Select(i => i * 8).ToList();
        }

        private readonly record struct InGameStateParts(AreaInstance Area, WorldData World);
    }
}
