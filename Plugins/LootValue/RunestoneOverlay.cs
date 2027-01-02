// <copyright file="RunestoneOverlay.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace LootValue
{
    using System.Collections.Concurrent;
    using System.Numerics;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using GameOffsets.Objects.UiElement;
    using ImGuiNET;

    /// <summary>
    ///     Prices Expedition2 runestones from the live station plus <see cref="RunestoneCatalog"/>,
    ///     then draws the best rewards on the maps. The sleeping-entity scan is throttled and
    ///     off the UI thread; pricing and drawing use the published snapshot.
    /// </summary>
    internal sealed class RunestoneOverlay
    {
        private const int SleepScanMs = 2000;
        private const int MaxRewards = 3;
        private const double CameraAngle = 38.7 * Math.PI / 180;
        private const float LargeMapScaleBaseline = 0.187812f;
        private const float MiniMapZoomBaseline = 0.748f;

        private readonly object gate = new();
        private readonly RunestoneCatalog catalog = RunestoneCatalog.Load();
        private List<Sight> sleeping = new();
        private string sleepingArea = string.Empty;
        private Task? sleepingTask;
        private long nextSleepScan;
        private DateTime nextAwakeUtc = DateTime.MinValue;
        private string builtArea = string.Empty;
        private RunestoneMarker[] markers = Array.Empty<RunestoneMarker>();

        public void Draw(LootValueSettings settings)
        {
            if (!settings.ShowRunestoneLabels)
            {
                return;
            }

            if (!this.catalog.IsLoaded)
            {
                return;
            }

            var area = Core.States.InGameStateObject.CurrentAreaInstance;
            if (area.AreaHash != this.builtArea)
            {
                this.builtArea = area.AreaHash;
                this.markers = Array.Empty<RunestoneMarker>();
                lock (this.gate)
                {
                    this.sleeping = new List<Sight>();
                    this.sleepingArea = string.Empty;
                }
            }

            this.ScheduleSleepScan(area);
            if (DateTime.UtcNow >= this.nextAwakeUtc)
            {
                this.nextAwakeUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(16, settings.RescanIntervalMs));
                this.Rebuild(area, settings);
            }

            if (this.markers.Length == 0)
            {
                return;
            }

            this.DrawMapLabels(area, settings);
        }

        /// <summary>Prices the inscribed reward of a remnant, or the best one it offers when nothing is inscribed yet.</summary>
        public RewardPrice? PriceOf(Entity remnant)
        {
            var chaosPerExalted = PoeNinjaPriceFetcher.GetChaosPerExalted();
            if (chaosPerExalted <= 0 || !remnant.TryGetComponent<StateMachine>(out var machine, shouldCache: false))
            {
                return null;
            }

            RewardPrice? Price(RunestoneCatalog.Offer offer, bool isChosen) => PriceChaos(offer.Name, offer.Count) is var chaos && chaos > 0
                ? new RewardPrice(offer.Name, offer.Count, chaos / chaosPerExalted, isChosen)
                : null;

            if (machine.TryReadRuneRecipe(out var recipe))
            {
                return this.catalog.OfferOf(recipe) is { } chosen ? Price(chosen, true) : null;
            }

            return TryReadSight(remnant, out var sight)
                ? this.catalog.Offers(sight.AnchorIndex, sight.AnchorPos, sight.Holes, sight.IsUnique, Core.States.InGameStateObject.CurrentAreaInstance.CurrentAreaLevel)
                    .Select(offer => Price(offer, false)).Where(price => price != null).MaxBy(price => price!.Exalted)
                : null;
        }

        private void ScheduleSleepScan(AreaInstance area)
        {
            var now = Environment.TickCount64;
            if (now < this.nextSleepScan)
            {
                return;
            }

            if (this.sleepingTask is { IsCompleted: false })
            {
                return;
            }

            this.nextSleepScan = now + SleepScanMs;
            var hash = area.AreaHash;
            this.sleepingTask = Task.Run(() =>
            {
                var found = new ConcurrentBag<Sight>();
                try
                {
                    area.ScanSleepingEntities(
                        path => path.Contains("Expedition2Encounter", StringComparison.Ordinal),
                        (_, entity) =>
                        {
                            if (TryReadSight(entity, out var sight))
                            {
                                found.Add(sight);
                            }
                        });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[LootValue] Runestone scan failed: {ex.Message}");
                    return;
                }

                if (Core.States.InGameStateObject.CurrentAreaInstance.AreaHash != hash)
                {
                    return;
                }

                lock (this.gate)
                {
                    this.sleeping = found.ToList();
                    this.sleepingArea = hash;
                }
            });
        }

        private void Rebuild(AreaInstance area, LootValueSettings settings)
        {
            List<Sight> sleep;
            lock (this.gate)
            {
                sleep = this.sleepingArea == area.AreaHash ? this.sleeping : new List<Sight>();
            }

            var byId = new Dictionary<uint, Sight>(sleep.Count + 8);
            foreach (var sight in sleep)
            {
                byId[sight.Id] = sight;
            }

            foreach (var entity in area.AwakeEntities.Values)
            {
                if (entity.Path.IndexOf("Expedition2Encounter", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                if (TryReadSight(entity, out var sight))
                {
                    byId[sight.Id] = sight;
                }
            }

            var list = new List<RunestoneMarker>(byId.Count);
            foreach (var sight in byId.Values)
            {
                if (settings.HideCollectedRunestones && sight.Collected)
                {
                    continue;
                }

                if (!this.TryPrice(sight, area.CurrentAreaLevel, settings, out var marker))
                {
                    continue;
                }

                list.Add(marker);
            }

            list.Sort((a, b) => b.BestEx.CompareTo(a.BestEx));
            this.markers = list.ToArray();
        }

        private bool TryPrice(in Sight sight, int areaLevel, LootValueSettings settings, out RunestoneMarker marker)
        {
            marker = null!;
            var offers = this.catalog.Offers(sight.AnchorIndex, sight.AnchorPos, sight.Holes, sight.IsUnique, areaLevel);
            var byName = new Dictionary<string, RunestoneReward>(StringComparer.Ordinal);
            foreach (var offer in offers)
            {
                var chaos = PriceChaos(offer.Name, offer.Count);
                if (chaos <= 0)
                {
                    continue;
                }

                // Several recipes can give the same reward: keep the richest, then the one with fewer runes.
                if (byName.TryGetValue(offer.Name, out var known) &&
                    (chaos < known.Chaos || (chaos == known.Chaos && offer.Size >= known.Size)))
                {
                    continue;
                }

                var ex = PoeNinjaPriceFetcher.GetDisplayPrice(chaos, 1).Value;
                byName[offer.Name] = new RunestoneReward(offer.Name, ex, chaos, offer.Size);
            }

            var rewards = byName.Values.OrderByDescending(reward => reward.Ex).Take(MaxRewards).ToList();
            var best = rewards.Count > 0 ? rewards[0].Ex : 0;
            if (settings.RunestoneMinValueEx > 0 && best < settings.RunestoneMinValueEx)
            {
                return false;
            }

            var anchor = sight.IsUnique
                ? "Unique"
                : sight.AnchorIndex >= 0 ? this.catalog.RuneName(sight.AnchorIndex) : "?";
            marker = new RunestoneMarker(sight.X, sight.Y, sight.Height, sight.Holes, anchor, best, rewards);
            return true;
        }

        private static double PriceChaos(string name, int count)
        {
            var price = PoeNinjaPriceFetcher.GetPrice(name);
            if (price == null)
            {
                return 0;
            }

            return price.PriceChaos * Math.Max(1, count);
        }

        private static bool TryReadSight(Entity entity, out Sight sight)
        {
            sight = default;
            if (!entity.TryGetComponent<Render>(out var render))
            {
                return false;
            }

            if (!entity.TryGetComponent<StateMachine>(out var machine) || !machine.TryReadRuneStation(out var station))
            {
                return false;
            }

            var collected = entity.TryGetComponent<MinimapIcon>(out var icon) && icon.IsEncounterComplete();
            sight = new Sight(
                entity.Id,
                render.GridPosition.X,
                render.GridPosition.Y,
                render.TerrainHeight,
                station.HoleCount,
                station.AnchorIndex,
                station.AnchorPosition,
                station.IsUnique,
                collected);
            return true;
        }

        private void DrawMapLabels(AreaInstance area, LootValueSettings settings)
        {
            if (!area.Player.TryGetComponent<Render>(out var player))
            {
                return;
            }

            var playerGrid = new Vector2(player.GridPosition.X, player.GridPosition.Y);
            var ui = Core.States.InGameStateObject.GameUi;
            if (ui.IsAnyLargePanelOpen)
            {
                return;
            }

            var fg = ImGui.GetBackgroundDrawList();
            var font = ImGui.GetFont();
            var large = ui.LargeMap;
            if (large.IsVisible && !ui.WorldMapPanel.IsVisible)
            {
                var center = large.Center + large.Shift + large.DefaultShift + new Vector2(0.6f, 0.3f);
                this.DrawLabelsOnMap(fg, font, settings, center, Diagonal(large.Size.Y), large.Zoom * LargeMapScaleBaseline, playerGrid, player.TerrainHeight, null);
            }

            var mini = ui.MiniMap;
            if (mini.IsVisible)
            {
                var center = mini.Position + (mini.Size / 2f) + mini.DefaultShift + mini.Shift + new Vector2(-5f, 0f);
                var clip = (mini.Position, mini.Position + mini.Size);
                this.DrawLabelsOnMap(fg, font, settings, center, Diagonal(mini.Size.Y), mini.Zoom * MiniMapZoomBaseline, playerGrid, player.TerrainHeight, clip);
            }
        }

        private void DrawLabelsOnMap(
            ImDrawListPtr fg,
            ImFontPtr font,
            LootValueSettings settings,
            Vector2 center,
            double diagonal,
            float zoom,
            Vector2 playerGrid,
            float playerHeight,
            (Vector2 Min, Vector2 Max)? clip)
        {
            if (zoom <= 0 || diagonal <= 0)
            {
                return;
            }

            var mapScale = 240f / zoom;
            var cos = (float)(diagonal * Math.Cos(CameraAngle) / mapScale);
            var sin = (float)(diagonal * Math.Sin(CameraAngle) / mapScale);
            var threshold = settings.RunestoneHighlightMinEx;
            foreach (var marker in this.markers)
            {
                var delta = new Vector2(marker.X, marker.Y) - playerGrid;
                var dz = (marker.Height - playerHeight) / 10.86957f;
                var screen = center + new Vector2((delta.X - delta.Y) * cos, (dz - (delta.X + delta.Y)) * sin);
                if (clip is { } box && (screen.X < box.Min.X || screen.Y < box.Min.Y || screen.X > box.Max.X || screen.Y > box.Max.Y))
                {
                    continue;
                }

                var pos = new Vector2(screen.X + 22f, screen.Y - 8f);
                if (marker.Rewards.Count == 0)
                {
                    DrawLine(fg, font, $"{marker.Anchor} {marker.Holes}h", 0, threshold, ref pos);
                    continue;
                }

                // The clipped minimap only has room for the best reward.
                var lines = clip == null ? marker.Rewards.Count : 1;
                for (var i = 0; i < lines; i++)
                {
                    DrawLine(fg, font, FormatMapPrice(marker.Rewards[i], settings.DisplayCurrency), marker.Rewards[i].Ex, threshold, ref pos);
                }
            }
        }

        private static void DrawLine(ImDrawListPtr fg, ImFontPtr font, string text, double ex, float threshold, ref Vector2 pos)
        {
            var fontSize = ImGui.GetFontSize() * (ex >= threshold && threshold > 0 ? 1.35f : 1.15f);
            fg.AddText(font, fontSize, pos + new Vector2(1f, 1f), 0xCC000000u, text);
            fg.AddText(font, fontSize, pos, ImGui.ColorConvertFloat4ToU32(TierColor(ex, threshold)), text);
            pos.Y += fontSize;
        }

        private static string FormatMapPrice(in RunestoneReward reward, int displayCurrency)
        {
            var (value, currency) = PoeNinjaPriceFetcher.GetDisplayPrice(reward.Chaos, displayCurrency);
            return $"{LootValueCore.FormatValue(value, currency)} · {reward.Name} · {reward.Size}h";
        }

        private static Vector4 TierColor(double bestEx, float threshold)
        {
            if (bestEx <= 0 || threshold <= 0)
            {
                return Vector4.One;
            }

            if (bestEx >= threshold)
            {
                return new Vector4(0.4f, 0.88f, 0.4f, 1f);
            }

            if (bestEx >= 0.6 * threshold)
            {
                return new Vector4(0.90f, 0.78f, 0.30f, 1f);
            }

            return Vector4.One;
        }

        private static double Diagonal(float sizeY)
        {
            var baseRes = UiElementBaseFuncs.BaseResolution;
            var baseDiag = Math.Sqrt((baseRes.X * baseRes.X) + (baseRes.Y * baseRes.Y));
            return baseDiag * sizeY / baseRes.Y;
        }

        private readonly record struct Sight(
            uint Id, float X, float Y, float Height, int Holes, int AnchorIndex, int AnchorPos, bool IsUnique, bool Collected);

        private sealed class RunestoneMarker
        {
            public RunestoneMarker(float x, float y, float height, int holes, string anchor, double bestEx, List<RunestoneReward> rewards)
            {
                this.X = x;
                this.Y = y;
                this.Height = height;
                this.Holes = holes;
                this.Anchor = anchor;
                this.BestEx = bestEx;
                this.Rewards = rewards;
            }

            public float X { get; }

            public float Y { get; }

            public float Height { get; }

            public int Holes { get; }

            public string Anchor { get; }

            public double BestEx { get; }

            public List<RunestoneReward> Rewards { get; }
        }

        private readonly record struct RunestoneReward(string Name, double Ex, double Chaos, int Size);
    }
}
