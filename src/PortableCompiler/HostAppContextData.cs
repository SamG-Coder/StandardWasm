using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0232 (#232, swarm G1): hostfxr's AppContext properties. The native host calls
    // AppContext.Setup(keys, values, count) before Main, so AppContext.GetData("APP_CONTEXT_BASE_DIRECTORY") answers
    // the app directory and AppContext.BaseDirectory never reaches GetBaseDirectoryCore's Assembly.Location. A JS host
    // can't hand Setup its char** arrays (it can't allocate in the module's heap, decision 0138), so a launcher asks for
    // the export
    //
    //   "\0setAppContextData"(String[] pair) -> ()      AppContext.SetData(pair[0], pair[1])
    //
    // by adding the manifest record [row 0][name "\0setAppContextData"]. The export calls CoreLib's own compiled
    // AppContext.SetData(string, object), so the store holds exactly what Setup would put there, and a later SetData
    // or GetData behaves as on the CLR. Its String[] parameter makes the module export the Main-argument builders
    // (EntryArgumentsWasm), which the host uses to make the pair. A bundle without the record gets no export.
    internal static class HostAppContextData
    {
        internal const string ExportName = "\0setAppContextData";

        // Whether `entries` holds the request record. EntryPoints.Read skips it.
        internal static bool Requested(byte[] entries)
        {
            for (int position = 0; entries.Length - position >= 8;)
            {
                uint length = U32(entries, (uint)position + 4);
                if (length > (uint)(entries.Length - position - 8)) return false;
                if (IsRecord(entries, position)) return true;
                position += 8 + (int)length;
            }
            return false;
        }

        internal static bool IsRecord(byte[] entries, int position)
        {
            if (entries.Length - position < 8 + ExportName.Length || U32(entries, (uint)position) != 0 ||
                U32(entries, (uint)position + 4) != (uint)ExportName.Length) return false;
            for (int i = 0; i < ExportName.Length; i++)
                if (entries[position + 8 + i] != (byte)ExportName[i]) return false;
            return true;
        }

        // found = (bundle index, MethodDef row) of CoreLib's `static void AppContext.SetData(string, object)`, or (-1, 0).
        internal static int FindSetData(BundleImages bundle, int[] found)
        {
            found[0] = -1;
            found[1] = 0;
            for (int owner = 0; owner < bundle.Count; owner++)
            {
                var layout = new int[4];
                var heaps = new int[8];
                var counts = new int[45];
                byte[] image = bundle.Get(owner);
                if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
                if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) continue;
                int type = ObjectLayouts.FindTypeDefinition(image, heaps, layout, "System", "AppContext");
                if (type == 0) return 0;
                var range = new int[2];
                if (ObjectLayouts.MethodRange(image, heaps, layout, type, range) < 0) return 0;
                for (int method = range[0]; method < range[1]; method++)
                {
                    if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, method, 3), "SetData")) continue;
                    // static void SetData(string, object): DEFAULT, 2 parameters, VOID, STRING, OBJECT
                    int blob = MethodDefinitions.ReadColumn(image, layout, method, 4);
                    if (blob <= 0 || blob >= heaps[1]) continue;
                    int at = heaps[0] + blob;
                    if (image[at] == 5 && image[at + 1] == 0x00 && image[at + 2] == 2 && image[at + 3] == 0x01 &&
                        image[at + 4] == 0x0e && image[at + 5] == 0x1c)
                    {
                        found[0] = owner;
                        found[1] = method;
                        return 0;
                    }
                }
                return 0;
            }
            return 0;
        }

        // The export's body: [String[] pair] -> SetData(pair[0], pair[1]). `setData` is the Wasm function index.
        internal static int WriteFunction(byte[] code, int used, int stringArray, int setData)
        {
            if (code.Length - used < 32) return -3;
            int heap = WasmBinary.HeapType(stringArray);
            code[used++] = 0; // no local declarations
            for (int index = 0; index < 2; index++)
            {
                code[used++] = 0x20; code[used++] = 0;           // local.get 0
                code[used++] = 0x41; code[used++] = (byte)index; // i32.const index
                code[used++] = 0xfb; code[used++] = 0x0b;        // array.get String[]
                used = WasmBinary.Unsigned(code, used, heap);
            }
            code[used++] = 0x10; // call AppContext.SetData
            used = WasmBinary.Unsigned(code, used, setData);
            code[used++] = 0x0b;
            return used;
        }

        // The entry-manifest record WasmBinary.WriteModule reads for the export: [row u32][name length u32][name].
        internal static byte[] AppendEntry(byte[] entries)
        {
            var grown = new byte[entries.Length + 8 + ExportName.Length];
            for (int i = 0; i < entries.Length; i++) grown[i] = entries[i];
            grown[entries.Length + 4] = (byte)ExportName.Length;
            for (int i = 0; i < ExportName.Length; i++) grown[entries.Length + 8 + i] = (byte)ExportName[i];
            return grown;
        }
    }
}
