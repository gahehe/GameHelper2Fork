// <copyright file="ConquerorOverlay.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using GameHelper;
    using GameHelper.Localization;
    using GameHelper.Plugin;
    using GameHelper.Utils;
    using ImGuiNET;

    /// <summary>Draws the advice panel, the swap marks, the outline labels and the recruit offers.</summary>
    internal static class ConquerorOverlay
    {
        private static readonly Vector4 Good = new(0.45f, 0.85f, 0.45f, 1f);
        private static readonly Vector4 Warning = new(0.95f, 0.75f, 0.30f, 1f);
        private static readonly Vector4 Bad = new(0.92f, 0.38f, 0.35f, 1f);
        private static readonly Vector4 Muted = new(0.70f, 0.70f, 0.70f, 1f);
        private static readonly Vector4 Plain = new(1f, 1f, 1f, 1f);

        /// <summary>Panel beside the mission window: verdict, suggested army and reasons.</summary>
        public static void DrawAdvice(
            ConquerorSnapshot snapshot, EnemyArmy enemy, ArmyAdvice? advice, BattleEstimate? current, PluginLocalization text)
        {
            var found = false;
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var element in new[] { snapshot.Mission?.Window ?? 0, snapshot.ArmyPanel })
            {
                if (element != 0 && PluginUiElementReflection.TryGetAbsoluteRect(new IntPtr(element), out var pos, out var size))
                {
                    found = true;
                    min = Vector2.Min(min, pos);
                    max = Vector2.Max(max, pos + size);
                }
            }

            if (!found)
            {
                return;
            }

            const float gap = 24f;
            var fitsRight = Core.Process.WindowArea.Width - max.X > min.X;
            ImGui.SetNextWindowPos(
                fitsRight ? new Vector2(max.X + gap, min.Y) : new Vector2(min.X - gap, min.Y),
                ImGuiCond.Always,
                fitsRight ? Vector2.Zero : new Vector2(1f, 0f));
            ImGui.SetNextWindowBgAlpha(0.88f);
            if (ImGui.Begin(
                "##ConquerorAdvice",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoInputs |
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
            {
                Write(Plain, enemy.Mission);
                if (snapshot.Status != ReadStatus.Ok)
                {
                    Write(Warning, text.T("status.none", "Army not loaded. Open your Bastion once to load it."));
                }
                else if (advice == null || current == null)
                {
                    Write(Muted, text.T("advice.working", "Working out the best army..."));
                }
                else
                {
                    DrawVerdict(advice, current, advice.Matches(snapshot.Army), text);
                    DrawArmy(advice, snapshot.Army, enemy, text);
                }
            }

            ImGui.End();
        }

        /// <summary>
        ///     Marks the army slots that do not hold the suggested troop, red when another troop is there and
        ///     yellow when it is missing or too small, and the reserve tiles still to bring in.
        /// </summary>
        public static void DrawSwaps(ConquerorSnapshot snapshot, ArmyAdvice advice, int catapult, PluginLocalization text)
        {
            var draw = ImGui.GetForegroundDrawList();
            if (catapult >= 0 && catapult < snapshot.ArmyTiles.Length &&
                TryGetRect(snapshot.ArmyTiles[catapult].Element, out var catapultMin, out _))
            {
                Label(draw, catapultMin + new Vector2(6f, 4f), Catapult(text), Muted, false);
            }

            for (var i = 0; i < snapshot.ArmyTiles.Length && i < ConquerorBattle.Slots; i++)
            {
                if (advice.IsPlaced(snapshot.Army, i) || !TryGetRect(snapshot.ArmyTiles[i].Element, out var min, out var max))
                {
                    continue;
                }

                var wanted = advice.Suggested[i];
                var isWrong = !snapshot.Army[i].IsEmpty && snapshot.Army[i].Troop != wanted.Troop;
                var color = isWrong ? Bad : Warning;
                draw.AddRect(min, max, ImGuiHelper.Color(color), 0f, ImDrawFlags.None, 3f);
                Label(draw, min + new Vector2(6f, 4f), $"{wanted.Troop!.Name} {wanted.Count}", color, false);
            }

            if (!TryGetRect(snapshot.ReserveView, out var viewMin, out var viewMax))
            {
                return;
            }

            draw.PushClipRect(viewMin, viewMax, true);
            foreach (var tile in snapshot.ReserveTiles)
            {
                var slot = tile.Troop == null ? -1 : Enumerable.Range(0, ConquerorBattle.Slots)
                    .Where(i => advice.Suggested[i].Troop == tile.Troop && !advice.IsPlaced(snapshot.Army, i))
                    .DefaultIfEmpty(-1).First();
                if (slot >= 0 && TryGetRect(tile.Element, out var min, out var max))
                {
                    draw.AddRect(min, max, ImGuiHelper.Color(Good), 0f, ImDrawFlags.None, 3f);
                    Label(draw, min + new Vector2(6f, 4f), SlotName(slot), Good, false);
                }
            }

            draw.PopClipRect();
        }

        /// <summary>Writes the wanted troop on each outline: green once it stands there.</summary>
        public static void DrawOutlines(ConquerorSnapshot snapshot, TroopStack[] wanted, ConquerorMemory memory, PluginLocalization text)
        {
            if (snapshot.Outlines.Length != ConquerorBattle.Slots || snapshot.BattleCamera == 0)
            {
                return;
            }

            var camera = memory.Read(snapshot.BattleCamera + 0xF0, 64);
            if (camera == null)
            {
                return;
            }

            var draw = ImGui.GetForegroundDrawList();
            for (var i = 0; i < ConquerorBattle.Slots; i++)
            {
                var isCatapult = i == snapshot.CatapultSlot;
                if ((wanted[i].IsEmpty && !isCatapult) || !TryProject(camera, snapshot.Outlines[i], out var screen))
                {
                    continue;
                }

                if (isCatapult)
                {
                    Label(draw, screen, Catapult(text), snapshot.Placed[i] != null ? Bad : snapshot.CatapultPlaced ? Good : Plain, true);
                    continue;
                }

                var troop = wanted[i].Troop!;
                var color = snapshot.Placed[i] == null ? Plain : snapshot.Placed[i]!.MonsterPath == troop.MonsterPath ? Good : Bad;
                Label(draw, screen, $"{troop.Name} {wanted[i].Count}", color, true);
            }
        }

        /// <summary>Writes troop, units left, total cost and units owned beside each open recruit offer.</summary>
        public static void DrawOffers(ConquerorSnapshot snapshot, PluginLocalization text)
        {
            if (snapshot.Offers.Length == 0)
            {
                return;
            }

            var markers = new List<(OpenOffer Offer, Vector2 Min, Vector2 Max)>();
            foreach (var offer in snapshot.Offers)
            {
                if (TryGetRect(offer.Marker, out var min, out var max))
                {
                    markers.Add((offer, min, max));
                }
            }

            const float gap = 8f;
            var draw = ImGui.GetForegroundDrawList();
            var taken = markers.Select(m => (m.Min, m.Max)).ToList();
            var totals = snapshot.Totals();
            foreach (var (offer, min, max) in markers)
            {
                var cost = offer.Count * offer.Price;
                var label = $"{offer.Troop.Name} x{offer.Count}\n" + (snapshot.Status == ReadStatus.Ok
                    ? text.F("offer.owned", "{0:N0} gold, {1} owned", cost, totals.GetValueOrDefault(offer.Troop))
                    : text.F("offer.cost", "{0:N0} gold", cost));

                // Markers can stand close together, so take the first side that is free.
                var size = ImGui.CalcTextSize(label);
                var middle = (min + max - size) / 2f;
                var sides = new[]
                {
                    new Vector2(max.X + gap, middle.Y),
                    new Vector2(min.X - gap - size.X, middle.Y),
                    new Vector2(middle.X, max.Y + gap),
                    new Vector2(middle.X, min.Y - gap - size.Y),
                };
                var free = Array.FindIndex(sides, p => taken.All(t =>
                    p.X >= t.Max.X || p.Y >= t.Max.Y || p.X + size.X <= t.Min.X || p.Y + size.Y <= t.Min.Y));
                var position = sides[Math.Max(free, 0)];
                taken.Add((position, position + size));
                Label(draw, position, label, Plain, false);
            }
        }

        /// <summary>Front row slots are I-1 to I-4, back row slots II-1 to II-4.</summary>
        private static string SlotName(int slot) => (slot < 4 ? "I-" : "II-") + ((slot % 4) + 1);

        /// <summary>Colored text as is. ImGui.Text and TextColored would read a "%" as a format code.</summary>
        private static void Write(Vector4 color, string text)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
        }

        private static string Catapult(PluginLocalization text) => text.T("siege.catapult", "Catapult");

        private static void DrawVerdict(ArmyAdvice advice, BattleEstimate current, bool matches, PluginLocalization text)
        {
            var (color, verdict) = advice.Judge(current) switch
            {
                ArmyVerdict.Good => (Good, text.T("verdict.good", "Your army is a good fit")),
                ArmyVerdict.CanImprove => (Warning, text.T("verdict.improve", "Your army can be improved")),
                _ => (Bad, text.T("verdict.weak", "Your army is likely to lose")),
            };
            Write(color, verdict);
            Write(Muted, Outcome(text.T("advice.current", "Current"), current, text));
            if (!matches)
            {
                Write(Muted, Outcome(text.T("advice.suggested", "Suggested"), advice.SuggestedEstimate, text));
            }

            ImGui.Separator();
        }

        private static string Outcome(string label, BattleEstimate estimate, PluginLocalization text) => estimate.Win
            ? text.F("advice.win", "{0}: win, about {1:0} power lost (estimate)", label, estimate.PowerLost)
            : text.F("advice.loss", "{0}: loss, about {1:0} enemy power left (estimate)", label, estimate.EnemyPowerLeft);

        private static void DrawArmy(ArmyAdvice advice, TroopStack[] army, EnemyArmy enemy, PluginLocalization text)
        {
            if (ImGui.BeginTable("##ConquerorArmy", 4, ImGuiTableFlags.BordersInner | ImGuiTableFlags.SizingFixedSame))
            {
                for (var i = 0; i < ConquerorBattle.Slots; i++)
                {
                    ImGui.TableNextColumn();
                    var stack = advice.Suggested[i];
                    Write(
                        !stack.IsEmpty && advice.IsPlaced(army, i) ? Good : Plain,
                        i == enemy.CatapultSlot ? Catapult(text) : stack.IsEmpty ? "-" : stack.Troop!.Name);
                    Write(Muted, stack.IsEmpty ? SlotName(i) : $"{SlotName(i)}   x{stack.Count}");
                }

                ImGui.EndTable();
            }

            ImGui.Separator();

            // Keep the reasons as wide as the table.
            var widest = advice.Suggested.Max(s => s.IsEmpty ? 0 : ImGui.CalcTextSize(s.Troop!.Name).X);
            ImGui.PushTextWrapPos(4 * (widest + (2 * ImGui.GetStyle().CellPadding.X)));
            for (var i = 0; i < ConquerorBattle.Slots; i++)
            {
                var reason = Reason(advice.Suggested, enemy.Slots, i, text);
                if (reason.Length > 0)
                {
                    Write(Muted, $"{SlotName(i)} {advice.Suggested[i].Troop!.Name}: {reason}");
                }
            }

            ImGui.PopTextWrapPos();
        }

        /// <summary>Why a troop fits its slot. Support comes first, because that is what the troop is there for.</summary>
        private static string Reason(TroopStack[] army, TroopStack[] enemy, int slot, PluginLocalization text)
        {
            if (army[slot].IsEmpty)
            {
                return string.Empty;
            }

            var troop = army[slot].Troop!;
            var others = Enumerable.Range(0, ConquerorBattle.Slots).Where(i => i != slot && !army[i].IsEmpty).ToArray();
            var adjacent = others.Where(i => ConquerorBattle.AreAdjacent(slot, i)).ToArray();
            string Names(IEnumerable<int> slots) => string.Join(", ", slots.Select(i => army[i].Troop!.Name));
            var melee = Names(adjacent.Where(i => army[i].Troop!.Is(TroopTags.Melee)));
            if (melee.Length > 0 && troop.Has(TroopTraits.EmpowersMeleeWithFire))
            {
                return text.F("reason.fire", "gives fire damage to {0}", melee);
            }

            if (melee.Length > 0 && troop.Has(TroopTraits.EmpowersWithLightning))
            {
                return text.F("reason.lightning", "gives lightning damage to {0}", melee);
            }

            if (adjacent.Length > 0 && troop.Has(TroopTraits.BuffAlliedLife))
            {
                return text.F("reason.life", "gives 50% more life to {0}", Names(adjacent));
            }

            var aligned = others.Where(i => ConquerorBattle.AreAligned(slot, i)).ToArray();
            if (aligned.Length > 0 && troop.Has(TroopTraits.MotivatingPercent))
            {
                return text.F("reason.damage", "gives 50% more damage to {0}", Names(aligned));
            }

            var lane = new[] { enemy[slot % 4], enemy[(slot % 4) + 4] }.Where(s => !s.IsEmpty).Select(s => s.Troop!).ToArray();
            var strong = lane.Where(t => ConquerorBattle.Matchup(troop, t) >= (troop.Has(TroopTraits.HitsTwice) ? 4 : 2))
                .Select(t => t.Name).Distinct().ToArray();
            if (strong.Length > 0)
            {
                return text.F("reason.strong", "strong against {0}", string.Join(", ", strong));
            }

            return troop.Has(TroopTraits.BlocksRanged) && lane.Any(t => t.Is(TroopTags.Ranged))
                ? text.T("reason.blocks", "blocks ranged attacks in this lane")
                : string.Empty;
        }

        private static bool TryGetRect(long element, out Vector2 min, out Vector2 max)
        {
            var ok = PluginUiElementReflection.TryGetAbsoluteRect(new IntPtr(element), out min, out var size);
            max = min + size;
            return ok;
        }

        private static bool TryProject(byte[] camera, Vector3 world, out Vector2 screen)
        {
            float M(int row, int column) => BitConverter.ToSingle(camera, ((row * 4) + column) * 4);
            float Column(int c) => (world.X * M(0, c)) + (world.Y * M(1, c)) + (world.Z * M(2, c)) + M(3, c);
            var w = Column(3);
            var window = Core.Process.WindowArea;
            screen = new Vector2(((Column(0) / w) + 1f) * window.Width / 2f, (1f - (Column(1) / w)) * window.Height / 2f);
            return float.IsFinite(screen.X) && float.IsFinite(screen.Y) &&
                   screen.X > 0 && screen.Y > 0 && screen.X < window.Width && screen.Y < window.Height;
        }

        private static void Label(ImDrawListPtr draw, Vector2 position, string label, Vector4 color, bool centered)
        {
            var size = ImGui.CalcTextSize(label);
            if (centered)
            {
                position -= size / 2f;
            }

            var padding = new Vector2(5f, 2f);
            draw.AddRectFilled(position - padding, position + size + padding, 0xC0000000, 3f);
            draw.AddText(position, ImGuiHelper.Color(color), label);
        }
    }
}
