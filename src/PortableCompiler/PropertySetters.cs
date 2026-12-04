using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0229: the setter of a property named in a custom attribute blob (ECMA-335 II.22.34 PropertyMap, II.22.33
    // Property, II.22.28 MethodSemantics).
    internal static class PropertySetters
    {
        // The `set_` MethodDef of TypeDef `type`'s property whose name equals the UTF-8 bytes [nameAt, nameAt + length) of
        // `names`, 0 when the type declares none, -1 for malformed metadata.
        internal static int Find(byte[] image, int[] layout, int[] heaps, int type, byte[] names, int nameAt, int length)
        {
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
            if (counts[21] == 0 || counts[23] == 0 || counts[24] == 0) return 0;
            int typeWidth = counts[2] < 65536 ? 2 : 4, propertyWidth = counts[23] < 65536 ? 2 : 4;
            int maps = MetadataTableRows.TableStart(heaps, layout, counts, 21);
            if (maps < 0) return -1;
            int first = 0, last = counts[23] + 1;
            for (int row = 0; row < counts[21]; row++)
            {
                uint at = (uint)(maps + row * (typeWidth + propertyWidth));
                if (AttributeConstructors.ReadRowIndex(image, at, typeWidth) != type) continue;
                first = AttributeConstructors.ReadRowIndex(image, at + (uint)typeWidth, propertyWidth);
                if (row + 1 < counts[21])
                    last = AttributeConstructors.ReadRowIndex(image, at + (uint)(typeWidth + propertyWidth + typeWidth), propertyWidth);
                break;
            }
            if (first == 0) return 0;
            int properties = MetadataTableRows.TableStart(heaps, layout, counts, 23);
            if (properties < 0) return -1;
            int propertyRowWidth = 2 + layout[2] + layout[3];
            for (int property = first; property < last && property <= counts[23]; property++)
            {
                uint at = (uint)(properties + (property - 1) * propertyRowWidth + 2);
                int name = AttributeConstructors.ReadRowIndex(image, at, layout[2]);
                if (!Equal(image, heaps, name, names, nameAt, length)) continue;
                return SetterOf(image, layout, heaps, counts, property);
            }
            return 0;
        }

        private static bool Equal(byte[] image, int[] heaps, int name, byte[] names, int at, int length)
        {
            if (name < 0 || name >= heaps[3]) return false;
            int start = heaps[2] + name;
            for (int i = 0; i < length; i++)
                if (start + i >= heaps[2] + heaps[3] || image[start + i] != names[at + i]) return false;
            return start + length < heaps[2] + heaps[3] && image[start + length] == 0;
        }

        private static int SetterOf(byte[] image, int[] layout, int[] heaps, int[] counts, int property)
        {
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 24);
            if (table < 0) return -1;
            int methodWidth = counts[6] < 65536 ? 2 : 4;
            int associationWidth = counts[20] < 32768 && counts[23] < 32768 ? 2 : 4;
            int width = 2 + methodWidth + associationWidth;
            for (int index = 0; index < counts[24]; index++)
            {
                uint at = (uint)(table + index * width);
                if (U16(image, at) != 1) continue; // msSemanticsSetter
                int association = AttributeConstructors.ReadRowIndex(image, at + 2 + (uint)methodWidth, associationWidth);
                if (association != (property << 1 | 1)) continue; // HasSemantics tag 1: Property
                return AttributeConstructors.ReadRowIndex(image, at + 2, methodWidth);
            }
            return 0;
        }
    }
}
