namespace PinnedConstructorReceivers
{
    public struct DynamicZoneInformation
    {
        public int Bias, StandardBias, DaylightBias, Flags;
    }

    // CoreLib's TIME_ZONE_INFORMATION shape: the constructor pins its own receiver and copies a prefix of the source.
    public unsafe struct ZoneInformation
    {
        public int Bias, StandardBias, DaylightBias;

        public ZoneInformation(in DynamicZoneInformation source)
        {
            fixed (ZoneInformation* to = &this)
            fixed (DynamicZoneInformation* from = &source)
            {
                *to = *(ZoneInformation*)from;
            }
        }
    }

    // The same copy written field by field, which compiles.
    public struct CopiedZone
    {
        public int Bias, StandardBias, DaylightBias;

        public CopiedZone(in DynamicZoneInformation source)
        {
            Bias = source.Bias;
            StandardBias = source.StandardBias;
            DaylightBias = source.DaylightBias;
        }
    }

    public static class Kernels
    {
        public static int FieldCopy()
        {
            var source = new DynamicZoneInformation { Bias = -60, StandardBias = 5, DaylightBias = -30, Flags = 9 };
            var copy = new CopiedZone(source);
            return copy.Bias * 10000 + copy.StandardBias * 100 + copy.DaylightBias;
        }

        public static int RejectPinnedReceiver()
        {
            var source = new DynamicZoneInformation { Bias = -60, StandardBias = 5, DaylightBias = -30 };
            return new ZoneInformation(source).Bias;
        }

        public static int RejectDefaultSource() => new ZoneInformation(default).DaylightBias;
    }
}
