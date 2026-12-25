// <copyright file="UserChanges.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Launcher
{
    using System.Linq;
    using Newtonsoft.Json.Linq;

    /// <summary>
    ///     Carries the changes that the user made to a released file over to the next release.
    /// </summary>
    public static class UserChanges
    {
        /// <summary>
        ///     Checks whether the user changed the file since it was released.
        /// </summary>
        /// <param name="original">file as it was released, null when it was not part of the release.</param>
        /// <param name="current">file of the user.</param>
        /// <returns>true when the content differs. Formatting of JSON files is ignored.</returns>
        public static bool Exist(ReleaseFile? original, ReleaseFile current)
        {
            return original == null ||
                (original.Sha256 != current.Sha256 &&
                (original.Json == null || !JToken.DeepEquals(original.Json, current.Json)));
        }

        /// <summary>
        ///     Merges the JSON content of the user with the one of the next release.
        ///     The user wins when both changed the same value.
        /// </summary>
        /// <param name="original">released content, null when unknown.</param>
        /// <param name="current">content of the user.</param>
        /// <param name="next">content of the next release.</param>
        /// <returns>merged content.</returns>
        public static JToken Merge(JToken? original, JToken current, JToken next)
        {
            if (original != null && JToken.DeepEquals(original, current))
            {
                return next.DeepClone();
            }

            if (current is not JObject currentObject || next is not JObject nextObject)
            {
                return current.DeepClone();
            }

            var originalObject = original as JObject ?? new JObject();
            var merged = new JObject();
            var names = nextObject.Properties().Concat(currentObject.Properties()).Select(property => property.Name).Distinct();
            foreach (var name in names)
            {
                var originalValue = originalObject[name];
                var currentValue = currentObject[name];
                var nextValue = nextObject[name];
                if (currentValue != null && nextValue != null)
                {
                    merged[name] = Merge(originalValue, currentValue, nextValue);
                }
                else if (currentValue != null)
                {
                    // Added by the user, or removed by the release: keep it unless the user never touched it.
                    if (originalValue == null || !JToken.DeepEquals(originalValue, currentValue))
                    {
                        merged[name] = currentValue.DeepClone();
                    }
                }
                else if (originalValue == null)
                {
                    // Added by the release. When it has an original value the user removed it.
                    merged[name] = nextValue!.DeepClone();
                }
            }

            return merged;
        }
    }
}
