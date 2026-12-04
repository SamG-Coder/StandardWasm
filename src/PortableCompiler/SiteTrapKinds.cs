namespace PortableCompiler
{
    // Stage 854 (#232): the kinds of receiver for which a virtual call site's dispatch fails (decision 0196's site traps).
    // A trap that cannot name one class layout names the kind instead, so a trap list tells which shape to fix.
    internal static class SiteTrapKinds
    {
        internal const int Descriptor = 1, HostObject = 2, EnumBox = 3, RootBody = 4, StringArm = 5, ValueArray = 6,
            PrimitiveArray = 7, PrimitiveBox = 8, ValueRoot = 9, ValueBody = 10;

        internal static string Text(int category)
        {
            switch (category)
            {
                case Descriptor: return "runtime Type descriptors (decision 0110: no Type-subclass slot body)";
                case HostObject: return "host objects, which have no Object arm";
                case EnumBox: return "boxed enums";
                case RootBody: return "Object's or String's own body does not bind";
                case StringArm: return "strings (String's implementation does not bind)";
                case ValueArray: return "struct or enum arrays (no SZArrayHelper member for their element)";
                case PrimitiveArray: return "primitive arrays (SZArrayHelper's member does not bind)";
                case PrimitiveBox: return "boxed primitives (the primitive's own body does not bind)";
                case ValueRoot: return "boxed structs without their own override (ValueType's default body)";
                case ValueBody: return "boxed structs whose own body does not bind";
                default: return "unclassified";
            }
        }
    }
}
