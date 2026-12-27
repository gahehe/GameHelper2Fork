// <copyright file="ConquerorBattleLog.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Newtonsoft.Json;

    /// <summary>
    ///     Writes one line per battle: both armies, the estimate and the real losses. The game applies
    ///     losses to the roster when the player leaves the mission area, not when the battle is won.
    /// </summary>
    internal sealed class ConquerorBattleLog
    {
        private const int WaitForLossesMs = 60_000;

        private readonly string path;
        private ConquerorSnapshot? battle;
        private long leftAt;

        public ConquerorBattleLog(string path)
        {
            this.path = path;
        }

        /// <summary>Gets the last written battle, for the settings window.</summary>
        public string LastEntry { get; private set; } = string.Empty;

        public void Update(ConquerorSnapshot snapshot)
        {
            if (snapshot.Status != ReadStatus.Ok)
            {
                return;
            }

            if (snapshot.Battlefield && snapshot.BattleEnemy != null && snapshot.Placed.Any(t => t != null))
            {
                this.battle = snapshot;
                this.leftAt = 0;
                return;
            }

            if (this.battle == null || snapshot.AreaHash == this.battle.AreaHash)
            {
                return;
            }

            if (this.leftAt == 0)
            {
                this.leftAt = Environment.TickCount64;
            }

            var now = snapshot.Totals();
            var before = this.battle.Totals();
            var lost = this.battle.Army.Where(s => !s.IsEmpty).Select(s => s.Troop!).Distinct()
                .ToDictionary(t => t, t => Math.Max(0, before[t] - now.GetValueOrDefault(t)));
            if (lost.Values.Sum() > 0 || Environment.TickCount64 - this.leftAt > WaitForLossesMs)
            {
                this.Write(this.battle, snapshot, lost);
                this.battle = null;
            }
        }

        private void Write(ConquerorSnapshot before, ConquerorSnapshot after, Dictionary<Troop, int> lost)
        {
            // Troops that were put on another outline fought there, so use what stood on the field.
            var left = before.Army.ToArray();
            var field = new TroopStack[ConquerorBattle.Slots];
            foreach (var i in Enumerable.Range(0, field.Length).OrderByDescending(i => left[i].Troop == before.Placed[i]))
            {
                // A troop can fill two slots, so each army stack is used once, its own outline first.
                var troop = before.Placed[i];
                var from = troop == null ? -1 : left[i].Troop == troop ? i : Array.FindIndex(left, s => s.Troop == troop);
                if (from >= 0)
                {
                    field[i] = left[from];
                    left[from] = default;
                }
            }

            var estimate = ConquerorBattle.Fight(field, before.BattleEnemy!.Slots);
            var powerLost = lost.Sum(l => l.Key.Power * l.Value);
            var entry = new
            {
                Time = DateTime.Now.ToString("s"),
                before.BattleEnemy.Mission,
                before.BattleEnemy.Siege,
                Army = field.Select(Describe),
                Enemy = before.BattleEnemy.Slots.Select(Describe),
                PredictedWin = estimate.Win,
                PredictedPowerLost = Math.Round(estimate.PowerLost),
                PredictedLostShare = estimate.LostShare.Select(s => Math.Round(s, 2)),
                PowerLost = powerLost,
                Lost = lost.Where(l => l.Value > 0).ToDictionary(l => l.Key.Name, l => l.Value),
                SuppliesBefore = before.Supplies,
                SuppliesAfter = after.Supplies,
            };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(this.path) ?? string.Empty);
                File.AppendAllText(this.path, JsonConvert.SerializeObject(entry) + Environment.NewLine);
                this.LastEntry = $"{before.BattleEnemy.Mission}: {powerLost} / {estimate.PowerLost:0}";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ConquerorHelper] Failed to write the battle log: {ex.Message}");
            }
        }

        private static string Describe(TroopStack stack) => stack.IsEmpty ? string.Empty : $"{stack.Troop!.Name} x{stack.Count}";
    }
}
