using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0226 (lane A, Stage 798): runtime feature switches that .NET's browser-wasm target turns off.
    //
    // A browser-wasm app is published with `EventSourceSupport=false` (the WebAssembly SDK's default), which sets the
    // runtimeconfig property `System.Diagnostics.Tracing.EventSource.IsSupported` to false, and ILLink substitutes every
    // getter declared `[FeatureSwitchDefinition("System.Diagnostics.Tracing.EventSource.IsSupported")]` with that
    // constant. This target is the browser, so it applies the same default the same way: a static `call` to a CoreLib
    // getter whose property carries `[FeatureSwitchDefinition(name)]` with `name` in Disabled folds to `ldc.i4.0`
    // (IsaFolding, decision 0104, which also prunes the branch it feeds). The switch is matched by its declared name,
    // never by member name, so a CoreLib build that renames the property keeps the behaviour, and one that drops the
    // attribute keeps its own runtime check.
    internal static class FeatureSwitches
    {
        // The switches .NET's browser-wasm SDK sets to false by default. Each must be declared on its getter with
        // FeatureSwitchDefinitionAttribute.
        private static readonly string[] Disabled = { "System.Diagnostics.Tracing.EventSource.IsSupported" };

        // Whether MethodDef `row` of a CoreLib image is the getter of a property declared as a Disabled feature switch.
        internal static bool IsDisabledGetter(byte[] image, int[] layout, int[] heaps, int row)
        {
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || counts[24] == 0 || counts[12] == 0 || row < 1 || row > counts[6] ||
                (MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int property = GetterProperty(image, layout, heaps, counts, row);
            return property > 0 && SwitchName(image, layout, heaps, counts, first, property);
        }

        // The Property row whose getter is `method` (MethodSemantics, II.22.28), or 0.
        private static int GetterProperty(byte[] image, int[] layout, int[] heaps, int[] counts, int method)
        {
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 24);
            if (table < 0) return 0;
            int methodWidth = counts[6] < 65536 ? 2 : 4;
            int associationWidth = counts[20] < 32768 && counts[23] < 32768 ? 2 : 4;
            int width = 2 + methodWidth + associationWidth;
            for (int index = 0; index < counts[24]; index++)
            {
                uint at = (uint)(table + index * width);
                if (U16(image, at) != 2) continue; // msSemanticsGetter
                if (AttributeConstructors.ReadRowIndex(image, at + 2, methodWidth) != method) continue;
                int association = AttributeConstructors.ReadRowIndex(image, at + 2 + (uint)methodWidth, associationWidth);
                return (association & 1) == 1 ? association >> 1 : 0; // HasSemantics tag 1: Property
            }
            return 0;
        }

        // Whether Property `property` carries CoreLib's FeatureSwitchDefinitionAttribute naming a Disabled switch.
        private static bool SwitchName(byte[] image, int[] layout, int[] heaps, int[] counts, int first, int property)
        {
            int table = MetadataTableRows.TableStart(heaps, layout, counts, 12);
            if (table < 0) return false;
            int parentWidth = StandaloneSignatures.HasCustomAttribute(counts);
            int blobWidth = layout[3];
            int width = StandaloneSignatures.Width(counts, 12, layout[2], blobWidth);
            int ctorWidth = width - parentWidth - blobWidth;
            for (int index = 0; index < counts[12]; index++)
            {
                uint at = (uint)(table + index * width);
                if (AttributeConstructors.ReadRowIndex(image, at, parentWidth) != (property << 5 | 9)) continue; // Property
                int ctor = AttributeConstructors.ReadRowIndex(image, at + (uint)parentWidth, ctorWidth);
                int owner = AttributeConstructors.ReadType(image, heaps, layout, counts, ctor);
                if (owner <= 0 || (owner & 7) != 0 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first,
                    owner >> 3, "System.Diagnostics.CodeAnalysis", "FeatureSwitchDefinitionAttribute")) continue;
                int payload = AttributeConstructors.ReadRowIndex(image, at + (uint)(width - blobWidth), blobWidth);
                for (int i = 0; i < Disabled.Length; i++)
                    if (PayloadNames(image, heaps, payload, Disabled[i])) return true;
            }
            return false;
        }

        // The attribute blob: prolog 0x0001, then the constructor's one string argument (SerString).
        private static bool PayloadNames(byte[] image, int[] heaps, int blob, string name)
        {
            if (blob < 1 || blob >= heaps[1]) return false;
            int end = heaps[0] + heaps[1];
            var next = new int[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            if (size < 3 || size > end - at || image[at] != 1 || image[at + 1] != 0) return false;
            int length = CompressedUnsigned(image, at + 2, at + size, next);
            if (length != name.Length || length > at + size - next[0]) return false;
            for (int i = 0; i < length; i++)
                if (image[next[0] + i] != name[i]) return false;
            return true;
        }
    }
}
