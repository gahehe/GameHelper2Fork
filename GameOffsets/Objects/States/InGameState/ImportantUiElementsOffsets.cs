namespace GameOffsets.Objects.States.InGameState
{
    using System;
    using System.Runtime.InteropServices;

    /// <summary>
    ///     All offsets over here are UiElements. The game reorders the children of GameUi while it runs,
    ///     so a window has to be found by its pointer and never by its child index.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    public struct ImportantUiElementsOffsets
    {
        [FieldOffset(0x668)] public IntPtr ChatParentPtr;
        [FieldOffset(0x700)] public IntPtr LeftPanelPtr;
        [FieldOffset(0x708)] public IntPtr RightPanelPtr;
        [FieldOffset(0x770)] public IntPtr PassiveSkillTreePtr;
        [FieldOffset(0x778)] public IntPtr AtlasSkillsPtr;
        [FieldOffset(0x7B0)] public IntPtr GemcuttingPtr;
        [FieldOffset(0x7B8)] public IntPtr SupportGemcuttingPtr;
        [FieldOffset(0x7C8)] public IntPtr WorldMapPtr;
        [FieldOffset(0x808)] public IntPtr MapParentPtr; // large map, minimap
        [FieldOffset(0x958)] public IntPtr RitualPtr;
        [FieldOffset(0x988)] public IntPtr SekhemasTrialMapPtr;
        [FieldOffset(0x9A8)] public IntPtr CurrencyExchangePtr;
        [FieldOffset(0xB88)] public IntPtr ControllerModeMapParentPtr;
        [FieldOffset(0x1070)] public IntPtr TempleConsolePtr;
    }

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    public struct MapParentStruct
    {
        [FieldOffset(0x28)] public IntPtr LargeMapPtr; // 1st child ~ reading from cache location
        [FieldOffset(0x30)] public IntPtr MiniMapPtr; // 2nd child ~ reading from cache location
    }

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    public struct PassiveSkillTreeStruct
    {
        // TODO/Update: cache location isn't working, wait for EA to be over to see if cache location start
        // working again...updated to use NonCache location.
        // [FieldOffset(0x5B0)] public IntPtr SkillTreeNodeUiElements; // 3nd child ~ reading from cache location
        public static int ChildNumber = (3 - 1) * 0x08;
    }
}
