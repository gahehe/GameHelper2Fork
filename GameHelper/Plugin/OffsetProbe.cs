// <copyright file="OffsetProbe.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace GameHelper.Plugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Numerics;
    using GameHelper.Utils;
    using GameOffsets.Natives;
    using GameOffsets.Objects.UiElement;

    /// <summary>Result of an offset check.</summary>
    public enum OffsetCheckStatus
    {
        /// <summary>The value was compared with something that has to agree, and it does.</summary>
        Ok,

        /// <summary>The value does not agree, so the offset is most likely wrong.</summary>
        Broken,

        /// <summary>The value cannot be checked right now. This never means that it is fine.</summary>
        NotChecked,
    }

    /// <summary>One line in the OffsetHelper window.</summary>
    /// <param name="Name">What was checked.</param>
    /// <param name="Status">The result.</param>
    /// <param name="Detail">What was found, where it may have moved, or what to do to check it.</param>
    public sealed record OffsetCheck(string Name, OffsetCheckStatus Status, string Detail);

    /// <summary>
    ///     How to recognise a game window, closed or open.
    /// </summary>
    /// <param name="MinChildren">Least number of children the window has.</param>
    /// <param name="Size">Unscaled size of the element at <paramref name="Path" />. A height of 0 means that it depends on the content.</param>
    /// <param name="IsMinimumSize">Whether the size may be larger, for content that grows with game updates.</param>
    /// <param name="Path">Child indexes inside the window that lead to the measured element. Empty for the window itself.</param>
    public sealed record WindowShape(int MinChildren, Vector2 Size, bool IsMinimumSize = false, params int[] Path);

    /// <summary>
    ///     Offset checks that the core and the plugins share. Call them on the render thread while in game.
    /// </summary>
    public static class OffsetProbe
    {
        private const int FirstWindowPointer = 0x300;
        private const int LastWindowPointer = 0x1400;
        private const int MaxElements = 6000;

        private static IntPtr GameUiBase
        {
            get
            {
                var address = Core.States.InGameStateObject.GameUi.Address;
                return address != IntPtr.Zero && Core.GHSettings.IsTaiwanClient ? address - 0x08 : address;
            }
        }

        /// <summary>
        ///     Checks that a pointer in GameUi leads to the expected window. When it does not, every pointer
        ///     in GameUi is searched for a window of that shape.
        /// </summary>
        /// <param name="name">Name of the window.</param>
        /// <param name="pointerOffset">Offset of the pointer in GameUi.</param>
        /// <param name="shape">How to recognise the window.</param>
        /// <returns>the result.</returns>
        public static OffsetCheck Window(string name, int pointerOffset, WindowShape shape)
        {
            if (GameUiBase == IntPtr.Zero)
            {
                return new OffsetCheck(name, OffsetCheckStatus.NotChecked, "needs the game UI");
            }

            if (HasShape(ReadPointer(GameUiBase + pointerOffset), shape))
            {
                return new OffsetCheck(name, OffsetCheckStatus.Ok, $"GameUi +0x{pointerOffset:X}");
            }

            var found = Enumerable.Range(0, (LastWindowPointer - FirstWindowPointer) / 8)
                .Select(i => FirstWindowPointer + (i * 8))
                .Where(offset => HasShape(ReadPointer(GameUiBase + offset), shape))
                .ToList();
            return new OffsetCheck(name, OffsetCheckStatus.Broken, Moved($"GameUi +0x{pointerOffset:X}", pointerOffset, found));
        }

        /// <summary>
        ///     Checks that UI elements keep their text at the given offset. When they do not, the offset that
        ///     gives the most readable texts is suggested.
        /// </summary>
        /// <param name="name">Name of the check.</param>
        /// <param name="offset">Offset of the text in a UI element.</param>
        /// <returns>the result.</returns>
        public static OffsetCheck UiText(string name, int offset)
        {
            const int enough = 5;
            var elements = Elements(onlyVisible: false).Take(1500).ToList();
            var count = CountTexts(elements, offset);
            if (count >= enough)
            {
                return new OffsetCheck(name, OffsetCheckStatus.Ok, $"+0x{offset:X}, {count} readable texts in {elements.Count} elements");
            }

            var best = Enumerable.Range(0, 0x40).Select(i => 0x2C0 + (i * 8))
                .Select(o => (Offset: o, Count: CountTexts(elements, o)))
                .MaxBy(o => o.Count);
            return new OffsetCheck(
                name,
                OffsetCheckStatus.Broken,
                Moved($"+0x{offset:X} ({count} readable texts)", offset, best.Count >= enough ? [best.Offset] : []));
        }

        /// <summary>Searches the visible UI for a text.</summary>
        /// <param name="textOffset">Offset of the text in a UI element.</param>
        /// <param name="isMatch">Condition on the text.</param>
        /// <returns>true when a visible element has such a text.</returns>
        public static bool IsTextVisible(int textOffset, Func<string, bool> isMatch) =>
            Elements(onlyVisible: true).Any(element => ReadText(element + textOffset) is { Length: > 0 } text && isMatch(text));

        /// <summary>Describes a wrong offset and where its value was found.</summary>
        /// <param name="current">The offset in use.</param>
        /// <param name="offset">The offset in use, to calculate the shift.</param>
        /// <param name="found">Offsets where the value was found.</param>
        /// <returns>the description.</returns>
        internal static string Moved(string current, int offset, IReadOnlyList<int> found) => found.Count switch
        {
            0 => $"wrong at {current}, not found nearby",
            1 => $"wrong at {current}, found at +0x{found[0]:X} (moved by {(found[0] < offset ? "-" : "+")}0x{Math.Abs(found[0] - offset):X})",
            _ => $"wrong at {current}, possible: {string.Join(", ", found.Take(6).Select(f => $"+0x{f:X}"))}",
        };

        /// <summary>Reads printable text from a std::wstring, or an empty string.</summary>
        /// <param name="address">Address of the std::wstring.</param>
        /// <returns>the text.</returns>
        internal static string ReadText(IntPtr address)
        {
            // Check the shape first: reading an arbitrary address as a string would log an error.
            if (!Core.Process.Handle.TryReadMemory<StdWString>(address, out var value) ||
                value.Length is <= 0 or > 1000 || value.Capacity < value.Length || value.Capacity > 4096 ||
                (value.Capacity >= 8 && !Core.Process.Handle.TryReadMemory<short>(value.Buffer, out _)))
            {
                return string.Empty;
            }

            var text = Core.Process.Handle.ReadStdWString(value);
            return text.Any(c => char.IsControl(c) && !char.IsWhiteSpace(c)) ? string.Empty : text;
        }

        private static IntPtr ReadPointer(IntPtr address) =>
            Core.Process.Handle.TryReadMemory<IntPtr>(address, out var value) ? value : IntPtr.Zero;

        private static bool TryReadElement(IntPtr address, out UiElementBaseOffset element)
        {
            element = default;
            return SafeMemoryHandle.IsValidAddress(address) &&
                   Core.Process.Handle.TryReadMemory(address, out element) && element.Self == address;
        }

        private static IntPtr[] Children(in UiElementBaseOffset element)
        {
            var count = element.ChildrensPtr.TotalElements(IntPtr.Size);
            return count is > 0 and < 2048 ? Core.Process.Handle.ReadStdVector<IntPtr>(element.ChildrensPtr) : [];
        }

        private static bool HasShape(IntPtr window, WindowShape shape)
        {
            if (!TryReadElement(window, out var element) || element.ParentPtr != Core.States.InGameStateObject.GameUi.Address)
            {
                return false;
            }

            var children = Children(element);
            if (children.Length < shape.MinChildren)
            {
                return false;
            }

            foreach (var index in shape.Path)
            {
                if (index >= children.Length || !TryReadElement(children[index], out element))
                {
                    return false;
                }

                children = Children(element);
            }

            var size = new Vector2(element.UnscaledSize.X, element.UnscaledSize.Y);
            return shape.IsMinimumSize
                ? size.X >= shape.Size.X && size.Y >= shape.Size.Y
                : Math.Abs(size.X - shape.Size.X) < 2f && (shape.Size.Y == 0f || Math.Abs(size.Y - shape.Size.Y) < 2f);
        }

        private static int CountTexts(List<IntPtr> elements, int offset) =>
            elements.Count(element => ReadText(element + offset).Length >= 3);

        private static IEnumerable<IntPtr> Elements(bool onlyVisible)
        {
            var queue = new Queue<IntPtr>([Core.States.InGameStateObject.GameUi.Address]);
            for (var visited = 0; queue.Count > 0 && visited < MaxElements; visited++)
            {
                var address = queue.Dequeue();
                if (!TryReadElement(address, out var element) || (onlyVisible && !UiElementBaseFuncs.IsVisibleChecker(element.Flags)))
                {
                    continue;
                }

                yield return address;
                foreach (var child in Children(element))
                {
                    queue.Enqueue(child);
                }
            }
        }
    }
}
