// <copyright file="ReleaseManifest.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Launcher
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Security.Cryptography;
    using Newtonsoft.Json;
    using Newtonsoft.Json.Linq;

    /// <summary>
    ///     Original state of a file that the user can customize.
    /// </summary>
    /// <param name="Sha256">hash of the file.</param>
    /// <param name="Json">content of the file, null when it is not JSON.</param>
    public sealed record ReleaseFile(string Sha256, JToken? Json);

    /// <summary>
    ///     Describes the customizable files as they were released, so that an update
    ///     can tell the changes of the user from the changes of the release.
    /// </summary>
    public static class ReleaseManifest
    {
        private const string CreateArgument = "--create-manifest";
        private const string FileName = "release-files.json";

        private static readonly string[] ProgramFileEndings =
        {
            ".dll", ".exe", ".pdb", ".md", ".deps.json", ".runtimeconfig.json", FileName,
        };

        private static readonly JsonSerializerSettings SerializerSettings = new()
        {
            DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Ignore,
        };

        /// <summary>
        ///     Checks whether the Launcher was started to create the manifest of a release.
        /// </summary>
        /// <param name="args">command line arguments.</param>
        /// <returns>true when <see cref="Create"/> should be called.</returns>
        public static bool IsCreateRequested(string[] args)
        {
            return args.Length == 2 && args[0] == CreateArgument;
        }

        /// <summary>
        ///     Writes the manifest of the release in the given directory.
        /// </summary>
        /// <param name="releaseDir">directory containing the release.</param>
        public static void Create(string releaseDir)
        {
            var files = Directory.GetFiles(releaseDir, "*", SearchOption.AllDirectories)
                .Where(IsCustomizable)
                .ToDictionary(file => Path.GetRelativePath(releaseDir, file), Read);
            File.WriteAllText(Path.Join(releaseDir, FileName), JsonConvert.SerializeObject(files, SerializerSettings));
            Console.WriteLine($"Described {files.Count} files in {FileName}.");
        }

        /// <summary>
        ///     Loads the manifest of an installation.
        /// </summary>
        /// <param name="installDir">installation directory.</param>
        /// <returns>released files by relative path, empty when there is no manifest.</returns>
        public static IReadOnlyDictionary<string, ReleaseFile> Load(string installDir)
        {
            var files = new Dictionary<string, ReleaseFile>(StringComparer.OrdinalIgnoreCase);
            var path = Path.Join(installDir, FileName);
            if (File.Exists(path))
            {
                JsonConvert.PopulateObject(File.ReadAllText(path), files, SerializerSettings);
            }

            return files;
        }

        /// <summary>
        ///     Checks whether the user can customize the file.
        /// </summary>
        /// <param name="path">file to check.</param>
        /// <returns>false for the files that always belong to the release.</returns>
        public static bool IsCustomizable(string path)
        {
            return !ProgramFileEndings.Any(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        ///     Reads the current state of a file.
        /// </summary>
        /// <param name="path">file to read.</param>
        /// <returns>hash and JSON content of the file.</returns>
        public static ReleaseFile Read(string path)
        {
            var isText = Path.GetExtension(path).ToLowerInvariant() is ".json" or ".txt";
            return new ReleaseFile(
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                isText ? TryParseJson(File.ReadAllText(path)) : null);
        }

        private static JToken? TryParseJson(string content)
        {
            try
            {
                return JsonConvert.DeserializeObject<JToken>(content, SerializerSettings) as JContainer;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
