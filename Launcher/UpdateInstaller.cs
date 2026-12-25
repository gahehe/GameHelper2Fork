// <copyright file="UpdateInstaller.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Launcher
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;

    /// <summary>
    ///     Installs a release over an existing installation. The overlay starts the Launcher of
    ///     the downloaded release in this mode, so no file of the installation is in use.
    /// </summary>
    public static class UpdateInstaller
    {
        // Contract with GameHelper/Utils/AutoUpdater.cs of the previous releases.
        private const string InstallArgument = "--install-update";
        private const string BackupDirectory = @"update\backup";
        private const string MergedDirectory = @"update\merged";

        private const int OverlayExitTimeoutMs = 30000;
        private const int MaxFileAttempts = 10;
        private const int FileRetryDelayMs = 500;

        /// <summary>
        ///     Checks whether the Launcher was started to install an update.
        /// </summary>
        /// <param name="args">command line arguments.</param>
        /// <returns>true when <see cref="Run"/> should be called.</returns>
        public static bool IsRequested(string[] args)
        {
            return args.Length == 3 && args[0] == InstallArgument;
        }

        /// <summary>
        ///     Waits for the overlay to exit, installs this release and starts the installed Launcher.
        /// </summary>
        /// <param name="args">install argument, overlay process id and installation directory.</param>
        public static void Run(string[] args)
        {
            var installDir = Path.GetFullPath(args[2]);
            try
            {
                Console.WriteLine("Waiting for GameHelper to exit...");
                WaitForOverlay(int.Parse(args[1]));
                Console.WriteLine($"Installing update to '{installDir}'...");
                Install(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), installDir);
                Console.WriteLine("Update installed.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Update failed: {ex.Message}");
                Console.WriteLine("Press any key to start GameHelper.");
                Console.ReadKey();
            }

            Process.Start(new ProcessStartInfo(Path.Join(installDir, "Launcher.exe"))
            {
                WorkingDirectory = installDir,
                UseShellExecute = false,
            });
        }

        private static void WaitForOverlay(int processId)
        {
            Process overlay;
            try
            {
                overlay = Process.GetProcessById(processId);
            }
            catch (ArgumentException)
            {
                return; // already exited.
            }

            using (overlay)
            {
                if (!overlay.WaitForExit(OverlayExitTimeoutMs))
                {
                    throw new TimeoutException("GameHelper did not exit.");
                }
            }
        }

        private static void Install(string sourceDir, string installDir)
        {
            var backupDir = Path.Join(installDir, BackupDirectory);
            var sources = GetSources(sourceDir, installDir);

            foreach (var file in sources.Keys.Where(file => File.Exists(Path.Join(installDir, file))))
            {
                CopyFile(Path.Join(installDir, file), Path.Join(backupDir, file));
            }

            var replaced = new List<string>();
            try
            {
                foreach (var (file, source) in sources)
                {
                    replaced.Add(file);
                    CopyFile(source, Path.Join(installDir, file));
                }
            }
            catch
            {
                Console.WriteLine("Restoring the previous version...");
                Restore(replaced, backupDir, installDir);
                throw;
            }
        }

        /// <summary>
        ///     Finds what to copy for each file, so that the customizations of the user are kept.
        /// </summary>
        /// <returns>source path by path relative to the installation, without the files to leave alone.</returns>
        private static Dictionary<string, string> GetSources(string sourceDir, string installDir)
        {
            var mergedDir = Path.Join(installDir, MergedDirectory);
            var originals = ReleaseManifest.Load(installDir);
            var sources = new Dictionary<string, string>();
            foreach (var source in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var file = Path.GetRelativePath(sourceDir, source);
                var installed = Path.Join(installDir, file);
                if (!ReleaseManifest.IsCustomizable(file) || !File.Exists(installed))
                {
                    sources[file] = source;
                    continue;
                }

                var original = originals.GetValueOrDefault(file);
                var current = ReleaseManifest.Read(installed);
                if (!UserChanges.Exist(original, current))
                {
                    sources[file] = source;
                    continue;
                }

                var next = ReleaseManifest.Read(source);
                if (current.Json == null || next.Json == null)
                {
                    continue; // cannot be merged, the file of the user stays.
                }

                var merged = Path.Join(mergedDir, file);
                Directory.CreateDirectory(Path.GetDirectoryName(merged)!);
                File.WriteAllText(merged, UserChanges.Merge(original?.Json, current.Json, next.Json).ToString());
                sources[file] = merged;
                Console.WriteLine($"Keeping your changes in '{file}'.");
            }

            return sources;
        }

        private static void Restore(List<string> files, string backupDir, string installDir)
        {
            foreach (var file in files)
            {
                var backup = Path.Join(backupDir, file);
                var target = Path.Join(installDir, file);
                try
                {
                    if (File.Exists(backup))
                    {
                        CopyFile(backup, target);
                    }
                    else
                    {
                        File.Delete(target);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to restore '{target}': {ex.Message}");
                }
            }
        }

        private static void CopyFile(string source, string destination)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Copy(source, destination, true);
                    return;
                }
                catch (Exception ex) when (attempt < MaxFileAttempts && ex is IOException or UnauthorizedAccessException)
                {
                    // Antivirus scanners can briefly lock files that were just closed.
                    Thread.Sleep(FileRetryDelayMs);
                }
            }
        }
    }
}
