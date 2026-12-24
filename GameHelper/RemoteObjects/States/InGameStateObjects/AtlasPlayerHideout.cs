// <copyright file="AtlasPlayerHideout.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.RemoteObjects.States.InGameStateObjects
{
    using System;
    using System.Text.RegularExpressions;

    /// <summary>
    ///     Reward details of another player's hideout on the endgame Atlas.
    /// </summary>
    public sealed class AtlasPlayerHideout
    {
        private static readonly Regex TagMarkup = new(@"<\w+>|[{}]", RegexOptions.Compiled);
        private static readonly Regex LinkMarkup = new(@"\[(?:[^\[\]|]*\|)?([^\[\]|]*)\]", RegexOptions.Compiled);
        private static readonly Regex AccountDiscriminator = new(@"#\d+", RegexOptions.Compiled);

        private AtlasPlayerHideout(string modifiers, string reward)
        {
            this.Modifiers = modifiers;
            this.Reward = reward;
        }

        /// <summary>Gets the modifier line, e.g. "Abyss Modifiers (3 to 5 Maps)".</summary>
        public string Modifiers { get; }

        /// <summary>Gets the reward name, e.g. "Headhunter".</summary>
        public string Reward { get; }

        /// <summary>
        ///     Checks whether a WorldAreas id belongs to another player's hideout. The
        ///     "MapHideoutXxx_Claimable" areas are hideouts the player can unlock, not reward hideouts.
        /// </summary>
        /// <param name="mapId">WorldAreas id of the node.</param>
        /// <returns>true when the node is another player's hideout.</returns>
        internal static bool IsPlayerHideoutId(string mapId) =>
            mapId.StartsWith("PlayerAtlasHideout", StringComparison.Ordinal) ||
            mapId.StartsWith("Hideout", StringComparison.Ordinal);

        /// <summary>
        ///     Parses the node tooltip. The game formats it as
        ///     "{owner}'s Hideout\n{modifiers}\nReward: {reward}" with colour and link markup. The owner
        ///     line is located by its account discriminator (Name#1234) so every client language works.
        /// </summary>
        /// <param name="tooltip">raw tooltip text.</param>
        /// <returns>the parsed details, or null when the text is not a player hideout tooltip.</returns>
        internal static AtlasPlayerHideout? Parse(string tooltip)
        {
            var text = LinkMarkup.Replace(TagMarkup.Replace(tooltip, string.Empty), "$1");
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var owner = Array.FindIndex(lines, line => AccountDiscriminator.IsMatch(line));
            if (owner < 0 || owner + 2 >= lines.Length)
            {
                return null;
            }

            var rewardLine = lines[owner + 2];
            var separator = rewardLine.IndexOfAny([':', '\uFF1A']);
            var reward = rewardLine[(separator + 1)..].Trim();
            return separator < 0 || reward.Length == 0 ? null : new AtlasPlayerHideout(lines[owner + 1], reward);
        }
    }
}
