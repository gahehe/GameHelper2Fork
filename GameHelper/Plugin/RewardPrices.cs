// <copyright file="RewardPrices.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Plugin
{
    using System;
    using GameHelper.RemoteObjects.States.InGameStateObjects;

    /// <summary>The price of a reward.</summary>
    /// <param name="Name">name of the item.</param>
    /// <param name="Count">number of items.</param>
    /// <param name="Exalted">price of all of them in Exalted Orbs.</param>
    /// <param name="IsChosen">false when the player has not chosen yet and this is the best choice.</param>
    public sealed record RewardPrice(string Name, int Count, double Exalted, bool IsChosen);

    /// <summary>
    ///     Lets one plugin tell the prices it knows to the others. Plugins are loaded separately, so they
    ///     cannot call each other directly.
    /// </summary>
    public static class RewardPrices
    {
        private static Func<Entity, RewardPrice?>? runeshapes;

        /// <summary>Sets where the prices of runeshapes come from. Pass null when the plugin is disabled.</summary>
        /// <param name="source">finds the price for a remnant.</param>
        public static void ProvideRuneshapes(Func<Entity, RewardPrice?>? source) => runeshapes = source;

        /// <summary>Gets the price of the reward of a remnant, or null when it is unknown.</summary>
        /// <param name="remnant">the remnant.</param>
        /// <returns>the price.</returns>
        public static RewardPrice? ForRuneshape(Entity remnant) => runeshapes?.Invoke(remnant);
    }
}
