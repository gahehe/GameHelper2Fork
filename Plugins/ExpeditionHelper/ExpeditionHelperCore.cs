// <copyright file="ExpeditionHelperCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using ClickableTransparentOverlay.Win32;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.Utils;
    using ImGuiNET;
    using Newtonsoft.Json;

    /// <summary>Calculates and marks where to place the explosives of an expedition.</summary>
    public sealed class ExpeditionHelperCore : PCore<ExpeditionHelperSettings>
    {
        private const int ReadIntervalMs = 250;
        private const int MessageMs = 8000;

        // How much more the preferred kinds count with a strategy.
        private const float PreferredFactor = 4f;

        // The map has to be searched this far around the expedition for ways around obstacles.
        private const float TerrainMargin = 100f;

        private static readonly Dictionary<ExpeditionKind, (string Name, float Value)> Kinds = new()
        {
            [ExpeditionKind.Monsters] = ("Monsters (small flag)", 1f),
            [ExpeditionKind.Elite] = ("Elite monsters (large flag)", 4f),
            [ExpeditionKind.CommonChest] = ("Common chest (signpost)", 4f),
            [ExpeditionKind.UncommonChest] = ("Uncommon chest", 8f),
            [ExpeditionKind.RareChest] = ("Rare chest", 15f),
            [ExpeditionKind.Chest] = ("Other chest", 4f),
            [ExpeditionKind.Remnant] = ("Runeshape without a known price", 20f),
            [ExpeditionKind.Other] = ("Unknown marker", 1f),
        };

        private CancellationTokenSource cancel = new();
        private ExpeditionReader? reader;
        private string area = string.Empty;
        private bool hasExpedition;
        private long nextReadMs;
        private Task<List<RouteSummary>>? planning;
        private IReadOnlyList<PlanStep> plan = [];
        private string plannedArea = string.Empty;

        // Explosives that were placed when the route was calculated, and the first step that is still open.
        private int placedBefore;
        private int nextStep;
        private bool wasKeyDown;
        private string message = string.Empty;
        private long messageUntilMs;

        /// <summary>A route with what it digs up.</summary>
        private sealed record RouteSummary(IReadOnlyList<PlanStep> Steps, int Chests, int Monsters, int Runeshapes, float Exalted);

        private string SettingsPath => Path.Join(this.DllDirectory, "config", "settings.txt");

        /// <inheritdoc/>
        public override void OnEnable(bool isGameOpened)
        {
            this.cancel = new CancellationTokenSource();
            if (!File.Exists(this.SettingsPath))
            {
                return;
            }

            try
            {
                this.Settings = JsonConvert.DeserializeObject<ExpeditionHelperSettings>(File.ReadAllText(this.SettingsPath)) ?? new();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ExpeditionHelper] Failed to load settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void OnDisable()
        {
            // Finish the search first: it holds code of this plugin's unloadable assembly.
            this.cancel.Cancel();
            try
            {
                this.planning?.Wait();
            }
            catch (AggregateException)
            {
                // Canceled.
            }

            this.planning = null;
            this.plan = [];
            this.reader?.Dispose();
            this.reader = null;
            this.area = string.Empty;
            this.hasExpedition = false;
            this.message = string.Empty;
        }

        /// <inheritdoc/>
        public override void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(this.SettingsPath) ?? string.Empty);
                File.WriteAllText(this.SettingsPath, JsonConvert.SerializeObject(this.Settings, Formatting.Indented));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ExpeditionHelper] Failed to save settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void DrawSettings()
        {
            this.DrawStatus();
            ImGui.SetNextItemWidth(200f);
            var changed = ImGuiHelper.NonContinuousEnumComboBox(this.PluginText.Label("settings.key", "Calculate the route", "exKey"), ref this.Settings.RouteKey);
            ImGui.TextWrapped(this.PluginText.T(
                "settings.key_note",
                "Press the key near an expedition. The route stays until you press it again, set off the explosives or leave the area."));
            ImGui.TextUnformatted(this.PluginText.T("settings.strategy", "Go for:"));
            foreach (var (strategy, name) in new[]
            {
                (ExpeditionStrategy.Balanced, this.PluginText.T("strategy.balanced", "Best total")),
                (ExpeditionStrategy.Chests, this.PluginText.T("strategy.chests", "Chests first")),
                (ExpeditionStrategy.Monsters, this.PluginText.T("strategy.monsters", "Monsters first")),
            })
            {
                ImGui.SameLine();
                if (ImGui.RadioButton($"{name}##ex{strategy}", this.Settings.Strategy == strategy))
                {
                    this.Settings.Strategy = strategy;
                    changed = true;
                }
            }

            changed |= ImGui.Checkbox(this.PluginText.Label("settings.ground", "Draw the plan on the ground", "exGround"), ref this.Settings.ShowOnGround);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.map", "Draw the plan on the large map", "exMap"), ref this.Settings.ShowOnMap);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.circles", "Draw the blast circle of every explosive, not only of the next one", "exCircles"), ref this.Settings.ShowAllCircles);
            changed |= ImGui.ColorEdit4(this.PluginText.Label("settings.next_color", "Next explosive", "exNext"), ref this.Settings.NextColor, ImGuiColorEditFlags.NoInputs);
            changed |= ImGui.ColorEdit4(this.PluginText.Label("settings.later_color", "Later explosives", "exLater"), ref this.Settings.LaterColor, ImGuiColorEditFlags.NoInputs);

            if (ImGui.CollapsingHeader(this.PluginText.Title("settings.values", "What is worth digging up", "exValues"), ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.TextWrapped(this.PluginText.T(
                    "settings.values_note",
                    "The route looks for the highest total. A runeshape counts with the price of its inscribed reward, or of its best one. LootValue has to be enabled for that. It also improves everything dug up by the same explosive and by later ones."));
                ImGui.SetNextItemWidth(200f);
                ImGui.SliderFloat(this.PluginText.Label("settings.flag_price", "Loot of one small flag (Exalted Orbs)", "exFlag"), ref this.Settings.FlagExalted, 0.01f, 10f, "%.2f", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.AlwaysClamp);
                changed |= ImGui.IsItemDeactivatedAfterEdit();
                ImGui.SetNextItemWidth(200f);
                ImGui.SliderFloat(this.PluginText.Label("settings.runeshape_extra", "Random loot of a runeshape (Exalted Orbs)", "exExtra"), ref this.Settings.RuneshapeExtraExalted, 0f, 20f, "%.1f");
                changed |= ImGui.IsItemDeactivatedAfterEdit();
                ImGui.SetNextItemWidth(200f);
                ImGui.SliderFloat(this.PluginText.Label("settings.remnant_bonus", "More loot per runeshape (%)", "exBonus"), ref this.Settings.RemnantBonusPercent, 0f, 200f, "%.0f");
                changed |= ImGui.IsItemDeactivatedAfterEdit();
                ImGui.TextWrapped(this.PluginText.T("settings.kinds_note", "How many small flags each of these is worth:"));
                foreach (var (kind, (name, _)) in Kinds)
                {
                    var value = this.ValueOf(kind);
                    ImGui.SetNextItemWidth(200f);
                    if (ImGui.SliderFloat(this.PluginText.Label($"kind.{kind}", name, $"exValue{kind}"), ref value, 0f, 20f, "%.1f"))
                    {
                        this.Settings.Values[kind] = value;
                    }

                    changed |= ImGui.IsItemDeactivatedAfterEdit();
                }

                if (ImGui.Button(this.PluginText.Label("settings.reset", "Reset values", "exReset")))
                {
                    this.Settings.Values.Clear();
                    var defaults = new ExpeditionHelperSettings();
                    this.Settings.RemnantBonusPercent = defaults.RemnantBonusPercent;
                    this.Settings.FlagExalted = defaults.FlagExalted;
                    this.Settings.RuneshapeExtraExalted = defaults.RuneshapeExtraExalted;
                    changed = true;
                }
            }

            if (changed)
            {
                this.SaveSettings();
            }
        }

        /// <inheritdoc/>
        public override IEnumerable<OffsetCheck> CheckOffsets()
        {
            yield return this.reader is { HasAreaStats: true }
                ? new OffsetCheck("Bonuses of the area", OffsetCheckStatus.Ok, $"blast radius {this.reader.Radius:0.#}, fuse {this.reader.Range:0.#}")
                : new OffsetCheck("Bonuses of the area", OffsetCheckStatus.NotChecked, "run the sweep in a map");
            this.Read(withPrices: true);
            var runeshapes = this.reader?.Markers.Where(m => m.Kind == ExpeditionKind.Remnant).ToList() ?? [];
            yield return runeshapes.Count > 0 && runeshapes.All(m => m.Reward != null)
                ? new OffsetCheck("Runeshape rewards", OffsetCheckStatus.Ok, string.Join(", ", runeshapes.Select(m => $"{m.Reward!.Count}x {m.Reward.Name} {m.Reward.Exalted:0.#} ex{(m.Reward.IsChosen ? string.Empty : " at best")}")))
                : new OffsetCheck("Runeshape rewards", OffsetCheckStatus.NotChecked, $"{runeshapes.Count} found, {runeshapes.Count(m => m.Reward != null)} with a price");
            if (this.reader == null || !this.hasExpedition || this.reader.IsDetonated)
            {
                yield return new OffsetCheck("Explosives and markers", OffsetCheckStatus.NotChecked, "run the sweep next to an expedition before it is set off");
                yield break;
            }

            yield return this.reader.Remaining is { } count
                ? new OffsetCheck("Explosives left", OffsetCheckStatus.Ok, $"{count} left, {this.reader.Explosives.Count} placed")
                : new OffsetCheck("Explosives left", OffsetCheckStatus.Broken, $"no number in the window at GameUi +0x{ExpeditionReader.ButtonWindow:X}");
            var unknown = this.reader.Markers.Count(m => m.Kind == ExpeditionKind.Other);
            yield return new OffsetCheck(
                "Expedition markers",
                unknown == 0 ? OffsetCheckStatus.Ok : OffsetCheckStatus.Broken,
                $"{this.reader.Markers.Count} found, {unknown} with an unknown model");
        }

        /// <inheritdoc/>
        public override void DrawUI()
        {
            this.Update();
            if (!IsGameOrOverlayForeground())
            {
                return;
            }

            this.DrawProgress();
            if (this.plan.Count == 0 || Core.States.InGameStateObject.GameUi.IsAnyLargePanelOpen)
            {
                return;
            }

            var current = Core.States.InGameStateObject.CurrentAreaInstance;
            if (this.Settings.ShowOnGround)
            {
                ExpeditionOverlay.DrawOnGround(current, this.plan, this.nextStep, this.reader!.Radius, this.Settings, this.PluginText);
            }

            if (this.Settings.ShowOnMap)
            {
                ExpeditionOverlay.DrawOnMap(current, this.plan, this.nextStep, this.reader!.Radius, this.Settings);
            }
        }

        private static bool IsGameOrOverlayForeground()
        {
            if (Core.Process.Foreground)
            {
                return true;
            }

            _ = GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
            return pid == Environment.ProcessId;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

        private float ValueOf(ExpeditionKind kind) => this.Settings.Values.TryGetValue(kind, out var value) ? value : Kinds[kind].Value;

        private static bool IsChest(ExpeditionKind kind) =>
            kind is ExpeditionKind.CommonChest or ExpeditionKind.UncommonChest or ExpeditionKind.RareChest or ExpeditionKind.Chest;

        /// <summary>Gives a marker its value, and more when the strategy prefers it.</summary>
        private PlanTarget ToTarget(ExpeditionMarker marker, ExpeditionStrategy strategy)
        {
            if (marker.Kind == ExpeditionKind.Remnant)
            {
                var reward = marker.Reward != null ? (float)marker.Reward.Exalted / this.Settings.FlagExalted : this.ValueOf(marker.Kind);
                return new PlanTarget(marker.Position, 0f, true, reward + (this.Settings.RuneshapeExtraExalted / this.Settings.FlagExalted));
            }

            var isPreferred = strategy switch
            {
                ExpeditionStrategy.Chests => IsChest(marker.Kind),
                ExpeditionStrategy.Monsters => marker.Kind is ExpeditionKind.Monsters or ExpeditionKind.Elite,
                _ => false,
            };
            return new PlanTarget(marker.Position, this.ValueOf(marker.Kind) * (isPreferred ? PreferredFactor : 1f), false);
        }

        private void DrawStatus()
        {
            if (this.reader == null || !this.hasExpedition)
            {
                ImGui.TextDisabled(this.PluginText.T("status.none", "No expedition found in this area yet."));
                return;
            }

            ImGui.TextUnformatted(this.PluginText.F(
                "status.found",
                "{0} markers, {1} explosives left, blast radius {2:0.#}, fuse {3:0.#}",
                this.reader.Markers.Count,
                this.reader.Remaining?.ToString() ?? "?",
                this.reader.Radius,
                this.reader.Range));
            foreach (var marker in this.reader.Markers.Where(m => m.Kind == ExpeditionKind.Remnant))
            {
                ImGui.TextUnformatted(marker.Reward is not { } reward
                    ? this.PluginText.T("status.no_price", "Runeshape: no price known")
                    : reward.IsChosen
                        ? this.PluginText.F("status.chosen", "Runeshape: {0}x {1}, {2:0.#} ex", reward.Count, reward.Name, reward.Exalted)
                        : this.PluginText.F("status.best", "Runeshape, nothing inscribed yet: up to {0}x {1}, {2:0.#} ex", reward.Count, reward.Name, reward.Exalted));
            }

            if (this.plan.Count > 0)
            {
                ImGui.TextUnformatted(this.PluginText.F("status.plan", "The route digs up {0} of them.", this.plan.Sum(step => step.Targets)));
            }
        }

        private void Update()
        {
            this.TakePlan();
            if (Environment.TickCount64 >= this.nextReadMs)
            {
                this.nextReadMs = Environment.TickCount64 + ReadIntervalMs;
                this.Read(withPrices: false);
            }

            // Read the key itself: the shared check of the overlay reports a press only to the first who asks.
            var isKeyDown = Core.Process.Foreground && Utils.IsKeyPressed(this.Settings.RouteKey);
            if (isKeyDown && !this.wasKeyDown && this.planning == null)
            {
                this.Read(withPrices: true);
                this.StartPlan();
            }

            this.wasKeyDown = isKeyDown;
        }

        /// <summary>Keeps track of the expedition, because only the part near the player is loaded.</summary>
        private void Read(bool withPrices)
        {
            if (Core.States.GameCurrentState != GameStateTypes.InGameState)
            {
                return;
            }

            if (this.reader == null || this.reader.Pid != Core.Process.Pid)
            {
                this.reader?.Dispose();
                this.reader = new ExpeditionReader(Core.Process.Pid);
                this.area = string.Empty;
            }

            var current = Core.States.InGameStateObject.CurrentAreaInstance;
            if (current.AreaHash != this.area)
            {
                this.area = current.AreaHash;
                this.reader.Reset();
                this.plan = [];
            }

            this.hasExpedition = this.reader.Update(current, withPrices);
            if (this.reader.Remaining is { } remaining)
            {
                // After taking explosives back, the route starts again with the ones that are still there.
                var placed = this.reader.Total - remaining;
                this.placedBefore = Math.Min(this.placedBefore, placed);
                this.nextStep = placed - this.placedBefore;
            }

            if (this.reader.IsDetonated)
            {
                this.plan = [];
            }
        }

        /// <summary>Starts the search for the best route.</summary>
        private void StartPlan()
        {
            var current = Core.States.InGameStateObject.CurrentAreaInstance;
            if (!this.hasExpedition || this.reader == null || this.reader.Markers.Count == 0 || current.GridWalkableData.Length == 0)
            {
                this.Show(this.PluginText.T("message.none", "No expedition near you. Go closer to its detonator."));
                return;
            }

            if (this.reader.IsDetonated)
            {
                this.Show(this.PluginText.T("message.detonated", "This expedition was already set off."));
                return;
            }

            if (this.reader.Remaining is not { } remaining)
            {
                this.Show(this.PluginText.T("message.counter", "Cannot read how many explosives are left."));
                return;
            }

            if (this.reader.HasPlaced && this.reader.Explosives.Count == 0)
            {
                this.Show(this.PluginText.T("message.far", "Go closer to your last explosive, then try again."));
                return;
            }

            // With every explosive placed, show the whole route, to compare it or to start over.
            var placed = remaining > 0 ? this.reader.Explosives.ToList() : [];
            this.placedBefore = this.reader.Total - remaining;
            this.nextStep = 0;
            remaining = remaining > 0 ? remaining : this.reader.Total;
            var start = this.reader.Detonator!.Value;
            var markers = this.reader.Markers.ToList();
            var targets = markers.Select(m => this.ToTarget(m, this.Settings.Strategy)).ToList();
            var worth = markers.Select(m => this.ToTarget(m, ExpeditionStrategy.Balanced)).ToList();
            var flagPrice = this.Settings.FlagExalted;
            var (radius, range, bonus) = (this.reader.Radius, this.reader.Range, this.Settings.RemnantBonusPercent / 100f);
            var (grid, bytesPerRow) = (current.GridWalkableData, current.TerrainMetadata.BytesPerRow);
            var token = this.cancel.Token;
            this.plan = [];
            this.message = string.Empty;
            this.plannedArea = this.area;
            this.planning = Task.Factory.StartNew(
                () =>
                {
                    // A thread of its own with the lowest priority, so the game and the overlay always go first.
                    Thread.CurrentThread.Priority = ThreadPriority.Lowest;
                    var all = targets.Select(t => t.Position).Concat(placed).Append(start).ToList();
                    var terrain = new ExpeditionTerrain(
                        grid, bytesPerRow, all.Aggregate(Vector2.Min) - new Vector2(TerrainMargin), all.Aggregate(Vector2.Max) + new Vector2(TerrainMargin));
                    var request = new PlanRequest(terrain, start, placed, remaining, targets, radius, range, bonus);
                    return ExpeditionPlanner.Plan(request, token).Select(route => Summarize(route, request with { Targets = worth }, markers, flagPrice)).ToList();
                },
                token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        private void TakePlan()
        {
            if (this.planning is not { IsCompleted: true } finished)
            {
                return;
            }

            this.planning = null;
            if (finished.Exception != null)
            {
                Console.WriteLine($"[ExpeditionHelper] Failed to plan: {finished.Exception.InnerException}");
            }

            if (!finished.IsCompletedSuccessfully || finished.Result.Count == 0)
            {
                this.Show(this.PluginText.T("message.failed", "No route found."));
            }
            else if (this.plannedArea == this.area && this.reader is { IsDetonated: false })
            {
                this.plan = finished.Result[0].Steps;
                this.Show(this.Describe(finished.Result));
            }
        }

        /// <summary>Counts what a route digs up, and what that is worth without the preference of the strategy.</summary>
        private static RouteSummary Summarize(PlanRoute route, PlanRequest request, List<ExpeditionMarker> markers, float flagPrice)
        {
            var chain = route.Steps.Select(step => step.Position).ToList();
            bool IsHit(ExpeditionMarker marker, IEnumerable<Vector2> explosives) =>
                explosives.Any(position => Vector2.Distance(position, marker.Position) <= request.Radius - ExpeditionPlanner.RadiusMargin);

            var found = markers.Where(marker => IsHit(marker, chain) && !IsHit(marker, request.Placed)).ToList();
            var radius = request.Radius - ExpeditionPlanner.RadiusMargin;
            var value = ExpeditionPlanner.ValueOf(request, request.Placed.Concat(chain), radius) - ExpeditionPlanner.ValueOf(request, request.Placed, radius);
            return new RouteSummary(
                route.Steps,
                found.Count(marker => IsChest(marker.Kind)),
                found.Count(marker => marker.Kind is ExpeditionKind.Monsters or ExpeditionKind.Elite),
                found.Count(marker => marker.Kind == ExpeditionKind.Remnant),
                value * flagPrice);
        }

        /// <summary>Names the chosen route and, when there is one, the best route with another number of runeshapes.</summary>
        private string Describe(List<RouteSummary> routes)
        {
            string Line(string key, string fallback, RouteSummary route) =>
                this.PluginText.F(key, fallback, route.Chests, route.Monsters, route.Runeshapes, route.Exalted);

            var text = Line("message.done", "Route ready: {0} chests, {1} monster flags, {2} runeshapes, about {3:0.#} ex", routes[0]);
            return routes.Count < 2 ? text : text + "\n" + Line("message.other", "Other way: {0} chests, {1} monster flags, {2} runeshapes, about {3:0.#} ex", routes[1]);
        }

        private void Show(string text)
        {
            this.message = text;
            this.messageUntilMs = Environment.TickCount64 + MessageMs;
        }

        private void DrawProgress()
        {
            if (this.planning != null)
            {
                var dots = new string('.', 1 + (int)(Environment.TickCount64 / 300 % 3));
                ExpeditionOverlay.DrawMessage(this.PluginText.T("message.busy", "Calculating the explosives route") + dots, this.Settings.LaterColor);
            }
            else if (this.message.Length > 0 && Environment.TickCount64 < this.messageUntilMs)
            {
                ExpeditionOverlay.DrawMessage(this.message, this.Settings.NextColor);
            }
        }
    }
}
