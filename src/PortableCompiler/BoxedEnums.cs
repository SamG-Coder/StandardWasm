using PeLibrary;

namespace PortableCompiler
{
    internal static class BoxedEnums
    {
        private const int ElementBits = 5;
        internal const int ElementMask = (1 << ElementBits) - 1;

        internal static bool IsTag(int tag) => tag > ElementMask;

        internal static int Descriptor(int tag) => (tag >> ElementBits) - 1;

        internal static int Implements(BundleImages bundle, int[] objects, int type)
        {
            if (!ObjectLayouts.IsInterface(objects, type)) return 0;
            int arity = ObjectLayouts.ArgumentCount(objects, type);
            var required = new int[2 + arity];
            required[0] = ObjectLayouts.AssemblyOf(objects, type);
            required[1] = ObjectLayouts.TypeDef(objects, type);
            for (int index = 0; index < arity; index++) required[index + 2] = ObjectLayouts.Argument(objects, type, index);
            return BundleConstraints.ImplementsCoreEnum(bundle, objects, required);
        }

        // 1 when the interface slot (declaredOwner, declaredRow) of `declared` is an IConvertible member that System.Enum
        // implements as the underlying primitive does: ToBoolean, ToChar, ToSByte through ToUInt64, ToSingle, ToDouble and
        // ToDecimal are `Convert.ToX(GetValue())`, where GetValue is the boxed underlying value, so they run that
        // primitive's IConvertible body; GetTypeCode returns the underlying type's code, as the primitive's does.
        // ToString, ToType and ToDateTime differ (names, the conversion target, the exception text) and give 0.
        internal static int DelegatesToUnderlying(BundleImages bundle, int[] objects, int declared, int declaredOwner, int declaredRow)
        {
            var name = new int[1];
            byte[] image = CoreInterfaceMember(bundle, objects, declared, declaredOwner, declaredRow, "IConvertible", name);
            if (image == null) return name[0];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, new int[4], heaps) < 0) return -1;
            foreach (string member in UnderlyingMembers)
                if (ImageBytes.MatchesAscii(image, heaps, (uint)name[0], member)) return 1;
            return 0;
        }

        // Stage 901: 1 when (declaredOwner, declaredRow) is CoreLib's ISpanFormattable.TryFormat.
        internal static int IsSpanTryFormat(BundleImages bundle, int[] objects, int declared, int declaredOwner, int declaredRow)
        {
            var name = new int[1];
            byte[] image = CoreInterfaceMember(bundle, objects, declared, declaredOwner, declaredRow, "ISpanFormattable", name);
            if (image == null) return name[0];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, new int[4], heaps) < 0) return -1;
            return ImageBytes.MatchesAscii(image, heaps, (uint)name[0], "TryFormat") ? 1 : 0;
        }

        // Stage 902: 1 when (declaredOwner, declaredRow) is CoreLib's IFormattable.ToString(string, IFormatProvider).
        internal static int IsFormattableToString(BundleImages bundle, int[] objects, int declared, int declaredOwner, int declaredRow)
        {
            var name = new int[1];
            byte[] image = CoreInterfaceMember(bundle, objects, declared, declaredOwner, declaredRow, "IFormattable", name);
            if (image == null) return name[0];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, new int[4], heaps) < 0) return -1;
            return ImageBytes.MatchesAscii(image, heaps, (uint)name[0], "ToString") ? 1 : 0;
        }

        // The declaring image when the slot (declaredOwner, declaredRow) of non-generic interface `declared` is a member of
        // CoreLib's System.`interfaceName`, with its name's string index in name[0]; otherwise null, with name[0] = 0 (not
        // that member) or a negative status.
        private static byte[] CoreInterfaceMember(BundleImages bundle, int[] objects, int declared, int declaredOwner,
            int declaredRow, string interfaceName, int[] name)
        {
            name[0] = 0;
            if (!ObjectLayouts.IsInterface(objects, declared) || ObjectLayouts.ArgumentCount(objects, declared) != 0) return null;
            byte[] image = bundle.Get(declaredOwner);
            var layout = new int[4];
            var heaps = new int[8];
            var counts = new int[45];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) { name[0] = -1; return null; }
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0) { name[0] = -1; return null; }
            int owner = ObjectLayouts.Owner(image, heaps, layout, declaredRow, false);
            if (owner < 1 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner, "System", interfaceName)) return null;
            name[0] = MethodDefinitions.ReadColumn(image, layout, declaredRow, 3);
            return image;
        }

        private static readonly string[] UnderlyingMembers =
        {
            "GetTypeCode", "ToBoolean", "ToChar", "ToSByte", "ToByte", "ToInt16", "ToUInt16", "ToInt32", "ToUInt32",
            "ToInt64", "ToUInt64", "ToSingle", "ToDouble", "ToDecimal"
        };

        internal static int Bind(BundleImages bundle, int[] objects, int type, int[] globals)
        {
            var identity = new int[2];
            ObjectLayouts.EnumIdentity(objects, type, identity);
            byte[] image = bundle.Get(identity[0]);
            var layout = new int[4];
            var heaps = new int[8];
            var shape = new int[5];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int status = ObjectLayouts.ReadShape(image, heaps, layout, identity[1], shape, true);
            if (status <= 0) return status < 0 ? status : -2;
            int element = EnumStorage.ReadElement(image, heaps, layout, shape[0], shape[1], shape[1] + shape[2]);
            if (element < 0) return element;
            int descriptor = RuntimeTypeTokens.BindIdentity(globals, identity[0], identity[1]);
            if (descriptor < 0) return descriptor;
            if (descriptor >= (int.MaxValue >> ElementBits)) return -3;
            // Store the signed CLR element as well as the original type. The
            // scalar stack storage by itself cannot distinguish Int32 from UInt32.
            return ((descriptor + 1) << ElementBits) | element;
        }
    }
}
