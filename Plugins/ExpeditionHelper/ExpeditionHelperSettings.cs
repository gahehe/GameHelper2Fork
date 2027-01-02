// <copyright file="ExpeditionHelperSettings.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ExpeditionHelper
{
    using System.Collections.Generic;
    using System.Numerics;
    using ClickableTransparentOverlay.Win32;
    using GameHelper.Plugin;

    /// <summary>What the route goes for, besides runeshapes.</summary>
    public enum ExpeditionStrategy
    {
        /// <summary>Everything counts with its value.</summary>
        Balanced,

        /// <summary>Chests count more.</summary>
        Chests,

        /// <summary>Monsters count more.</summary>
        Monsters,
    }

    /// <summary>Saved ExpeditionHelper settings.</summary>
    public sealed class ExpeditionHelperSettings : IPSettings
    {
        /// <summary>Key that calculates the route.</summary>
        public VK RouteKey = VK.F8;

        /// <summary>What the route goes for.</summary>
        public ExpeditionStrategy Strategy = ExpeditionStrategy.Balanced;

        /// <summary>Draw the plan on the ground.</summary>
        public bool ShowOnGround = true;

        /// <summary>Draw the plan on the large map.</summary>
        public bool ShowOnMap = true;

        /// <summary>Draw the blast circle of every planned explosive, not only of the next one.</summary>
        public bool ShowAllCircles = true;

        /// <summary>Exalted Orbs that the loot of one small flag is worth. The other kinds are counted in small flags.</summary>
        public float FlagExalted = 0.1f;

        /// <summary>Exalted Orbs that the random loot of a runeshape is worth, besides its chosen reward.</summary>
        public float RuneshapeExtraExalted = 1f;

        /// <summary>Value that a runeshape adds to everything dug up with it and after it, in percent.</summary>
        public float RemnantBonusPercent = 25f;

        /// <summary>Color of the next explosive.</summary>
        public Vector4 NextColor = new(0.35f, 1f, 0.45f, 1f);

        /// <summary>Color of the explosives after the next one.</summary>
        public Vector4 LaterColor = new(1f, 0.78f, 0.25f, 1f);

        /// <summary>Values the player changed, by kind.</summary>
        public Dictionary<ExpeditionKind, float> Values = [];
    }
}
