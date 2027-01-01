// <copyright file="ChaosTrialOverlay.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System;
    using System.Numerics;
    using GameHelper;
    using GameHelper.Localization;
    using GameHelper.Plugin;
    using GameHelper.Utils;
    using ImGuiNET;

    /// <summary>Draws the rings on the offer and the panel beside it.</summary>
    internal static class ChaosTrialOverlay
    {
        private static readonly Vector4 Good = new(0.45f, 0.85f, 0.45f, 1f);
        private static readonly Vector4 Warning = new(0.95f, 0.75f, 0.30f, 1f);
        private static readonly Vector4 Bad = new(0.92f, 0.38f, 0.35f, 1f);
        private static readonly Vector4 Muted = new(0.70f, 0.70f, 0.70f, 1f);
        private static readonly Vector4 Plain = new(1f, 1f, 1f, 1f);
        private static Vector2 chosenSize = new(300f, 100f);

        /// <summary>Rings each choice in the color of its rating. The safest one gets a second, white ring.</summary>
        public static void DrawMarks(TrialOffer offer, TrialVerdict[] verdicts, int best)
        {
            var draw = ImGui.GetForegroundDrawList();
            for (var i = 0; i < offer.Choices.Length; i++)
            {
                if (!PluginUiElementReflection.TryGetAbsoluteRect(new IntPtr(offer.Choices[i].Element), out var position, out var size))
                {
                    continue;
                }

                var center = position + (size / 2f);
                var radius = MathF.Min(size.X, size.Y) / 2f;
                draw.AddCircle(center, radius, ImGuiHelper.Color(ColorOf(verdicts[i].Verdict)), 48, 4f);
                if (i == best)
                {
                    draw.AddCircle(center, radius + 5f, ImGuiHelper.Color(Plain), 48, 3f);
                }
            }
        }

        /// <summary>Lists the choices from left to right with the game's description and a short reason.</summary>
        public static void DrawPanel(TrialOffer offer, TrialVerdict[] verdicts, int best, PluginLocalization text)
        {
            if (!PluginUiElementReflection.TryGetAbsoluteRect(new IntPtr(offer.Element), out var position, out var size))
            {
                return;
            }

            var fitsRight = Core.Process.WindowArea.Width - (position.X + size.X) > position.X;
            ImGui.SetNextWindowPos(
                new Vector2(fitsRight ? position.X + size.X : position.X, position.Y + (size.Y / 2f)),
                ImGuiCond.Always,
                new Vector2(fitsRight ? 0f : 1f, 0.5f));
            ImGui.SetNextWindowBgAlpha(0.88f);
            if (ImGui.Begin(
                "##ChaosTrialAdvice",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoInputs |
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
            {
                ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
                Write(Plain, text.T("panel.title", "Trial of Chaos"));
                for (var i = 0; i < verdicts.Length; i++)
                {
                    var verdict = verdicts[i];
                    ImGui.Separator();
                    Write(ColorOf(verdict.Verdict), offer.Choices[i].Modifier.Name);
                    if (i == best)
                    {
                        ImGui.SameLine();
                        Write(Plain, $"({text.T("panel.safest", "safest")})");
                    }

                    Write(Plain, offer.Choices[i].Modifier.Description);
                    Write(Muted, text.F(verdict.Key, verdict.Reason, verdict.Amount));
                    if (verdict.Replaces != null)
                    {
                        Write(Muted, text.F("panel.replaces", "replaces {0}", verdict.Replaces.Name));
                    }
                }

                ImGui.PopTextWrapPos();
            }

            ImGui.End();
        }

        /// <summary>
        ///     Lists the modifiers taken so far at the left screen edge, clear of the panels other plugins reserved.
        /// </summary>
        public static void DrawChosen(TrialModifier[] chosen, bool withDescriptions, float topPercent, PluginLocalization text)
        {
            const string id = "ChaosTrialHelper.Chosen";
            var window = Core.Process.WindowArea;
            var position = new Vector2(10f, window.Height * topPercent / 100f);
            position.Y = OverlayLayout.FindFreeTop(id, position, chosenSize, window.Height);
            ImGui.SetNextWindowPos(position);
            ImGui.SetNextWindowBgAlpha(0.7f);
            if (ImGui.Begin(
                "##ChaosTrialChosen",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoInputs |
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav |
                ImGuiWindowFlags.NoBringToFrontOnFocus))
            {
                ImGui.PushTextWrapPos(ImGui.GetFontSize() * 16f);
                Write(Muted, text.T("chosen.title", "Trial modifiers"));
                foreach (var modifier in chosen)
                {
                    Write(Warning, modifier.Name);
                    if (withDescriptions)
                    {
                        Write(Plain, modifier.Description);
                    }
                }

                ImGui.PopTextWrapPos();
                chosenSize = ImGui.GetWindowSize();
                OverlayLayout.Reserve(id, position, position + chosenSize);
            }

            ImGui.End();
        }

        private static Vector4 ColorOf(TrialRating rating) => rating switch
        {
            TrialRating.Good or TrialRating.Safe => Good,
            TrialRating.Caution => Warning,
            TrialRating.Avoid => Bad,
            _ => Muted,
        };

        /// <summary>Plain text in a color. Game text can contain '%', which ImGui.TextColored would format.</summary>
        private static void Write(Vector4 color, string value)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(value);
            ImGui.PopStyleColor();
        }
    }
}
