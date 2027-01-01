// <copyright file="ChaosTrialReader.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace ChaosTrialHelper
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;

    /// <summary>One row of UltimatumModifiers.dat.</summary>
    /// <param name="Family">Row id without its tier number, the same in every game language.</param>
    /// <param name="Name">Name as the game shows it.</param>
    /// <param name="Tier">Tier from 1 to 5.</param>
    /// <param name="Description">Effect as the game describes it.</param>
    internal sealed record TrialModifier(string Family, string Name, int Tier, string Description);

    /// <summary>The modifiers taken in one trial.</summary>
    /// <param name="Area">Area hash of the trial.</param>
    /// <param name="Modifiers">The taken modifiers.</param>
    internal sealed record ChosenModifiers(string Area, TrialModifier[] Modifiers);

    /// <summary>The Trialmaster's offer.</summary>
    internal sealed class TrialOffer
    {
        /// <summary>Gets the UI element around the whole offer.</summary>
        public long Element { get; init; }

        /// <summary>Gets the offered modifiers from left to right.</summary>
        public (long Element, TrialModifier Modifier)[] Choices { get; init; } = [];

        /// <summary>Gets the modifiers taken in earlier rounds.</summary>
        public TrialModifier[] Held { get; init; } = [];

        /// <summary>Gets the choice the player clicked, or null.</summary>
        public TrialModifier? Selected { get; init; }

        /// <summary>The modifiers in effect once the selected choice is taken. It replaces a lower tier of the same family.</summary>
        public TrialModifier[] HeldAfterChoice()
            => this.Selected == null ? this.Held : [.. this.Held.Where(h => h.Family != this.Selected.Family), this.Selected];
    }

    /// <summary>
    ///     Finds the offer in the visible UI. It hangs under the Trialmaster's world label, whose position
    ///     among the labels changes, so it is recognised by its layout. Verified live on 2027-01-01.
    /// </summary>
    internal sealed class ChaosTrialReader(ChaosTrialMemory memory)
    {
        private const int MaxElements = 5000;
        private const int MaxModifiers = 64;

        // UI element.
        private const int ChildrenFirst = 0x10;
        private const int ChildrenLast = 0x18;
        private const int Flags = 0x168;
        private const int VisibleBit = 11;
        private const int ElementHead = Flags + 4;

        // Children of the offer, and the vectors of (row, table) pointers they hold.
        private const int OfferChildren = 6;
        private const int HeldChild = 2;
        private const int HeldRows = 0x2D0;
        private const int ObjectiveChild = 3;
        private const int ChoicesChild = 2;
        private const int ChoiceRows = 0x350;
        private const int ChoiceRow = 0x568;
        private const int SelectedRow = 0x6D8;

        // UltimatumModifiers.dat row.
        private const int RowId = 0x00;
        private const int RowName = 0x49;
        private const int RowTier = 0x7B;
        private const int RowDescription = 0x7F;
        private const int RowSize = RowDescription + 8;
        private const int MaxDescription = 512;

        private long lastOffer;

        /// <summary>Returns the offer on screen, or null.</summary>
        public TrialOffer? Read(long gameUi)
        {
            var offer = this.TryRead(this.lastOffer);
            if (offer != null)
            {
                return offer;
            }

            this.lastOffer = 0;
            var queue = new Queue<long>([gameUi]);
            for (var visited = 0; queue.Count > 0 && visited < MaxElements; visited++)
            {
                var element = queue.Dequeue();
                var children = this.VisibleChildren(element);
                if (children == null)
                {
                    continue;
                }

                if (children.Length >= OfferChildren && (offer = this.TryRead(element)) != null)
                {
                    this.lastOffer = element;
                    return offer;
                }

                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }

            return null;
        }

        private TrialOffer? TryRead(long element)
        {
            var parts = this.VisibleChildren(element);
            if (parts == null || parts.Length < OfferChildren)
            {
                return null;
            }

            var objective = this.VisibleChildren(parts[ObjectiveChild]);
            if (objective == null || objective.Length <= ChoicesChild)
            {
                return null;
            }

            var list = objective[ChoicesChild];
            var rows = memory.Vector(list + ChoiceRows, MaxModifiers * 2);
            var holder = this.VisibleChildren(list);
            var icons = holder == null || holder.Length == 0 ? null : this.VisibleChildren(holder[0]);
            if (rows.Length == 0 || rows.Length % 2 != 0 || icons == null || icons.Length != rows.Length / 2)
            {
                return null;
            }

            var choices = new (long, TrialModifier)[icons.Length];
            for (var i = 0; i < icons.Length; i++)
            {
                // The icon holds the same row as the list, which ties each name to its place on screen.
                var row = memory.Read(icons[i] + ChoiceRow, 8);
                if (row == null || BitConverter.ToInt64(row, 0) != rows[i * 2] || this.ReadModifier(rows[i * 2]) is not { } modifier)
                {
                    return null;
                }

                choices[i] = (icons[i], modifier);
            }

            var held = new List<TrialModifier>();
            var heldRows = memory.Vector(parts[HeldChild] + HeldRows, MaxModifiers * 2);
            for (var i = 0; i < heldRows.Length; i += 2)
            {
                if (this.ReadModifier(heldRows[i]) is { } modifier)
                {
                    held.Add(modifier);
                }
            }

            // The row can still be the choice of the last round, so it only counts when it is offered now.
            var selected = memory.Read(list + SelectedRow, 8) is { } selectedRow
                ? Array.IndexOf(rows, BitConverter.ToInt64(selectedRow, 0))
                : -1;
            return new TrialOffer
            {
                Element = element,
                Choices = choices,
                Held = held.ToArray(),
                Selected = selected >= 0 && selected % 2 == 0 ? choices[selected / 2].Item2 : null,
            };
        }

        private TrialModifier? ReadModifier(long row)
        {
            var raw = memory.Read(row, RowSize);
            if (raw == null)
            {
                return null;
            }

            var id = memory.Utf16(BitConverter.ToInt64(raw, RowId));
            var name = memory.Utf16(BitConverter.ToInt64(raw, RowName));
            var tier = BitConverter.ToInt32(raw, RowTier);
            return id.Length == 0 || name.Length == 0 || tier is < 1 or > 5
                ? null
                : new TrialModifier(Family(id), name, tier, PlainText(memory.Utf16(BitConverter.ToInt64(raw, RowDescription), MaxDescription)));
        }

        private static string Family(string id) => id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        /// <summary>Turns the game's "[Keyword|shown text]" and "[Keyword]" markup into plain text.</summary>
        private static string PlainText(string text)
            => Regex.Replace(text, @"\[(?:[^|\]]*\|)?([^\]]*)\]", "$1").Replace("\r", string.Empty).Trim();

        /// <summary>Children of an element, or null when the element itself is hidden or unreadable.</summary>
        private long[]? VisibleChildren(long element)
        {
            var head = memory.Read(element, ElementHead);
            return head == null || ((BitConverter.ToInt32(head, Flags) >> VisibleBit) & 1) == 0
                ? null
                : memory.Range(BitConverter.ToInt64(head, ChildrenFirst), BitConverter.ToInt64(head, ChildrenLast), 2048);
        }
    }
}
