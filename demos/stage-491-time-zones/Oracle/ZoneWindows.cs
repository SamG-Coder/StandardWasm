using System.Runtime.InteropServices;

namespace TimeZonesFixture
{
    // The oracle's Zone: the named Windows key, never the machine's own zone. GetTimeZoneInformationForYear gives the key's
    // rules and names for the year, laid out as the dynamic call's DYNAMIC_TIME_ZONE_INFORMATION prefix, and
    // TzSpecificLocalTimeToSystemTimeEx converts with the key's dynamic rules.
    internal static unsafe class Zone
    {
        // The fixed list; verify.mjs pins Edge to the IANA id each key maps to.
        internal static readonly string[] Keys = ["UTC", "Pacific Standard Time", "GMT Standard Time", "AUS Eastern Standard Time",
            "India Standard Time", "Lord Howe Standard Time"];

        [DllImport("kernel32")] private static extern int GetTimeZoneInformationForYear(ushort year, byte* dynamic, byte* information);
        [DllImport("kernel32")] private static extern int TzSpecificLocalTimeToSystemTimeEx(byte* dynamic, ushort* local, ushort* universal);

        internal static int Year => DateTime.UtcNow.Year;

        // DYNAMIC_TIME_ZONE_INFORMATION naming the key (432 bytes; TimeZoneKeyName at 172).
        private static void Dynamic(int zone, byte* dynamic)
        {
            for (int i = 0; i < 432; i++) dynamic[i] = 0;
            string key = Keys[zone];
            for (int i = 0; i < key.Length; i++) ((char*)(dynamic + 172))[i] = key[i];
        }

        internal static void Rules(int zone, byte* information)
        {
            byte* dynamic = stackalloc byte[432];
            Dynamic(zone, dynamic);
            for (int i = 0; i < 432; i++) information[i] = 0;
            if (GetTimeZoneInformationForYear((ushort)Year, dynamic, information) == 0)
                throw new InvalidOperationException("GetTimeZoneInformationForYear failed for " + Keys[zone]);
        }

        internal static bool ToUniversal(int zone, ushort* local, ushort* universal)
        {
            byte* dynamic = stackalloc byte[432];
            Dynamic(zone, dynamic);
            return TzSpecificLocalTimeToSystemTimeEx(dynamic, local, universal) != 0;
        }
    }
}
