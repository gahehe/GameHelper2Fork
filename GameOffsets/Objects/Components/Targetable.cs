namespace GameOffsets.Objects.Components
{
    using System.Runtime.InteropServices;

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    public struct TargetableOffsets
    {
        // found this function by checking whats accessing 0x52.
        // 0: First check is on Entity -> IsValid offset (i.e greater than zero).
        // TODO: Make a pattern so we know before league start.
        // PoE2 1.0 moved this flag block +0x18: IsTargetable at 0x69 flips 1 -> 0 when a shrine is
        // used (POE2Radar v0.20.2). The other flags keep their relative positions (unverified).
        [FieldOffset(0x00)] public ComponentHeader Header;
        [FieldOffset(0x69)] public bool IsTargetable; // 1 -> True
        [FieldOffset(0x6A)] public bool IsHighlightable; // Non-Highlightable things can be targetted.
        [FieldOffset(0x6B)] public bool IsTargettedByPlayer;
        [FieldOffset(0x6E)] public bool MeetsQuestState; // 4 -> true
        [FieldOffset(0x70)] public bool NeedsTrue; // 3 -> True
        [FieldOffset(0x71)] public bool HiddenfromPlayer; // 2 -> False
        [FieldOffset(0x72)] public bool NeedsFalse; // 5 -> False
    }
}
