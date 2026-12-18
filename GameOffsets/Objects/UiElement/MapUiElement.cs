namespace GameOffsets.Objects.UiElement
{
    using System.Runtime.InteropServices;
    using Natives;

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    public struct MapUiElementOffset
    {
        [FieldOffset(0x000)] public UiElementBaseOffset UiElementBase;
        [FieldOffset(0x308)] public StdVector Pins; // StdVector<MapPinOffset>, the native map markers
        [FieldOffset(0x350)] public StdTuple2D<float> Shift;
        [FieldOffset(0x358)] public StdTuple2D<float> DefaultShift; // normally v2=(0, -20f) on the large map
        [FieldOffset(0x394)] public float Zoom;
    }

    [StructLayout(LayoutKind.Explicit, Pack = 1, Size = 0x1C)]
    public struct MapPinOffset
    {
        [FieldOffset(0x00)] public uint Icon; // 0 with Flags 0x100 is the local player marker
        [FieldOffset(0x04)] public StdTuple3D<float> WorldPosition;
        [FieldOffset(0x14)] public uint Flags; // bit 0 set once the marker is revealed
    }
}
