// <copyright file="UpdateNotification.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Ui
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Numerics;
    using Coroutine;
    using CoroutineEvents;
    using ImGuiNET;
    using Utils;
    using L = GameHelper.Localization.OverlayLocalization;

    /// <summary>
    ///     Periodically checks for a new release and offers to install it.
    /// </summary>
    internal static class UpdateNotification
    {
        private const float WindowWidth = 460f;
        private const float NotesHeight = 140f;
        private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

        // Time given to the installer to prove that it runs before the overlay closes.
        private static readonly TimeSpan InstallerGracePeriod = TimeSpan.FromSeconds(2);

        private static readonly Stopwatch SinceLastCheck = new();
        private static readonly Stopwatch SinceInstallerStart = new();
        private static Process? installer;
        private static string dismissedTag = string.Empty;

        /// <summary>
        ///     Initializes the co-routines.
        /// </summary>
        internal static void InitializeCoroutines()
        {
            AutoUpdater.BeginCleanup();
            CoroutineHandler.Start(RenderCoroutine(), priority: UiRenderPriority.CoreWindows);
        }

        /// <summary>
        ///     Draws the update options in the settings window.
        /// </summary>
        internal static void DrawSettings()
        {
            if (!AutoUpdater.IsReleaseBuild)
            {
                ImGui.TextDisabled(L.T("settings.update.dev_build", "Development build, update checks are off."));
                return;
            }

            ImGui.Checkbox(
                L.Label("settings.update.auto_check", "Check for updates automatically", "CheckForUpdates"),
                ref Core.GHSettings.CheckForUpdates);
            ImGui.BeginDisabled(AutoUpdater.IsChecking || AutoUpdater.Stage != UpdateStage.None);
            if (ImGui.Button(L.Label("settings.update.check_now", "Check now", "CheckForUpdatesNow")))
            {
                dismissedTag = string.Empty;
                StartCheck();
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(GetCheckStatus());
        }

        private static string GetCheckStatus()
        {
            if (AutoUpdater.IsChecking)
            {
                return L.T("settings.update.checking", "Checking...");
            }

            if (AutoUpdater.CheckError.Length > 0)
            {
                return L.F("settings.update.check_failed", "Update check failed: {0}", AutoUpdater.CheckError);
            }

            if (AutoUpdater.Available is { } release)
            {
                return L.F("settings.update.available", "Version {0} is available", release.Tag);
            }

            return AutoUpdater.HasChecked
                ? L.F("settings.update.up_to_date", "Up to date ({0})", AutoUpdater.CurrentTag)
                : string.Empty;
        }

        private static IEnumerator<Wait> RenderCoroutine()
        {
            while (true)
            {
                yield return new Wait(GameHelperEvents.OnRender);
                if (Core.GHSettings.CheckForUpdates &&
                    (!SinceLastCheck.IsRunning || SinceLastCheck.Elapsed > CheckInterval))
                {
                    StartCheck();
                }

                ContinueInstall();
                if (AutoUpdater.Available is { } release &&
                    (AutoUpdater.Stage != UpdateStage.None || release.Tag != dismissedTag))
                {
                    DrawWindow(release);
                }
            }
        }

        private static void StartCheck()
        {
            SinceLastCheck.Restart();
            AutoUpdater.BeginCheck();
        }

        private static void ContinueInstall()
        {
            if (AutoUpdater.Stage == UpdateStage.Ready)
            {
                installer = AutoUpdater.LaunchInstaller();
                SinceInstallerStart.Restart();
            }
            else if (AutoUpdater.Stage == UpdateStage.Installing && installer != null)
            {
                if (installer.HasExited)
                {
                    AutoUpdater.FailInstall(L.T("update.installer_exited", "The installer stopped unexpectedly."));
                    installer.Dispose();
                    installer = null;
                }
                else if (Core.GHSettings.IsOverlayRunning && SinceInstallerStart.Elapsed > InstallerGracePeriod)
                {
                    CoroutineHandler.RaiseEvent(GameHelperEvents.TimeToSaveAllSettings);
                    Core.GHSettings.IsOverlayRunning = false;
                }
            }
        }

        private static void DrawWindow(ReleaseInfo release)
        {
            ImGui.SetNextWindowPos(
                new Vector2(ImGui.GetIO().DisplaySize.X / 2f, 60f),
                ImGuiCond.Appearing,
                new Vector2(0.5f, 0f));
            ImGui.SetNextWindowSize(new Vector2(WindowWidth, 0f));
            if (ImGui.Begin(
                L.Title("update.title", "Update available", "UpdateAvailable"),
                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize |
                ImGuiWindowFlags.NoFocusOnAppearing))
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextUnformatted(L.F(
                    "update.message",
                    "Version {0} is available. Installed: {1}",
                    release.Tag,
                    AutoUpdater.CurrentTag));
                ImGui.PopTextWrapPos();
                DrawReleaseNotes(release);
                DrawError();
                DrawActions(release);
            }

            ImGui.End();
        }

        private static void DrawReleaseNotes(ReleaseInfo release)
        {
            if (release.Notes.Length == 0)
            {
                return;
            }

            if (ImGui.BeginChild("UpdateReleaseNotes", new Vector2(0f, NotesHeight), ImGuiChildFlags.Borders))
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextUnformatted(release.Notes);
                ImGui.PopTextWrapPos();
            }

            ImGui.EndChild();
        }

        private static void DrawError()
        {
            if (AutoUpdater.InstallError.Length == 0)
            {
                return;
            }

            ImGui.PushStyleColor(ImGuiCol.Text, ImGuiTheme.Danger);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(L.F("update.failed", "Update failed: {0}", AutoUpdater.InstallError));
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }

        private static void DrawActions(ReleaseInfo release)
        {
            if (AutoUpdater.Stage == UpdateStage.Downloading)
            {
                ImGui.ProgressBar(
                    AutoUpdater.Progress,
                    new Vector2(-1f, 0f),
                    L.F("update.downloading", "Downloading... {0}%", (int)(AutoUpdater.Progress * 100f)));
                return;
            }

            if (AutoUpdater.Stage != UpdateStage.None)
            {
                ImGui.TextUnformatted(L.T("update.restarting", "Installing, the overlay will restart..."));
                return;
            }

            if (ImGui.Button(L.Label("update.install", "Update and restart", "InstallUpdate")))
            {
                AutoUpdater.BeginDownload();
            }

            ImGui.SameLine();
            if (ImGui.Button(L.Label("update.later", "Later", "DismissUpdate")))
            {
                dismissedTag = release.Tag;
            }
        }
    }
}
