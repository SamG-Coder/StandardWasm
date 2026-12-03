namespace NativeFrameStructs
{
    // CsWin32's WINDOWPLACEMENT shape: a struct in another assembly with a plain field getter.
    public struct Placement
    {
        public int length;
        public uint flags;
        public uint showCmd;

        public uint ShowCmd => showCmd;
    }
}
