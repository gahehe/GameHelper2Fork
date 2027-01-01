// <copyright file="ChaosTrialHelperSettings.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System.Collections.Generic;
    using GameHelper.Plugin;

    /// <summary>Saved ChaosTrialHelper settings.</summary>
    public sealed class ChaosTrialHelperSettings : IPSettings
    {
        /// <summary>Draw a colored ring around each offered modifier.</summary>
        public bool ShowMarks = true;

        /// <summary>List the offered modifiers with a reason beside the offer.</summary>
        public bool ShowPanel = true;

        /// <summary>List the modifiers taken so far at the left screen edge during the trial.</summary>
        public bool ShowChosen = true;

        /// <summary>Add the game's description to the list of taken modifiers.</summary>
        public bool ShowChosenDescriptions = true;

        /// <summary>Top of the list of taken modifiers, in percent of the screen height.</summary>
        public float ChosenTopPercent = 25f;

        /// <summary>Ratings the player changed, by modifier family.</summary>
        public Dictionary<string, TrialRating> Ratings = [];
    }
}
