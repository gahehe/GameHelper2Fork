namespace PreloadAlert
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Numerics;
    using Newtonsoft.Json;

    /// <summary>
    ///     The list that comes with the plugin. Names and paths are from the game's WorldAreas,
    ///     MonsterVarieties and Chests tables (1.0.1).
    /// </summary>
    internal static class DefaultPreloads
    {
        private const string ResourceName = "default_preloads.json";

        public static IEnumerable<KeyValuePair<string, PreloadInfo>> Load()
        {
            foreach (var group in ReadGroups())
            {
                var color = new Vector4(group.Color[0], group.Color[1], group.Color[2], group.Color[3]);
                foreach (var (path, name) in group.Entries)
                {
                    yield return new(path, new PreloadInfo(string.Format(group.Label, name), color, false, true));
                }
            }
        }

        private static List<Group> ReadGroups()
        {
            var assembly = typeof(DefaultPreloads).Assembly;
            var name = Array.Find(assembly.GetManifestResourceNames(), n => n.EndsWith(ResourceName, StringComparison.Ordinal));
            using var stream = name == null ? null : assembly.GetManifestResourceStream(name);
            if (stream == null)
            {
                return [];
            }

            using var reader = new StreamReader(stream);
            return JsonConvert.DeserializeObject<List<Group>>(reader.ReadToEnd()) ?? [];
        }

        private sealed record Group(string Label, float[] Color, Dictionary<string, string> Entries);
    }
}
