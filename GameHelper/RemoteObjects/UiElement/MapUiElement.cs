// <copyright file="MiniMapUiElement.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.UiElement
{
    using System;
    using System.Numerics;
    using GameHelper.Cache;
    using GameOffsets.Natives;
    using GameOffsets.Objects.UiElement;
    using ImGuiNET;

    /// <summary>
    ///     Points to the Map UiElement.
    /// </summary>
    public class MapUiElement : UiElementBase
    {
        // A real pin list holds a few hundred markers; reject a torn or stale vector.
        private const long MaxPinBytes = 65536;

        private Vector2 defaultShift = Vector2.Zero;
        private Vector2 shift = Vector2.Zero;
        private StdVector pins;

        /// <summary>
        ///     Initializes a new instance of the <see cref="MapUiElement" /> class.
        /// </summary>
        /// <param name="address">address to the Map Ui Element of the game.</param>
        /// <param name="parents">parent cache to use for this Ui Element.</param>
        internal MapUiElement(IntPtr address, UiElementParents parents)
            : base(address, parents) { }

        /// <summary>
        ///     Gets the value indicating how much map has shifted.
        /// </summary>
        public Vector2 Shift => this.shift;

        /// <summary>
        ///     Gets the value indicating shifted amount at rest (default).
        /// </summary>
        public Vector2 DefaultShift => this.defaultShift;

        /// <summary>
        ///     Gets the value indicating amount of zoom in the Map.
        ///     Normally values are between 0.5f  - 1.5f.
        /// </summary>
        public float Zoom { get; private set; } = 0.5f;

        /// <summary>
        ///     Reads the native markers drawn on this map. Positions are world coordinates.
        /// </summary>
        /// <returns>The map pins, or an empty array when the pin vector is not readable.</returns>
        public MapPinOffset[] ReadPins()
        {
            var bytes = this.pins.Last.ToInt64() - this.pins.First.ToInt64();
            if (this.pins.First == IntPtr.Zero || bytes <= 0 || bytes > MaxPinBytes ||
                this.pins.End.ToInt64() < this.pins.Last.ToInt64())
            {
                return [];
            }

            return Core.Process.Handle.ReadStdVector<MapPinOffset>(this.pins);
        }

        /// <summary>
        ///     Converts the <see cref="LargeMapUiElement" /> class data to ImGui.
        /// </summary>
        internal override void ToImGui()
        {
            base.ToImGui();
            ImGui.Text($"Shift {this.shift}");
            ImGui.Text($"Default Shift {this.defaultShift}");
            ImGui.Text($"Zoom {this.Zoom}");
        }

        /// <inheritdoc />
        protected override void CleanUpData()
        {
            base.CleanUpData();
            this.shift = default;
            this.defaultShift = default;
            this.Zoom = 0.5f;
            this.pins = default;
        }

        /// <inheritdoc />
        protected override void UpdateData(bool hasAddressChanged)
        {
            var data = Core.Process.Handle.ReadMemory<MapUiElementOffset>(this.Address);
            this.UpdateData(data.UiElementBase, hasAddressChanged);
            this.shift.X = data.Shift.X;
            this.shift.Y = data.Shift.Y;

            this.defaultShift.X = data.DefaultShift.X;
            this.defaultShift.Y = data.DefaultShift.Y;

            this.Zoom = data.Zoom;
            this.pins = data.Pins;

        }
    }
}