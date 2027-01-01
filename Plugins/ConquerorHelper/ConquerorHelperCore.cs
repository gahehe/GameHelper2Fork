// <copyright file="ConquerorHelperCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using GameHelper;
    using GameHelper.Plugin;
    using ImGuiNET;
    using Newtonsoft.Json;

    /// <summary>Suggests which troops to bring to a Conqueror battle and where to place them.</summary>
    public sealed class ConquerorHelperCore : PCore<ConquerorHelperSettings>
    {
        private const int ReadIntervalMs = 250;

        private readonly ConquerorAdvisor armyAdvisor = new();
        private readonly ConquerorAdvisor battleAdvisor = new();
        private CancellationTokenSource cancel = new();
        private ConquerorReader? reader;
        private Task<ConquerorSnapshot>? readTask;
        private ConquerorSnapshot snapshot = new();
        private ConquerorBattleLog? battleLog;
        private EnemyArmy? lastMission;
        private string lastError = string.Empty;
        private long nextReadMs;
        private bool isSuggestionLocked;
        private (ConquerorSnapshot? Snapshot, ArmyAdvice? Advice, BattleEstimate? Estimate) current;

        private string SettingsPath => Path.Join(this.DllDirectory, "config", "settings.txt");

        /// <inheritdoc/>
        public override void OnEnable(bool isGameOpened)
        {
            this.cancel = new CancellationTokenSource();
            this.battleLog = new ConquerorBattleLog(Path.Join(this.DllDirectory, "config", "battles.jsonl"));
            if (!File.Exists(this.SettingsPath))
            {
                return;
            }

            try
            {
                this.Settings = JsonConvert.DeserializeObject<ConquerorHelperSettings>(File.ReadAllText(this.SettingsPath)) ?? new();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ConquerorHelper] Failed to load settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void OnDisable()
        {
            // Finish the workers first: they hold code of this plugin's unloadable assembly.
            this.cancel.Cancel();
            this.armyAdvisor.Stop();
            this.battleAdvisor.Stop();
            this.CloseReader();
            this.snapshot = new();
            this.lastMission = null;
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
                Console.WriteLine($"[ConquerorHelper] Failed to save settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void DrawSettings()
        {
            var changed = false;
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.advice", "Show army advice on missions", "chAdvice"), ref this.Settings.ShowAdvice);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.swaps", "Mark swaps on the army panel", "chSwaps"), ref this.Settings.ShowSwaps);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.outlines", "Label the battlefield outlines", "chOutlines"), ref this.Settings.ShowOutlineLabels);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.offers", "Label open recruit offers on the world map", "chOffers"), ref this.Settings.ShowOffers);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.log", "Log battles", "chLog"), ref this.Settings.LogBattles);
            if (changed)
            {
                this.SaveSettings();
            }

            ImGui.TextWrapped(this.PluginText.T(
                "settings.log_note",
                "Losses are estimates. The battle log (config/battles.jsonl) compares them with your real losses."));
            ImGui.Separator();
            ImGui.Text(this.snapshot.Status switch
            {
                ReadStatus.Ok => this.PluginText.F("status.ok", "Army found. Supplies: {0}", this.snapshot.Supplies),
                ReadStatus.OffsetsChanged => this.PluginText.T("status.offsets", "Army data has changed. The plugin's offsets need updating."),
                _ => this.PluginText.T("status.none", "Army not loaded. Open your Bastion once to load it."),
            });
            if (this.battleLog?.LastEntry.Length > 0)
            {
                ImGui.Text(this.PluginText.F("status.last_battle", "Last battle, power lost / estimate: {0}", this.battleLog.LastEntry));
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("settings.live", "Live data", "chLive")))
            {
                DrawStacks(this.PluginText.T("live.army", "Army"), this.snapshot.Army);
                DrawStacks(this.PluginText.T("live.reserve", "Reserve"), this.snapshot.Reserve);
                var enemy = this.snapshot.BattleEnemy ?? this.lastMission;
                DrawStacks(this.PluginText.T("live.enemy", "Enemy") + (enemy == null ? string.Empty : ": " + enemy.Mission), enemy?.Slots ?? []);
                ImGui.Text(this.PluginText.F("live.outlines", "Battlefield outlines: {0}", this.snapshot.Outlines.Length));
            }
        }

        /// <inheritdoc/>
        public override IEnumerable<OffsetCheck> CheckOffsets()
        {
            yield return OffsetProbe.Window("World map window", ConquerorReader.WorldMap, new WindowShape(18, new Vector2(3008f, 1600f), false, 0, 5));
            yield return OffsetProbe.Window("Army window", ConquerorReader.ArmyPanel, new WindowShape(1, new Vector2(1395f, 640f)));
            yield return OffsetProbe.Window("Battlefield window", ConquerorReader.BattlefieldPanel, new WindowShape(9, new Vector2(2560f, 1600f)));
            yield return this.snapshot.Status switch
            {
                ReadStatus.Ok => new OffsetCheck("Army and reserves", OffsetCheckStatus.Ok, $"{this.snapshot.Reserve.Length} reserve stacks"),
                ReadStatus.OffsetsChanged => new OffsetCheck("Army and reserves", OffsetCheckStatus.Broken, "the army was found but cannot be read"),
                _ => new OffsetCheck("Army and reserves", OffsetCheckStatus.NotChecked, "open your Bastion once"),
            };
            yield return this.reader?.LoadedOffers switch
            {
                null or -1 => new OffsetCheck("Recruit offers", OffsetCheckStatus.NotChecked, "open the missions map once"),
                0 => new OffsetCheck("Recruit offers", OffsetCheckStatus.Broken, "no offer could be read from ConquerorsRecruits.dat"),
                var count => new OffsetCheck("Recruit offers", OffsetCheckStatus.Ok, $"{count} offers"),
            };
        }

        /// <inheritdoc/>
        public override void DrawUI()
        {
            this.UpdateSnapshot();
            this.lastMission = this.snapshot.Mission ?? this.lastMission;
            if (!IsGameOrOverlayForeground())
            {
                return;
            }

            if (this.Settings.ShowOffers)
            {
                ConquerorOverlay.DrawOffers(this.snapshot, this.PluginText);
            }

            if (this.snapshot.Status != ReadStatus.Ok)
            {
                if (this.Settings.ShowAdvice && this.snapshot.Mission != null)
                {
                    ConquerorOverlay.DrawAdvice(this.snapshot, this.snapshot.Mission, null, null, this.PluginText);
                }

                return;
            }

            this.isSuggestionLocked &= this.snapshot.ArmyPanel != 0;
            if (this.snapshot.Battlefield)
            {
                this.DrawBattlefield();
                return;
            }

            // The army panel can cover the mission window, so keep advising for the last one opened.
            if (this.lastMission == null || (this.snapshot.Mission == null && this.snapshot.ArmyPanel == 0))
            {
                return;
            }

            var advice = this.armyAdvisor.Get(
                this.snapshot.Army, this.snapshot.Pool(), this.lastMission.Slots, this.lastMission.CatapultSlot, this.isSuggestionLocked, this.cancel.Token);

            // A troop being dragged is in neither list for a moment, so ignore the totals until the panel closes.
            this.isSuggestionLocked |= advice != null && this.snapshot.ArmyPanel != 0;
            if (!ReferenceEquals(this.current.Snapshot, this.snapshot) || !ReferenceEquals(this.current.Advice, advice))
            {
                this.current = (this.snapshot, advice, advice?.Estimate(this.snapshot.Army));
            }

            if (this.Settings.ShowAdvice)
            {
                ConquerorOverlay.DrawAdvice(this.snapshot, this.lastMission, advice, this.current.Estimate, this.PluginText);
            }

            if (this.Settings.ShowSwaps && advice != null && this.snapshot.ArmyPanel != 0)
            {
                ConquerorOverlay.DrawSwaps(this.snapshot, advice, this.lastMission.CatapultSlot, this.PluginText);
            }
        }

        private static bool IsGameOrOverlayForeground()
        {
            if (Core.Process.Foreground)
            {
                return true;
            }

            _ = GetWindowThreadProcessId(GetForegroundWindow(), out var processId);
            return processId == Environment.ProcessId;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        private static void DrawStacks(string title, TroopStack[] stacks)
        {
            ImGui.Text(title);
            foreach (var stack in stacks.Where(s => !s.IsEmpty))
            {
                ImGui.BulletText($"{stack.Troop!.Name} x{stack.Count}");
            }
        }

        private void DrawBattlefield()
        {
            if (!this.Settings.ShowOutlineLabels || this.reader == null)
            {
                return;
            }

            // An army set up as suggested keeps that layout. Otherwise only its order can still change.
            var army = this.snapshot.Army;
            var enemy = this.snapshot.BattleEnemy;
            var slot = this.snapshot.CatapultSlot;
            var advice = enemy == null ? null : this.armyAdvisor.Find(enemy.Slots, slot);
            var layout = enemy == null || advice?.Matches(army) == true
                ? army
                : this.battleAdvisor.Get(army, null, enemy.Slots, slot, false, this.cancel.Token)?.Suggested;
            if (layout != null)
            {
                ConquerorOverlay.DrawOutlines(this.snapshot, layout, this.reader.Memory, this.PluginText);
            }
        }

        /// <summary>Collects a finished read and starts the next one on a worker thread.</summary>
        private void UpdateSnapshot()
        {
            if (this.readTask is { IsCompleted: false })
            {
                return;
            }

            if (this.readTask != null)
            {
                if (this.readTask.IsCompletedSuccessfully)
                {
                    this.snapshot = this.readTask.Result;
                    this.lastError = string.Empty;
                    if (this.Settings.LogBattles)
                    {
                        this.battleLog?.Update(this.snapshot);
                    }
                }
                else if (this.lastError != (this.lastError = this.readTask.Exception?.InnerException?.Message ?? string.Empty))
                {
                    Console.WriteLine($"[ConquerorHelper] Read failed: {this.readTask.Exception?.InnerException}");
                }

                this.readTask = null;
            }

            if (Environment.TickCount64 < this.nextReadMs)
            {
                return;
            }

            this.nextReadMs = Environment.TickCount64 + ReadIntervalMs;
            var pid = Core.Process.Pid;
            if (this.reader?.Pid != pid)
            {
                this.CloseReader();
                this.reader = pid == 0 ? null : new ConquerorReader(pid);
            }

            var state = Core.States.InGameStateObject;
            var gameUi = state.GameUi.Address.ToInt64();
            if (this.reader == null || gameUi == 0)
            {
                this.snapshot = new();
                return;
            }

            var active = this.reader;
            var area = state.CurrentAreaInstance.Address.ToInt64();
            var world = state.CurrentWorldInstance.Address.ToInt64();
            var areaHash = state.CurrentAreaInstance.AreaHash;
            this.readTask = Task.Run(() => active.Read(gameUi, area, world, areaHash));
        }

        private void CloseReader()
        {
            try
            {
                this.readTask?.Wait(2000);
            }
            catch (AggregateException)
            {
            }

            this.readTask = null;
            this.reader?.Dispose();
            this.reader = null;
        }
    }
}
