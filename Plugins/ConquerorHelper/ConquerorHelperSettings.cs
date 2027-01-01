// <copyright file="ConquerorHelperSettings.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ConquerorHelper
{
    using GameHelper.Plugin;

    /// <summary>Saved ConquerorHelper settings.</summary>
    public sealed class ConquerorHelperSettings : IPSettings
    {
        /// <summary>Show the suggested army beside the mission window and the army panel.</summary>
        public bool ShowAdvice = true;

        /// <summary>Mark the troops to swap on the army panel.</summary>
        public bool ShowSwaps = true;

        /// <summary>Write the suggested troop on each battlefield outline.</summary>
        public bool ShowOutlineLabels = true;

        /// <summary>Label the recruit offers on the world map that can still be hired.</summary>
        public bool ShowOffers = true;

        /// <summary>Record each battle's estimate and real losses.</summary>
        public bool LogBattles = true;
    }
}
