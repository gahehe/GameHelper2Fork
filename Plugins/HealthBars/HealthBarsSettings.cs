// <copyright file="HealthBarsSettings.cs" company="PlaceholderCompany">
// Copyright (c) PlaceholderCompany. All rights reserved.
// </copyright>

namespace HealthBars
{
    using System.Collections.Generic;
    using System.Numerics;
    using GameHelper.Plugin;

    /// <summary>
    ///     <see cref="HealthBars" /> plugin settings class.
    /// </summary>
    public sealed class HealthBarsSettings : IPSettings
    {
        /// <summary>
        ///     Draw Healthbars when in town.
        /// </summary>
        public bool DrawInTown = true;

        /// <summary>
        ///     Draw Healthbars when in hideout.
        /// </summary>
        public bool DrawInHideout = true;

        /// <summary>
        ///     Draw Healthbars when game is not foreground.
        /// </summary>
        public bool DrawWhenGameInBackground = false;

        /// <summary>
        ///     % health after which monster is cullable per rarity
        /// </summary>
        public int[] CullingStrikeRangePerRarity = [30, 20, 10, 5];

        /// <summary>
        ///     Interpolate entity position to minimize flicker effect.
        /// </summary>
        public bool InterpolatePosition = false;

        /// <summary>
        ///     Interpolate entity position rate to minimize flickering effect.
        /// </summary>
        public int InterpolationRate = 400;

        /// <summary>
        ///     Gets a value indicating if user want to see mana on the healthbar rather than energyshield.
        /// </summary>
        public bool ShowManaRatherThanESOnSelf = false;

        /// <summary>
        ///     Highlight rare and unique monsters that have one of the chosen modifiers.
        /// </summary>
        public bool ShowModWarnings = true;

        /// <summary>
        ///     Healthbar color of a monster with a chosen modifier.
        /// </summary>
        public Vector4 ModHealthbarColor = new(1f, 0.1f, 0.9f, 1f);

        /// <summary>
        ///     Color of the frame around that healthbar.
        /// </summary>
        public Vector4 ModWarningColor = new(1f, 0.45f, 0.35f, 1f);

        /// <summary>
        ///     Modifier families to warn about. Null until the defaults are filled in, because a default
        ///     set would be merged with the saved one and bring back what the user turned off.
        /// </summary>
        public HashSet<string>? WarnedMods;

        /// <summary>
        ///     Healthbar config for monsters.
        /// </summary>
        public Dictionary<string, Config> Monster = new()
        {
            { "white",    new(new(0.5f, 0f, 0f, 1f)) },
            { "magic",    new(new(0f, 0.5f, 1f, 1f), 10f) },
            { "rare",     new(new(1f, 1f, 0f, 1f), 9, true, 16f) },
            { "unique",   new(new(1f, 0.5f, 0f, 1f), 9, true, 16f) },
            { "friendly", new(new(0f, 1f, 0f, 1f)) },
        };

        /// <summary>
        ///     Healthbar config for POI monsters.
        /// </summary>
        public Dictionary<int, Config> POIMonster = new()
        {
            { -1, new(new(0.5f, 0.5f, 0.5f, 0.5f)) },
        };

        /// <summary>
        ///     Healthbar config for player.
        /// </summary>
        public Dictionary<string, Config> Player = new()
        {
            { "self", new(new(1f, 0f, 1f, 1f)) },
            { "leader", new(new(1f, 0f, 1f, 1f)) },
            { "member", new(new(0.5f, 1f, 0.5f, 1f)) },
        };
    }
}
