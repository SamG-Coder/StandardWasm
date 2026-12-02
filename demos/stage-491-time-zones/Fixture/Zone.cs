using System;
using System.Runtime.InteropServices;

namespace TimeZonesFixture
{
    // The fixture's Zone: the launch's own time zone, which the runner pins to the case's zone (platform.timeZone), read
    // through the kernel32 entries the WinForms census reaches. The zone index selects nothing here: each Edge run pins
    // one zone and runs only that zone's cases.
    internal static unsafe class Zone
    {
        [DllImport("kernel32.dll")] private static extern int GetDynamicTimeZoneInformation(byte* information);
        [DllImport("kernel32.dll")] private static extern int TzSpecificLocalTimeToSystemTime(byte* zone, ushort* local, ushort* universal);
        [DllImport("kernel32.dll")] private static extern void GetSystemTime(ushort* time);

        internal static int Year
        {
            get
            {
                ushort* now = stackalloc ushort[8];
                GetSystemTime(now);
                return now[0];
            }
        }

        internal static void Rules(int zone, byte* information) => GetDynamicTimeZoneInformation(information);

        internal static bool ToUniversal(int zone, ushort* local, ushort* universal) =>
            TzSpecificLocalTimeToSystemTime(null, local, universal) != 0;
    }
}
