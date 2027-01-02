namespace GameHelper.RemoteObjects.Components
{
    using GameOffsets.Natives;
    using GameOffsets.Objects.Components;
    using ImGuiNET;
    using System;
    using System.Collections.Generic;

    public class StateMachine : ComponentBase
    {
        public StateMachine(IntPtr address) : base(address) { }

        private const int StateStructSize = 0xC0;

        public IReadOnlyList<StateMachineState> States { get; private set; } = [];

        internal override void ToImGui()
        {
            base.ToImGui();
            ImGui.Text($"State Count: {States.Count}");
            for (int i = 0; i < States.Count; i++)
            {
                var state = States[i];
                ImGui.Text($"State[{i}]: Name='{state.Name}', Value={state.Value}");
            }
        }

        private const int MaxStateMachineStates = 256;

        protected override void UpdateData(bool hasAddressChanged)
        {
            var reader = Core.Process.Handle;
            var data = reader.ReadMemory<StateMachineComponentOffsets>(this.Address);
            this.OwnerEntityAddress = data.Header.EntityPtr;

            var stateValues = reader.ReadStdVector<long>(data.StatesValues);
            var statesCount = stateValues.Length;
            if (statesCount > MaxStateMachineStates)
            {
                Console.WriteLine($"[StateMachine] Suspicious state count {statesCount} at 0x{this.Address.ToInt64():X}; capping to {MaxStateMachineStates} (audit F-120).");
                statesCount = MaxStateMachineStates;
            }

            var statesPtr = reader.ReadMemory<IntPtr>(data.StatesPtr + 0x10);
            if (statesPtr == IntPtr.Zero)
            {
                this.States = [];
                return;
            }

            var statesList = new List<StateMachineState>(statesCount);
            for (var i = 0; i < statesCount; i++)
            {
                var stateNameAddr = statesPtr + i * StateStructSize;
                var nativeContainer = reader.ReadMemory<StdString>(stateNameAddr);
                var stateName = reader.ReadStdString(nativeContainer);
                statesList.Add(new StateMachineState(stateName, stateValues[i]));
            }

            this.States = statesList;
        }

        // Offsets for resolving the authoritative socket/hole count from the RuneStation object
        // that listens on this StateMachine (the "sockets" state caps at the model's 6 physical
        // socket props and under-reports recipes that use more, e.g. 7-hole Transcendent Alloy).
        private const int ListenerVectorOffset = 0x20;  // SM + 0x20 : std::vector<listener*> {begin,end,cap}
        private const int StationFromListener = 0xA0;    // station = *(node) - 0xA0
        private const int StationDeviceBackPtr = 0x10;   // station + 0x10 : back-ptr to device entity
        private const int StationAnchorRef = 0x28;       // station + 0x28 : Expedition2Runes row (0 = unique)
        private const int StationAnchorHolder = 0x30;    // station + 0x30 : holder; +0x28 -> table StdVector
        private const int StationSocketCount = 0x38;     // station + 0x38 : int socket/hole count
        private const int StationAnchorPos = 0x3C;       // station + 0x3C : int anchor hole index
        private const int StationRecipeRef = 0x60;       // station + 0x60 : Expedition2Recipes row, 0 until the player inscribed one

        // The Expedition2Runes row width changes between patches (0x68 in 0.5, 0x7C in 1.0), so it is
        // derived from the table span over the fixed row count instead of hardcoded (POE2Radar v0.20.2).
        private const int StationRuneRows = 34;
        private const int StationRuneMinStride = 0x30;
        private const int StationRuneMaxStride = 0x180;

        /// <summary>
        ///     Hole count and anchor rune of the RuneStation listening on this component.
        ///     <see cref="AnchorIndex"/> is -1 when the row could not be decoded.
        ///     <see cref="IsUnique"/> is the anchor-less station (row pointer is null).
        /// </summary>
        public readonly struct RuneStationRead
        {
            public int HoleCount { get; init; }

            public int AnchorIndex { get; init; }

            public int AnchorPosition { get; init; }

            public bool IsUnique { get; init; }
        }

        /// <summary>
        ///     Attempts to read the authoritative socket/hole count from the RuneStation object
        ///     that listens on this StateMachine. Walks the listener vector at SM + 0x20, resolves
        ///     each listener back to its station (station = *(node) - 0xA0), and verifies the
        ///     station's device back-pointer (station + 0x10) matches this component's owner entity
        ///     before reading the count at station + 0x38. Works out of the network bubble since the
        ///     station persists. Callers should fall back to the "sockets" state if this returns false.
        /// </summary>
        /// <param name="count">The resolved socket/hole count, when found.</param>
        /// <returns>True if a matching RuneStation was resolved; otherwise false.</returns>
        public bool TryGetRuneStationSocketCount(out int count)
        {
            count = 0;
            if (!this.TryResolveRuneStation(out var station))
            {
                return false;
            }

            count = Core.Process.Handle.ReadMemory<int>(station + StationSocketCount);
            return true;
        }

        /// <summary>
        ///     Reads hole count plus the anchor rune from the same verified RuneStation
        ///     <see cref="TryGetRuneStationSocketCount"/> uses. A null anchor row is the
        ///     anchor-less unique station. A row that does not land on the rune table
        ///     leaves <see cref="RuneStationRead.AnchorIndex"/> at -1.
        /// </summary>
        public bool TryReadRuneStation(out RuneStationRead info)
        {
            info = default;
            if (!this.TryResolveRuneStation(out var station))
            {
                return false;
            }

            var reader = Core.Process.Handle;
            var holes = reader.ReadMemory<int>(station + StationSocketCount);
            if (holes is <= 0 or > 16)
            {
                return false;
            }

            var pos = reader.ReadMemory<int>(station + StationAnchorPos);
            var row = reader.ReadMemory<IntPtr>(station + StationAnchorRef);
            if (row == IntPtr.Zero)
            {
                info = new RuneStationRead { HoleCount = holes, AnchorIndex = -1, AnchorPosition = -1, IsUnique = true };
                return true;
            }

            if (pos < 0 || pos >= holes)
            {
                info = new RuneStationRead { HoleCount = holes, AnchorIndex = -1, AnchorPosition = -1, IsUnique = false };
                return true;
            }

            var idx = -1;
            var holder = reader.ReadMemory<IntPtr>(station + StationAnchorHolder);
            if (holder != IntPtr.Zero)
            {
                var tablePtr = reader.ReadMemory<IntPtr>(holder + StationAnchorRef);
                if (tablePtr != IntPtr.Zero && reader.TryReadMemory<StdVector>(tablePtr, out var table))
                {
                    var tableBase = table.First.ToInt64();
                    var span = table.Last.ToInt64() - tableBase;
                    var stride = span / StationRuneRows;
                    var delta = row.ToInt64() - tableBase;
                    if (tableBase != 0 && table.End.ToInt64() >= table.Last.ToInt64() &&
                        span > 0 && span % StationRuneRows == 0 &&
                        stride is >= StationRuneMinStride and <= StationRuneMaxStride &&
                        delta >= 0 && delta < span && delta % stride == 0)
                    {
                        idx = (int)(delta / stride);
                    }
                }
            }

            info = new RuneStationRead { HoleCount = holes, AnchorIndex = idx, AnchorPosition = pos, IsUnique = false };
            return true;
        }

        /// <summary>
        ///     Reads which recipe the player inscribed at the RuneStation that listens on this component.
        /// </summary>
        /// <param name="recipe">Id column of Expedition2Recipes.dat, for example "3SlotExaltedOrb2".</param>
        /// <returns>True when a recipe was inscribed.</returns>
        public bool TryReadRuneRecipe(out string recipe)
        {
            recipe = string.Empty;
            var reader = Core.Process.Handle;
            if (this.TryResolveRuneStation(out var station) &&
                reader.TryReadMemory<IntPtr>(station + StationRecipeRef, out var row) && row != IntPtr.Zero &&
                reader.TryReadMemory<IntPtr>(row, out var id) && id != IntPtr.Zero)
            {
                recipe = reader.ReadUnicodeString(id);
            }

            return recipe.Length > 0;
        }

        private bool TryResolveRuneStation(out IntPtr station)
        {
            station = IntPtr.Zero;
            if (this.Address == IntPtr.Zero || this.OwnerEntityAddress == IntPtr.Zero)
            {
                return false;
            }

            var reader = Core.Process.Handle;
            var listeners = reader.ReadMemory<StdVector>(this.Address + ListenerVectorOffset);
            var nodes = reader.ReadStdVector<long>(listeners);
            foreach (var nodeValue in nodes)
            {
                if (nodeValue == 0)
                {
                    continue;
                }

                var sub = reader.ReadMemory<IntPtr>(new IntPtr(nodeValue));
                if (sub == IntPtr.Zero)
                {
                    continue;
                }

                var candidate = sub - StationFromListener;
                var deviceBackPtr = reader.ReadMemory<IntPtr>(candidate + StationDeviceBackPtr);
                if (deviceBackPtr != this.OwnerEntityAddress)
                {
                    continue;
                }

                station = candidate;
                return true;
            }

            return false;
        }
    }

    public class StateMachineState(string name, long value)
    {
        public string Name { get; } = name;
        public long Value { get; } = value;

        public override string ToString() => $"{Name}: {Value}";
    }
}

