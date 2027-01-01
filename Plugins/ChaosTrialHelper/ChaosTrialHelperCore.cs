// <copyright file="ChaosTrialHelperCore.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using GameHelper;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.RemoteObjects.Components;
    using GameHelper.RemoteObjects.States.InGameStateObjects;
    using ImGuiNET;
    using Newtonsoft.Json;

    /// <summary>Rates the modifiers offered in the Trial of Chaos.</summary>
    public sealed class ChaosTrialHelperCore : PCore<ChaosTrialHelperSettings>
    {
        private const string TrialArea = "G3_10";
        private const int UiTextOffset = 0x358;
        private const int ReadIntervalMs = 250;
        private const int OfferReadIntervalMs = 50;

        private static readonly TrialRating[] Choices = Enum.GetValues<TrialRating>();

        // Shown while the settings are open, to place the list outside of a trial.
        private static readonly TrialModifier[] SampleModifiers = new[] { "MonsterBuffCannotBeSlowed", "MonsterBuffElementalDamage", "RotatingPyramidDaemon" }
            .Select(family => new TrialModifier(family, ChaosTrialRating.Rules[family].Name, 1, ChaosTrialRating.Rules[family].Description))
            .ToArray();

        private ChaosTrialMemory? memory;
        private ChaosTrialReader? reader;
        private TrialOffer? offer;
        private TrialVerdict[] verdicts = [];
        private ChosenModifiers chosen = new(string.Empty, []);
        private bool isInTrial;
        private long settingsDrawnMs = -1000;
        private int best = -1;
        private long nextReadMs;

        private string SettingsPath => Path.Join(this.DllDirectory, "config", "settings.txt");

        private string ChosenPath => Path.Join(this.DllDirectory, "config", "chosen.json");

        /// <inheritdoc/>
        public override void OnEnable(bool isGameOpened)
        {
            this.LoadChosen();
            if (!File.Exists(this.SettingsPath))
            {
                return;
            }

            try
            {
                this.Settings = JsonConvert.DeserializeObject<ChaosTrialHelperSettings>(File.ReadAllText(this.SettingsPath)) ?? new();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ChaosTrialHelper] Failed to load settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void OnDisable()
        {
            this.memory?.Dispose();
            this.memory = null;
            this.reader = null;
            this.offer = null;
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
                Console.WriteLine($"[ChaosTrialHelper] Failed to save settings: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public override void DrawSettings()
        {
            this.settingsDrawnMs = Environment.TickCount64;
            var changed = false;
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.marks", "Mark the choices on the offer", "ctMarks"), ref this.Settings.ShowMarks);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.panel", "Show the reasons beside the offer", "ctPanel"), ref this.Settings.ShowPanel);
            changed |= ImGui.Checkbox(this.PluginText.Label("settings.chosen", "List the modifiers you have taken at the left screen edge", "ctChosen"), ref this.Settings.ShowChosen);
            if (this.Settings.ShowChosen)
            {
                changed |= ImGui.Checkbox(this.PluginText.Label("settings.chosen_descriptions", "Add their descriptions", "ctChosenDescriptions"), ref this.Settings.ShowChosenDescriptions);
                ImGui.SliderFloat(this.PluginText.Label("settings.chosen_top", "List vertical position (%)", "ctChosenTop"), ref this.Settings.ChosenTopPercent, 0f, 90f, "%.0f");
                changed |= ImGui.IsItemDeactivatedAfterEdit();
            }

            if (ImGui.CollapsingHeader(this.PluginText.Title("settings.ratings", "Modifier ratings", "ctRatings")))
            {
                ImGui.TextWrapped(this.PluginText.T(
                    "settings.ratings_note",
                    "Auto uses the plugin's rating. Pick another rating to use your own. Resistances, Chaos damage and energy shield are rated from your character."));
                if (ImGui.Button(this.PluginText.Label("settings.reset", "Reset ratings", "ctReset")))
                {
                    this.Settings.Ratings.Clear();
                    changed = true;
                }

                foreach (var (family, rule) in ChaosTrialRating.Rules)
                {
                    changed |= this.DrawRating(family, rule);
                }
            }

            if (changed)
            {
                this.nextReadMs = 0;
                this.SaveSettings();
            }
        }

        /// <inheritdoc/>
        public override IEnumerable<OffsetCheck> CheckOffsets()
        {
            // The round number is written with this tag in every language.
            const string name = "Trialmaster's offer";
            yield return this.offer != null
                ? new OffsetCheck(name, OffsetCheckStatus.Ok, $"{this.offer.Choices.Length} choices, {this.offer.Held.Length} held")
                : this.isInTrial && OffsetProbe.IsTextVisible(UiTextOffset, text => text.Contains("<ultimatumnumber>{", StringComparison.Ordinal) && text.Contains('/'))
                    ? new OffsetCheck(name, OffsetCheckStatus.Broken, "an offer is on screen but cannot be read")
                    : new OffsetCheck(name, OffsetCheckStatus.NotChecked, "run the sweep while the Trialmaster offers modifiers");
        }

        /// <inheritdoc/>
        public override void DrawUI()
        {
            this.UpdateOffer();
            if (!IsGameOrOverlayForeground())
            {
                return;
            }

            if (this.Settings.ShowChosen)
            {
                this.DrawChosen();
            }

            if (this.offer == null)
            {
                return;
            }

            if (this.Settings.ShowMarks)
            {
                ChaosTrialOverlay.DrawMarks(this.offer, this.verdicts, this.best);
            }

            if (this.Settings.ShowPanel)
            {
                ChaosTrialOverlay.DrawPanel(this.offer, this.verdicts, this.best, this.PluginText);
            }
        }

        private static TrialDefences ReadDefences(Entity player)
        {
            if (!player.TryGetComponent<Stats>(out var stats))
            {
                return new TrialDefences();
            }

            int? Find(GameStats stat) =>
                stats.StatsChangedByBuffAndActions.TryGetValue(stat, out var value) || stats.StatsChangedByItems.TryGetValue(stat, out value)
                    ? value
                    : null;

            (int Value, int Max) Resistance(GameStats capped, GameStats uncapped, GameStats max) =>
                (Find(uncapped) ?? Find(capped) ?? 0, Find(max) ?? TrialDefences.DefaultMaxResistance);

            return new TrialDefences
            {
                Elemental =
                [
                    Resistance(GameStats.fire_damage_resistance_percentage, GameStats.uncapped_fire_damage_resistance_percentage, GameStats.maximum_fire_damage_resistance_percentage),
                    Resistance(GameStats.cold_damage_resistance_percentage, GameStats.uncapped_cold_damage_resistance_percentage, GameStats.maximum_cold_damage_resistance_percentage),
                    Resistance(GameStats.lightning_damage_resistance_percentage, GameStats.uncapped_lightning_damage_resistance_percentage, GameStats.maximum_lightning_damage_resistance_percentage),
                ],
                Chaos = Find(GameStats.chaos_damage_resistance_percentage) ?? 0,
                Life = Find(GameStats.maximum_life) ?? 0,
                EnergyShield = Find(GameStats.maximum_energy_shield) ?? 0,
            };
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

        private void UpdateOffer()
        {
            var state = Core.States.InGameStateObject;
            var gameUi = state.GameUi.Address.ToInt64();
            this.isInTrial = Core.States.GameCurrentState == GameStateTypes.InGameState && gameUi != 0 &&
                string.Equals(state.CurrentWorldInstance.AreaDetails.Id, TrialArea, StringComparison.Ordinal);
            if (!this.isInTrial)
            {
                this.offer = null;
                return;
            }

            if (Environment.TickCount64 < this.nextReadMs)
            {
                return;
            }

            if (this.memory?.Pid != Core.Process.Pid)
            {
                this.memory?.Dispose();
                this.memory = new ChaosTrialMemory(Core.Process.Pid);
                this.reader = new ChaosTrialReader(this.memory);
            }

            // The offer closes right after the click on begin, so follow the clicked choice closely.
            this.offer = this.reader!.Read(gameUi);
            this.nextReadMs = Environment.TickCount64 + (this.offer == null ? ReadIntervalMs : OfferReadIntervalMs);
            if (this.offer != null)
            {
                this.SetChosen(state.CurrentAreaInstance.AreaHash, this.offer.HeldAfterChoice());
                this.verdicts = ChaosTrialRating.Evaluate(this.offer, ReadDefences(state.CurrentAreaInstance.Player), this.Settings.Ratings);
                this.best = ChaosTrialRating.Best(this.verdicts);
            }
        }

        /// <summary>Draws the taken modifiers of this trial, or a sample while the settings are open.</summary>
        private void DrawChosen()
        {
            var isCurrent = this.isInTrial && this.chosen.Modifiers.Length > 0 &&
                this.chosen.Area == Core.States.InGameStateObject.CurrentAreaInstance.AreaHash;
            var isPreview = !isCurrent && Environment.TickCount64 - this.settingsDrawnMs < 250;
            if (isPreview || (isCurrent && !Core.States.InGameStateObject.GameUi.IsAnyLargePanelOpen))
            {
                ChaosTrialOverlay.DrawChosen(
                    isPreview ? SampleModifiers : this.chosen.Modifiers,
                    this.Settings.ShowChosenDescriptions,
                    this.Settings.ChosenTopPercent,
                    this.PluginText);
            }
        }

        /// <summary>Keeps the taken modifiers on disk, because the game only lists them while an offer is open.</summary>
        private void SetChosen(string area, TrialModifier[] modifiers)
        {
            if (this.chosen.Area == area && this.chosen.Modifiers.SequenceEqual(modifiers))
            {
                return;
            }

            this.chosen = new ChosenModifiers(area, modifiers);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(this.ChosenPath) ?? string.Empty);
                File.WriteAllText(this.ChosenPath, JsonConvert.SerializeObject(this.chosen));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ChaosTrialHelper] Failed to save the taken modifiers: {ex.Message}");
            }
        }

        private void LoadChosen()
        {
            if (!File.Exists(this.ChosenPath))
            {
                return;
            }

            try
            {
                var saved = JsonConvert.DeserializeObject<ChosenModifiers>(File.ReadAllText(this.ChosenPath));
                this.chosen = saved is { Area: not null, Modifiers: not null } ? saved : this.chosen;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ChaosTrialHelper] Failed to load the taken modifiers: {ex.Message}");
            }
        }

        private bool DrawRating(string family, TrialRule rule)
        {
            var current = this.Settings.Ratings.GetValueOrDefault(family);
            var changed = false;
            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 10f);
            if (ImGui.BeginCombo($"{rule.Name}##ct{family}", this.RatingName(current, rule)))
            {
                foreach (var choice in Choices.Where(c => ImGui.Selectable(this.RatingName(c, rule), c == current)))
                {
                    changed = true;
                    if (choice == TrialRating.Auto)
                    {
                        this.Settings.Ratings.Remove(family);
                    }
                    else
                    {
                        this.Settings.Ratings[family] = choice;
                    }
                }

                ImGui.EndCombo();
            }

            // Not TextWrapped: it would format the '%' in these texts.
            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(this.PluginText.T("description." + family, rule.Description));
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
            ImGui.Spacing();
            return changed;
        }

        private string RatingName(TrialRating rating, TrialRule rule) => rating switch
        {
            TrialRating.Good => this.PluginText.T("rating.good", "Good"),
            TrialRating.Safe => this.PluginText.T("rating.safe", "Safe"),
            TrialRating.Caution => this.PluginText.T("rating.caution", "Caution"),
            TrialRating.Avoid => this.PluginText.T("rating.avoid", "Avoid"),
            _ => this.PluginText.F("rating.auto", "Auto ({0})", this.RatingName(rule.Rating, rule)),
        };
    }
}
