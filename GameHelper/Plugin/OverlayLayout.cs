// <copyright file="OverlayLayout.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Plugin
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using ImGuiNET;

    /// <summary>
    ///     Lets plugins keep their panels apart. A plugin reserves the area of a panel in each frame it
    ///     draws it, and a movable panel asks for a free place. Use it on the render thread only.
    /// </summary>
    public static class OverlayLayout
    {
        private const float Gap = 8f;

        private static readonly Dictionary<string, (Vector2 Min, Vector2 Max, int Frame)> Areas = [];

        /// <summary>
        ///     Reserves the area of a panel for this frame and the next one.
        /// </summary>
        /// <param name="id">Unique name of the panel.</param>
        /// <param name="min">Top left corner.</param>
        /// <param name="max">Bottom right corner.</param>
        public static void Reserve(string id, Vector2 min, Vector2 max) => Areas[id] = (min, max, ImGui.GetFrameCount());

        /// <summary>
        ///     Finds the top of a free place for a panel: at the wanted position or below it, otherwise above it.
        /// </summary>
        /// <param name="id">Name of the panel. Its own reserved area is ignored.</param>
        /// <param name="position">Wanted top left corner.</param>
        /// <param name="size">Size of the panel.</param>
        /// <param name="bottom">Lowest position the panel may reach.</param>
        /// <returns>The top of the free place, or the wanted one when nothing is free.</returns>
        public static float FindFreeTop(string id, Vector2 position, Vector2 size, float bottom)
        {
            // Plugins draw in turn, so a panel drawn later than this one is known from the last frame.
            var oldest = ImGui.GetFrameCount() - 1;
            var others = Areas
                .Where(area => area.Key != id && area.Value.Frame >= oldest &&
                               area.Value.Min.X < position.X + size.X && area.Value.Max.X > position.X)
                .Select(area => (Top: area.Value.Min.Y - Gap, Bottom: area.Value.Max.Y + Gap))
                .ToList();

            bool IsFree(float top) => top >= 0f && top + size.Y <= bottom && others.All(o => top + size.Y <= o.Top || top >= o.Bottom);

            if (IsFree(position.Y))
            {
                return position.Y;
            }

            var below = others.Select(o => o.Bottom).Where(top => top >= position.Y).Order().Where(IsFree).ToList();
            if (below.Count > 0)
            {
                return below[0];
            }

            var above = others.Select(o => o.Top - size.Y).Append(bottom - size.Y)
                .Where(top => top < position.Y).OrderDescending().Where(IsFree).ToList();
            return above.Count > 0 ? above[0] : position.Y;
        }
    }
}
