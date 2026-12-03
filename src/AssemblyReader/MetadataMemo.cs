namespace PeLibrary
{
    // The slot of an image's entry in the metadata read memos (CompressedTables.FindWithHeaps,
    // MetadataTableRows.ReadCounts): hashed from the image's length, its PE TimeDateStamp and the read's
    // start. Facades often share a length (WinForms bundles five of 15,696 bytes); a deterministic build
    // derives the stamp from the content, so it tells them apart. A lookup tries Probe slots from there; a
    // new entry takes the first empty one, or else the home slot. The memos compare the image reference,
    // so a collision only costs a re-read.
    internal static class MetadataMemo
    {
        internal const int Slots = 256, Probe = 4;

        internal static int Slot(byte[] image, int start)
        {
            uint stamp = 0;
            if (image.Length >= 0x40)
            {
                uint header = ImageBytes.U32(image, 0x3c);
                if (header <= (uint)image.Length - 12) stamp = ImageBytes.U32(image, header + 8);
            }
            return (int)(((uint)image.Length * 2654435761u ^ stamp * 2246822519u) + (uint)start >> 24);
        }
    }
}
