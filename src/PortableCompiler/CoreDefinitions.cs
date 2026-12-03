using PeLibrary;

namespace PortableCompiler
{
    // ArrayTypeRefs.CoreDefinition, cached per compile (BundleImages): CoreLib's TypeDef row for a CLI
    // primitive element. The lookup scans every TypeDef row of the image and depends on nothing else, so
    // the cached answer is the same; repeating the scan was a large share of a big build (Stage 599's
    // calendar entry), in Edge most of all.
    internal static class CoreDefinitions
    {
        internal static int Find(BundleImages bundle, byte[] image, int[] streams, int[] methods, int element)
        {
            if (element < 0 || element >= 0x20) return ArrayTypeRefs.CoreDefinition(image, streams, methods, element);
            int slot = 0;
            while (slot < bundle.CoreDefinitionImages.Length && bundle.CoreDefinitionImages[slot] != image) slot++;
            if (slot == bundle.CoreDefinitionImages.Length)
            {
                var images = new byte[slot + 1][];
                var rows = new int[slot + 1][];
                for (int i = 0; i < slot; i++) { images[i] = bundle.CoreDefinitionImages[i]; rows[i] = bundle.CoreDefinitionRows[i]; }
                images[slot] = image;
                rows[slot] = new int[0x20];
                for (int i = 0; i < rows[slot].Length; i++) rows[slot][i] = int.MinValue;
                bundle.CoreDefinitionImages = images;
                bundle.CoreDefinitionRows = rows;
            }
            int[] cache = bundle.CoreDefinitionRows[slot];
            int row = cache[element];
            if (row == int.MinValue) cache[element] = row = ArrayTypeRefs.CoreDefinition(image, streams, methods, element);
            return row;
        }
    }
}
