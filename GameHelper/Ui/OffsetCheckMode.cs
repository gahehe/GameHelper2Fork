// <copyright file="OffsetCheckMode.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Ui
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Threading;
    using GameHelper.Plugin;
    using GameHelper.RemoteEnums;
    using GameHelper.Utils;
    using GameOffsets;
    using GameOffsets.Natives;
    using GameOffsets.Objects;
    using GameOffsets.Objects.States;
    using GameOffsets.Objects.States.InGameState;
    using ImGuiNET;

    /// <summary>
    ///     Checks the patterns and offsets without the overlay window: "GameHelper.exe --check".
    ///     Every step needs the one before it, so the first broken step is the one to repair first.
    ///     The report goes to the standard output. The exit code is 0 when nothing is broken, 1 when
    ///     something is, and 2 when the game could not be checked.
    /// </summary>
    internal static class OffsetCheckMode
    {
        private const int ExitOk = 0;
        private const int ExitBroken = 1;
        private const int ExitNotChecked = 2;
        private const string PlayerPath = "Metadata/Characters/";

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static TextWriter report = TextWriter.Null;
        private static bool isBroken;

        /// <summary>Runs the check.</summary>
        /// <param name="args">optional values of the character: --life, --mana, --es and --xp, each followed by a number.</param>
        /// <returns>the exit code.</returns>
        internal static int Run(string[] args)
        {
            report = Console.Out;
            var hints = new OffsetRecoveryHints();
            for (var i = 0; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || !uint.TryParse(args[i + 1], out var value) || !TrySetHint(hints, args[i], value))
                {
                    report.WriteLine("Usage: GameHelper.exe --check [--life N] [--mana N] [--es N] [--xp N]");
                    return ExitNotChecked;
                }
            }

            // Settings and plugins are found from the current folder. Messages of the overlay would hide the report.
            Environment.CurrentDirectory = AppContext.BaseDirectory;
            Console.SetOut(TextWriter.Null);
            try
            {
                var code = RunSteps(hints);
                report.WriteLine();
                report.WriteLine(code switch
                {
                    ExitOk => "RESULT: nothing is broken",
                    ExitBroken => "RESULT: broken, repair the first [Broken] line first",
                    _ => "RESULT: not checked to the end",
                });
                return code;
            }
            catch (Exception ex)
            {
                report.WriteLine($"RESULT: the check failed: {ex}");
                return ExitNotChecked;
            }
            finally
            {
                report.Flush();
                Core.Process.Close(false);
            }
        }

        private static bool TrySetHint(OffsetRecoveryHints hints, string name, uint value)
        {
            switch (name)
            {
                case "--life": hints.MaxHealth = (int)value; return true;
                case "--mana": hints.MaxMana = (int)value; return true;
                case "--es": hints.MaxEnergyShield = (int)value; return true;
                case "--xp": hints.CurrentXp = value; return true;
                default: return false;
            }
        }

        private static int RunSteps(OffsetRecoveryHints hints)
        {
            Core.Process.SkipPatternSearch = true;
            Core.Initialize();
            Core.InitializeCororutines();
            CreateImGui();
            report.WriteLine($"OffsetHelper check {DateTime.Now:yyyy-MM-dd HH:mm:ss}, GameHelper {Core.GetVersion()}");

            Header("1. Game process");
            if (!CheckProcess())
            {
                return ExitNotChecked;
            }

            Header("2. Base patterns (GameOffsets/StaticOffsetsPatterns.cs)");
            CheckPatterns();

            Header("3. Way to the character");
            var isInGame = CheckChain();
            if (!isInGame)
            {
                return isBroken ? ExitBroken : ExitNotChecked;
            }

            // The plugins need a few frames to read what they check.
            PManager.InitializePluginsForCheck();
            Tick(5d, () => false);
            var sweep = OffsetHelperEngine.RunSweep(hints);
            Header("4. Values that have to agree");
            foreach (var (group, check) in sweep.CrossChecks.OrderBy(c => c.Check.Status == OffsetCheckStatus.Broken ? 0 : 1))
            {
                Write(check with { Name = $"{group} | {check.Name}" });
            }

            Header("5. Structures");
            report.WriteLine($"Intact={sweep.Intact} PartlyChecked={sweep.PartlyChecked} Degraded={sweep.Degraded} Unverifiable={sweep.Unverifiable} NoRoot={sweep.NoRoot}");
            report.Write(OffsetHelper.BuildReport(sweep).Replace("  ·  ", " "));
            isBroken |= sweep.Degraded > 0 || !sweep.InGame;
            return isBroken ? ExitBroken : ExitOk;
        }

        private static bool CheckProcess()
        {
            if (Tick(6d, () => Core.Process.Pid != 0 && Core.Process.Address != IntPtr.Zero && !Core.Process.WindowArea.IsEmpty))
            {
                Write(new OffsetCheck("Game", OffsetCheckStatus.Ok, $"process {Core.Process.Pid}"));
                return true;
            }

            var games = Process.GetProcesses().Where(p => GameProcessDetails.ProcessName.ContainsKey(p.ProcessName)).ToList();
            Write(new OffsetCheck("Game", OffsetCheckStatus.NotChecked, games.Count switch
            {
                0 => "the game is not running",
                1 => "the game is running but cannot be read: check that its window is open, and start this as administrator",
                _ => $"{games.Count} games are running, close all but one",
            }));
            return false;
        }

        /// <summary>
        ///     Searches each pattern on its own, so one broken pattern does not hide the others. The steps
        ///     below go on with the patterns that were found, and with the only similar place of the others.
        /// </summary>
        private static void CheckPatterns()
        {
            var main = Core.Process.Information.MainModule!;
            var module = ReadModule(main.BaseAddress, main.ModuleMemorySize);
            var addresses = new Dictionary<string, IntPtr>();
            foreach (var pattern in StaticOffsetsPatterns.Patterns)
            {
                var targets = PatternFinder.FindAll(module, pattern, 0).Select(match => TargetOf(module, pattern, match.Offset)).Distinct().ToList();
                var valid = targets.Where(target => target > 0 && target < module.Length).ToList();
                var closest = targets.Count == 0 ? FindClosest(module, pattern) : [];
                if (closest.Select(match => match.Target).Distinct().Count() == 1)
                {
                    valid.Add(closest[0].Target);
                }

                addresses[pattern.Name] = valid.Count > 0 ? main.BaseAddress + (nint)valid[0] : IntPtr.Zero;
                Write(new OffsetCheck(
                    pattern.Name,
                    targets.Count == 1 && valid.Count == 1 ? OffsetCheckStatus.Ok : OffsetCheckStatus.Broken,
                    targets.Count switch
                    {
                        0 when closest.Count == 0 => "not found, and nothing similar either. Follow its HowToFindIt comment",
                        0 => $"not found. Similar: {string.Join("; ", closest.Take(3).Select(match => match.Text))}{(valid.Count > 0 ? ". The steps below use it" : string.Empty)}",
                        1 when valid.Count == 1 => $"module +0x{valid[0]:X}",
                        1 => "found, but it leads outside the game module",
                        _ => $"not unique, leads to {targets.Count} places: {string.Join(", ", targets.Take(5).Select(target => $"+0x{target:X}"))}",
                    }));
            }

            Core.Process.UseStaticAddresses(addresses);
        }

        private static byte[] ReadModule(IntPtr address, int size)
        {
            const int chunk = 1 << 20;
            var module = new byte[size];
            for (var offset = 0; offset < size; offset += chunk)
            {
                Core.Process.Handle.ReadMemoryArray<byte>(address + offset, Math.Min(chunk, size - offset)).CopyTo(module, offset);
            }

            return module;
        }

        private static long TargetOf(byte[] module, Pattern pattern, int match)
        {
            var at = match + pattern.BytesToSkip;
            return at + 4 + (long)BitConverter.ToInt32(module, at);
        }

        /// <summary>A patch often changes one constant in the code, which leaves the rest of the pattern in place.</summary>
        private static List<(long Target, string Text)> FindClosest(byte[] module, Pattern pattern)
        {
            var closest = new List<(long Target, string Text)>();
            foreach (var (offset, _) in PatternFinder.FindAll(module, pattern, pattern.Mask.Count(isFixed => isFixed) / 6))
            {
                var target = TargetOf(module, pattern, offset);
                if (target > 0 && target < module.Length)
                {
                    var changes = Enumerable.Range(0, pattern.Data.Length)
                        .Where(i => pattern.Mask[i] && module[offset + i] != pattern.Data[i])
                        .Select(i => $"byte {i} is {module[offset + i]:X2} instead of {pattern.Data[i]:X2}");
                    closest.Add((target, $"module +0x{offset:X}, {string.Join(", ", changes)}, leads to +0x{target:X}"));
                }
            }

            return closest;
        }

        /// <summary>Follows the pointers from the game states to the character.</summary>
        private static bool CheckChain()
        {
            if (Core.States.Address == IntPtr.Zero)
            {
                Write(new OffsetCheck("Game states", OffsetCheckStatus.NotChecked, "needs the \"Game States\" pattern"));
                return false;
            }

            var inGame = Core.States.InGameStateObject;
            var isLoaded = Tick(5d, () => IsPlayer(inGame.CurrentAreaInstance.Player.Address));
            if (!Core.States.AllStates.Keys.All(SafeMemoryHandle.IsValidAddress) || Core.States.AllStates.Count != GameStateHelper.TOTAL_STATES)
            {
                Write(new OffsetCheck("Game states", OffsetCheckStatus.Broken, "the state table is not readable: wrong pattern, or GameStateOffset changed"));
                return false;
            }

            var state = Core.States.GameCurrentState;
            if (state == GameStateTypes.GameNotLoaded)
            {
                Write(new OffsetCheck("Game states", OffsetCheckStatus.Broken, "the current state is not in the state table: GameStateOffset changed"));
                return false;
            }

            Write(new OffsetCheck("Game states", OffsetCheckStatus.Ok, $"{state}"));
            var area = OffsetOf<InGameStateOffset>(nameof(InGameStateOffset.AreaInstanceData));
            var player = OffsetOf<AreaInstanceOffsets>(nameof(AreaInstanceOffsets.PlayerInfo)) + OffsetOf<LocalPlayerStruct>(nameof(LocalPlayerStruct.LocalPlayerPtr));
            if (isLoaded)
            {
                Write(new OffsetCheck("Character", OffsetCheckStatus.Ok, $"InGameState +0x{area:X}, AreaInstance +0x{player:X}"));
                return true;
            }

            var found = FindPlayer(inGame.Address);
            if (found.Count == 0)
            {
                var isPlaying = state is GameStateTypes.InGameState or GameStateTypes.EscapeState;
                Write(new OffsetCheck(
                    "Character",
                    isPlaying ? OffsetCheckStatus.Broken : OffsetCheckStatus.NotChecked,
                    isPlaying ? "not found anywhere near InGameState: the state table or the entity structure changed" : "load into the game with a character first"));
                return false;
            }

            Write(new OffsetCheck(
                "Character",
                OffsetCheckStatus.Broken,
                $"wrong at InGameState +0x{area:X}, AreaInstance +0x{player:X}. Found at: " + string.Join("; ", found
                    .OrderBy(f => Math.Abs(f.Area - area) + Math.Abs(f.Player - player)).Take(4)
                    .Select(f => $"InGameState +0x{f.Area:X}, AreaInstance +0x{f.Player:X}"))));
            return false;
        }

        /// <summary>Searches every object that the in-game state points to for a pointer to the character.</summary>
        private static List<(int Area, int Player)> FindPlayer(IntPtr inGameState)
        {
            var known = new Dictionary<IntPtr, bool>();
            var found = new List<(int, int)>();
            var owners = Core.Process.Handle.ReadMemoryArray<IntPtr>(inGameState, 0x800 / IntPtr.Size);
            for (var i = 0; i < owners.Length; i++)
            {
                if (!SafeMemoryHandle.IsValidAddress(owners[i]))
                {
                    continue;
                }

                var values = Core.Process.Handle.ReadMemoryArray<IntPtr>(owners[i], 0x1000 / IntPtr.Size);
                for (var j = 0; j < values.Length; j++)
                {
                    if (!known.TryGetValue(values[j], out var isPlayer))
                    {
                        known[values[j]] = isPlayer = IsPlayer(values[j]);
                    }

                    if (isPlayer)
                    {
                        found.Add((i * IntPtr.Size, j * IntPtr.Size));
                    }
                }
            }

            return found;
        }

        private static bool IsPlayer(IntPtr entity) =>
            SafeMemoryHandle.IsValidAddress(entity) &&
            Core.Process.Handle.TryReadMemory<ItemStruct>(entity, out var data) && SafeMemoryHandle.IsValidAddress(data.EntityDetailsPtr) &&
            OffsetProbe.ReadText(data.EntityDetailsPtr + OffsetOf<EntityDetails>(nameof(EntityDetails.name))).StartsWith(PlayerPath, StringComparison.Ordinal);

        private static int OffsetOf<T>(string field)
            where T : struct => OffsetCrossChecks.OffsetOf(typeof(T), field);

        /// <summary>The plugins draw while they read, which needs ImGui but no window.</summary>
        private static void CreateImGui()
        {
            ImGui.CreateContext();
            var io = ImGui.GetIO();
            io.DisplaySize = new Vector2(1920f, 1080f);
            io.Fonts.AddFontDefault();
            io.Fonts.GetTexDataAsRGBA32(out IntPtr _, out _, out _);
            unsafe
            {
                io.NativePtr->IniFilename = null;
            }
        }

        /// <summary>Runs frames until the condition is true.</summary>
        private static bool Tick(double seconds, Func<bool> isDone)
        {
            var end = Clock.Elapsed.TotalSeconds + seconds;
            var last = Clock.Elapsed.TotalSeconds;
            while (last < end)
            {
                Thread.Sleep(16);
                var now = Clock.Elapsed.TotalSeconds;
                var delta = (float)(now - last);
                last = now;
                if (!Core.Process.WindowArea.IsEmpty)
                {
                    ImGui.GetIO().DisplaySize = new Vector2(Core.Process.WindowArea.Width, Core.Process.WindowArea.Height);
                }

                ImGui.GetIO().DeltaTime = delta;
                ImGui.NewFrame();
                GameOverlay.RaiseFrameEvents(delta);
                ImGui.Render();
                if (isDone())
                {
                    return true;
                }
            }

            return false;
        }

        private static void Header(string text)
        {
            report.WriteLine();
            report.WriteLine(text);
            report.Flush();
        }

        private static void Write(OffsetCheck check)
        {
            isBroken |= check.Status == OffsetCheckStatus.Broken;
            report.WriteLine($"[{check.Status}] {check.Name} | {check.Detail}");
            report.Flush();
        }
    }
}
