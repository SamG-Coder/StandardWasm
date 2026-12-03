namespace FrameLibrary
{
    // Win32 structs and an enum defined in another assembly, so the fixture's P/Invoke signatures
    // reach them through TypeRefs, as System.Private.Windows.GdiPlus reaches CsWin32's GpImage.
    public struct FILETIME { public uint dwLowDateTime, dwHighDateTime; }

    public struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
    }

    public enum ImageType { Unknown, Bitmap, Metafile }
}
