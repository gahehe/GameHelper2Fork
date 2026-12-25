// <copyright file="AutoUpdater.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Utils
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Net.Http;
    using System.Reflection;
    using System.Security.Cryptography;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Newtonsoft.Json.Linq;

    /// <summary>
    ///     Steps of installing an update.
    /// </summary>
    internal enum UpdateStage
    {
        /// <summary>No update is being installed.</summary>
        None,

        /// <summary>The release is being downloaded and extracted.</summary>
        Downloading,

        /// <summary>The release is extracted and the installer can be started.</summary>
        Ready,

        /// <summary>The installer is running and waits for the overlay to exit.</summary>
        Installing,
    }

    /// <summary>
    ///     A release published on GitHub.
    /// </summary>
    internal sealed record ReleaseInfo(string Tag, string Notes, string DownloadUrl, string? Sha256);

    /// <summary>
    ///     Finds, downloads and hands over new releases to the installer in Launcher.exe.
    ///     The Begin*/Launch* functions must be called from the render thread.
    /// </summary>
    internal static class AutoUpdater
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/gahehe/GameHelper2Fork/releases/latest";

        // Contract with Launcher/UpdateInstaller.cs of the release being installed.
        private const string InstallArgument = "--install-update";
        private const string UpdateDirectoryName = "update";

        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

        // "<game version>-v<release version>", the game version is optional.
        private static readonly Regex TagRegex = new(@"^(?:(\d+(?:\.\d+)+)-)?v(\d+(?:\.\d+)+)$");

        private static readonly HttpClient Http = CreateHttpClient();
        private static readonly string InstallDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        private static readonly string UpdateDirectory = Path.Join(InstallDirectory, UpdateDirectoryName);

        private static volatile bool isChecking;
        private static volatile bool hasChecked;
        private static volatile string checkError = string.Empty;
        private static volatile string installError = string.Empty;
        private static volatile ReleaseInfo? available;
        private static volatile UpdateStage stage;
        private static volatile float progress;
        private static volatile string stagedLauncher = string.Empty;

        /// <summary>
        ///     Gets the release tag this build was made from, empty for development builds.
        /// </summary>
        internal static string CurrentTag { get; } = ReadCurrentTag();

        /// <summary>
        ///     Gets a value indicating whether this build can be compared with published releases.
        /// </summary>
        internal static bool IsReleaseBuild => CurrentTag.Length > 0;

        /// <summary>
        ///     Gets a value indicating whether a check is running.
        /// </summary>
        internal static bool IsChecking => isChecking;

        /// <summary>
        ///     Gets a value indicating whether at least one check has finished.
        /// </summary>
        internal static bool HasChecked => hasChecked;

        /// <summary>
        ///     Gets the reason the last check failed, empty when it succeeded.
        /// </summary>
        internal static string CheckError => checkError;

        /// <summary>
        ///     Gets the reason the last installation failed, empty when there is none.
        /// </summary>
        internal static string InstallError => installError;

        /// <summary>
        ///     Gets the newer release, null when this build is up to date.
        /// </summary>
        internal static ReleaseInfo? Available => available;

        /// <summary>
        ///     Gets the current step of the installation.
        /// </summary>
        internal static UpdateStage Stage => stage;

        /// <summary>
        ///     Gets the download progress from 0 to 1.
        /// </summary>
        internal static float Progress => progress;

        /// <summary>
        ///     Deletes what the previous update left behind.
        /// </summary>
        internal static void BeginCleanup()
        {
            Task.Run(() =>
            {
                try
                {
                    DeleteUpdateDirectory();
                }
                catch (Exception ex)
                {
                    // The installer may still be exiting, the next start or download retries.
                    Console.WriteLine($"[AutoUpdater] Failed to clean {UpdateDirectory}: {ex.Message}");
                }
            });
        }

        /// <summary>
        ///     Starts looking for a newer release in the background.
        /// </summary>
        internal static void BeginCheck()
        {
            if (!IsReleaseBuild || isChecking || stage != UpdateStage.None)
            {
                return;
            }

            isChecking = true;
            Task.Run(CheckAsync);
        }

        /// <summary>
        ///     Starts downloading the available release in the background.
        /// </summary>
        internal static void BeginDownload()
        {
            var release = available;
            if (release == null || stage != UpdateStage.None)
            {
                return;
            }

            installError = string.Empty;
            progress = 0f;
            stage = UpdateStage.Downloading;
            Task.Run(() => DownloadAsync(release));
        }

        /// <summary>
        ///     Starts the installer of the downloaded release. It waits for this process to exit.
        /// </summary>
        /// <returns>the installer process, null when it could not be started.</returns>
        internal static Process? LaunchInstaller()
        {
            try
            {
                var startInfo = new ProcessStartInfo(stagedLauncher)
                {
                    WorkingDirectory = InstallDirectory,
                    UseShellExecute = false,
                };
                startInfo.ArgumentList.Add(InstallArgument);
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
                startInfo.ArgumentList.Add(InstallDirectory);
                var installer = Process.Start(startInfo) ??
                    throw new InvalidOperationException("The installer did not start.");
                stage = UpdateStage.Installing;
                return installer;
            }
            catch (Exception ex)
            {
                FailInstall(ex.Message);
                return null;
            }
        }

        /// <summary>
        ///     Stops the installation and keeps the release available for another try.
        /// </summary>
        /// <param name="error">reason to show to the user.</param>
        internal static void FailInstall(string error)
        {
            Console.WriteLine($"[AutoUpdater] Update failed: {error}");
            installError = error;
            stage = UpdateStage.None;
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = StallTimeout };
            client.DefaultRequestHeaders.Add("User-Agent", "GameHelper-Updater");
            return client;
        }

        private static string ReadCurrentTag()
        {
            var tag = Assembly.GetExecutingAssembly()
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "ReleaseTag")?.Value ?? string.Empty;
            return TryParseTag(tag, out _, out _) ? tag : string.Empty;
        }

        private static async Task CheckAsync()
        {
            try
            {
                var release = JObject.Parse(await Http.GetStringAsync(LatestReleaseUrl));
                var tag = (string?)release["tag_name"] ?? string.Empty;
                var asset = release["assets"]?.FirstOrDefault(
                    x => ((string?)x["name"])?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true);
                var url = (string?)asset?["browser_download_url"];
                var digest = (string?)asset?["digest"];
                var newer = url != null && IsNewer(tag, CurrentTag)
                    ? new ReleaseInfo(
                        tag,
                        (string?)release["body"] ?? string.Empty,
                        url,
                        digest?.StartsWith("sha256:", StringComparison.Ordinal) == true ? digest["sha256:".Length..] : null)
                    : null;

                if (stage == UpdateStage.None)
                {
                    available = newer;
                }

                checkError = string.Empty;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AutoUpdater] Update check failed: {ex.Message}");
                checkError = ex.Message;
            }
            finally
            {
                hasChecked = true;
                isChecking = false;
            }
        }

        private static async Task DownloadAsync(ReleaseInfo release)
        {
            try
            {
                DeleteUpdateDirectory();
                Directory.CreateDirectory(UpdateDirectory);
                var zipPath = Path.Join(UpdateDirectory, "update.zip");
                await DownloadFileAsync(release.DownloadUrl, zipPath);
                VerifyChecksum(zipPath, release.Sha256);

                var stagedDirectory = Path.Join(UpdateDirectory, "staged");
                ZipFile.ExtractToDirectory(zipPath, stagedDirectory);
                var launcher = Directory.GetFiles(stagedDirectory, "Launcher.exe", SearchOption.AllDirectories).FirstOrDefault();
                if (launcher == null || !File.Exists(Path.Join(Path.GetDirectoryName(launcher), "GameHelper.dll")))
                {
                    throw new InvalidDataException("The downloaded archive is not a GameHelper release.");
                }

                stagedLauncher = launcher;
                stage = UpdateStage.Ready;
            }
            catch (OperationCanceledException)
            {
                FailInstall("The download timed out.");
            }
            catch (Exception ex)
            {
                FailInstall(ex.Message);
            }
        }

        private static async Task DownloadFileAsync(string url, string path)
        {
            using var stallCancellation = new CancellationTokenSource(StallTimeout);
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stallCancellation.Token);
            response.EnsureSuccessStatusCode();
            var totalBytes = response.Content.Headers.ContentLength ?? 0;
            await using var source = await response.Content.ReadAsStreamAsync(stallCancellation.Token);
            await using var destination = File.Create(path);
            var buffer = new byte[81920];
            long downloaded = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, stallCancellation.Token)) > 0)
            {
                stallCancellation.CancelAfter(StallTimeout);
                await destination.WriteAsync(buffer.AsMemory(0, read), stallCancellation.Token);
                downloaded += read;
                if (totalBytes > 0)
                {
                    progress = (float)downloaded / totalBytes;
                }
            }
        }

        private static void VerifyChecksum(string path, string? expected)
        {
            if (expected == null)
            {
                throw new InvalidDataException("GitHub did not provide a checksum for the release.");
            }

            using var stream = File.OpenRead(path);
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The downloaded file does not match the release checksum.");
            }
        }

        private static void DeleteUpdateDirectory()
        {
            if (Directory.Exists(UpdateDirectory))
            {
                Directory.Delete(UpdateDirectory, true);
            }
        }

        private static bool IsNewer(string candidate, string current)
        {
            if (!TryParseTag(candidate, out var candidateGame, out var candidateRelease) ||
                !TryParseTag(current, out var currentGame, out var currentRelease))
            {
                return false;
            }

            // The release version restarts when the game version changes.
            if (candidateGame != null && currentGame != null && candidateGame != currentGame)
            {
                return candidateGame > currentGame;
            }

            return candidateRelease > currentRelease;
        }

        private static bool TryParseTag(string tag, out Version? game, out Version? release)
        {
            game = null;
            release = null;
            var match = TagRegex.Match(tag);
            return match.Success &&
                (!match.Groups[1].Success || Version.TryParse(match.Groups[1].Value, out game)) &&
                Version.TryParse(match.Groups[2].Value, out release);
        }
    }
}
