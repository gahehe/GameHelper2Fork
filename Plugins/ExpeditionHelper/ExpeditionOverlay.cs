// <copyright file="ExpeditionOverlay.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using GameHelper;
    using GameHelper.Localization;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameHelper.Utils;
    using GameOffsets.Objects.States.InGameState;
    using GameOffsets.Objects.UiElement;
    using ImGuiNET;

    /// <summary>Draws the plan.</summary>
    internal static class ExpeditionOverlay
    {
        private const double CameraAngle = 38.7 * Math.PI / 180;
        private const float LargeMapScale = 0.187812f;
        private const float WorldUnitsPerGrid = 250f / 23f;
        private const int CircleParts = 48;
        private const uint PlacedColor = 0xB0909090u;

        // The game draws its ring a little inside of what the blast reaches. Measured on a screenshot.
        private const float RingShare = 0.926f;
        private const float LinePart = 4f;

        // Farther positions are behind the camera or far off screen.
        private const float GroundDistance = 160f;

        /// <summary>Draws the spots and fuses on the ground.</summary>
        public static void DrawOnGround(AreaInstance area, IReadOnlyList<PlanStep> plan, int next, float radius, ExpeditionHelperSettings settings, PluginLocalization text)
        {
            if (!area.Player.TryGetComponent<Render>(out var render))
            {
                return;
            }

            var player = new Vector2(render.GridPosition.X, render.GridPosition.Y);
            var world = Core.States.InGameStateObject.CurrentWorldInstance;
            Vector2? Project(Vector2 position) => Vector2.Distance(position, player) > GroundDistance
                ? null
                : world.WorldToScreen(position * WorldUnitsPerGrid, HeightAt(area, position, render.TerrainHeight));

            Draw(ImGui.GetBackgroundDrawList(), plan, next, radius, settings, Project, 3f, step => step.Reward > 0f
                ? text.F("overlay.reward", "{0} targets, runeshape {1:0.#} ex", step.Targets - step.Remnants, step.Reward * settings.FlagExalted)
                : text.F("overlay.targets", "{0} targets", step.Targets));
        }

        /// <summary>Draws a short message at the top of the game window.</summary>
        public static void DrawMessage(string message, Vector4 color)
        {
            var window = Core.Process.WindowArea;
            var font = ImGui.GetFont();
            var fontSize = ImGui.GetFontSize() * 1.4f;
            var size = ImGui.CalcTextSize(message) * 1.4f;
            var position = new Vector2((window.Width - size.X) * 0.5f, window.Height * 0.14f);
            var padding = new Vector2(14f, 8f);
            var draw = ImGui.GetForegroundDrawList();
            draw.AddRectFilled(position - padding, position + size + padding, 0xD0101010u, 6f);
            draw.AddText(font, fontSize, position, ImGuiHelper.Color(color), message);
        }

        /// <summary>Draws the spots and fuses on the large map.</summary>
        public static void DrawOnMap(AreaInstance area, IReadOnlyList<PlanStep> plan, int next, float radius, ExpeditionHelperSettings settings)
        {
            var ui = Core.States.InGameStateObject.GameUi;
            var map = ui.LargeMap;
            if (!map.IsVisible || ui.WorldMapPanel.IsVisible || map.Zoom <= 0f || !area.Player.TryGetComponent<Render>(out var render))
            {
                return;
            }

            var player = new Vector2(render.GridPosition.X, render.GridPosition.Y);
            var center = map.Center + map.Shift + map.DefaultShift + new Vector2(0.6f, 0.3f);
            var resolution = UiElementBaseFuncs.BaseResolution;
            var diagonal = Math.Sqrt((resolution.X * resolution.X) + (resolution.Y * resolution.Y)) * map.Size.Y / resolution.Y;
            var scale = map.Zoom * LargeMapScale / 240f;
            var cos = (float)(diagonal * Math.Cos(CameraAngle) * scale);
            var sin = (float)(diagonal * Math.Sin(CameraAngle) * scale);
            Vector2? Project(Vector2 position)
            {
                var delta = position - player;
                var height = (HeightAt(area, position, render.TerrainHeight) - render.TerrainHeight) / WorldUnitsPerGrid;
                return center + new Vector2((delta.X - delta.Y) * cos, (height - (delta.X + delta.Y)) * sin);
            }

            Draw(ImGui.GetBackgroundDrawList(), plan, next, radius, settings, Project, 2f, _ => string.Empty);
        }

        private static void Draw(
            ImDrawListPtr draw,
            IReadOnlyList<PlanStep> plan,
            int next,
            float radius,
            ExpeditionHelperSettings settings,
            Func<Vector2, Vector2?> project,
            float thickness,
            Func<PlanStep, string> label)
        {
            // Draw the next explosive last, on top of the others.
            foreach (var i in Enumerable.Range(0, plan.Count).OrderBy(i => i == next))
            {
                var step = plan[i];
                var color = i < next ? PlacedColor : ImGuiHelper.Color(i == next ? settings.NextColor : settings.LaterColor);
                DrawLine(draw, step.Fuse, project, color, i < next ? thickness * 0.5f : thickness);
                if (i == next || (i > next && settings.ShowAllCircles))
                {
                    DrawCircle(draw, step.Position, radius * RingShare, project, color, i == next ? thickness : thickness * 0.5f);
                }

                if (project(step.Position) is not { } at)
                {
                    continue;
                }

                var number = (i + 1).ToString();
                var size = ImGui.CalcTextSize(number);
                var dot = (size.Y * 0.5f) + 4f;
                draw.AddCircleFilled(at, dot, color);
                draw.AddCircle(at, dot, 0xFF000000u, 0, 2f);
                draw.AddText(at - (size * 0.5f), 0xFF000000u, number);
                if (i >= next && label(step) is { Length: > 0 } text)
                {
                    var position = at + new Vector2(-ImGui.CalcTextSize(text).X * 0.5f, dot + 3f);
                    draw.AddText(position + Vector2.One, 0xCC000000u, text);
                    draw.AddText(position, color, text);
                }
            }
        }

        private static void DrawLine(ImDrawListPtr draw, IReadOnlyList<Vector2> corners, Func<Vector2, Vector2?> project, uint color, float thickness)
        {
            for (var i = 1; i < corners.Count; i++)
            {
                // Short parts follow the height of the ground.
                var parts = Math.Max(1, (int)(Vector2.Distance(corners[i - 1], corners[i]) / LinePart));
                for (var part = 0; part < parts; part++)
                {
                    if (project(Vector2.Lerp(corners[i - 1], corners[i], (float)part / parts)) is { } from &&
                        project(Vector2.Lerp(corners[i - 1], corners[i], (part + 1f) / parts)) is { } to)
                    {
                        draw.AddLine(from, to, color, thickness);
                    }
                }
            }
        }

        private static void DrawCircle(ImDrawListPtr draw, Vector2 center, float radius, Func<Vector2, Vector2?> project, uint color, float thickness)
        {
            Vector2? previous = null;
            for (var i = 0; i <= CircleParts; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i / CircleParts);
                var point = project(center + (new Vector2(cos, sin) * radius));
                if (previous is { } from && point is { } to)
                {
                    draw.AddLine(from, to, color, thickness);
                }

                previous = point;
            }
        }

        private static float HeightAt(AreaInstance area, Vector2 position, float fallback)
        {
            var heights = area.GridHeightData;
            var (x, y) = ((int)position.X, (int)position.Y);
            return y >= 0 && y < heights.Length && x >= 0 && x < heights[y].Length ? heights[y][x] : fallback;
        }
    }
}
