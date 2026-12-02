using System;
using System.Runtime.InteropServices;

namespace TimeZonesFixture
{
    // Stage 491 (lane E of #329, decision 0155): kernel32 GetDynamicTimeZoneInformation, GetTimeZoneInformation and
    // TzSpecificLocalTimeToSystemTime for the current time zone. The oracle runs on the Windows x86 CLR in the machine's
    // zone; Edge runs with its time zone pinned to the IANA zone Windows maps that key to, so the launch answers from the
    // same Windows key in time-zones.json. Each case packs up to six fields of -100..899 into one long (see Pack).
    public static unsafe class Cases
    {
        [DllImport("kernel32.dll")] private static extern int GetDynamicTimeZoneInformation(byte* information);
        [DllImport("kernel32.dll")] private static extern int GetTimeZoneInformation(byte* information);
        [DllImport("kernel32.dll")] private static extern int TzSpecificLocalTimeToSystemTime(byte* zone, ushort* local, ushort* universal);

        private static long Pack(long packed, int value) => packed * 1000 + value + 100;

        private static int Hash(byte* text, int maximumUnits)
        {
            uint hash = 2166136261;
            for (int i = 0; i < maximumUnits; i++)
            {
                ushort unit = ((ushort*)text)[i];
                if (unit == 0) break;
                hash = (hash ^ unit) * 16777619;
            }
            return (int)(hash % 800);
        }

        // TIME_ZONE_ID (0 unknown, 1 standard, 2 daylight; -1 for TIME_ZONE_ID_INVALID), the biases as minutes / 10, the key
        // name and standard name hashes.
        public static long Dynamic()
        {
            byte* information = stackalloc byte[432];
            int id = GetDynamicTimeZoneInformation(information);
            long packed = Pack(0, id);
            packed = Pack(packed, *(int*)information / 10);
            packed = Pack(packed, *(int*)(information + 84) / 10 * 10 + *(int*)(information + 168) / 10 % 10);
            packed = Pack(packed, Hash(information + 172, 128));
            packed = Pack(packed, Hash(information + 4, 32));
            return Pack(packed, Hash(information + 88, 32));
        }

        // The rule dates: StandardDate and DaylightDate month, day of week, week, and hour.
        public static long RuleDates()
        {
            byte* information = stackalloc byte[432];
            GetDynamicTimeZoneInformation(information);
            ushort* standard = (ushort*)(information + 68), daylight = (ushort*)(information + 152);
            long packed = Pack(0, standard[1] * 10 + standard[2]);
            packed = Pack(packed, standard[3] * 100 + standard[4]);
            packed = Pack(packed, daylight[1] * 10 + daylight[2]);
            packed = Pack(packed, daylight[3] * 100 + daylight[4]);
            return Pack(packed, standard[0] + daylight[0]);
        }

        // GetTimeZoneInformation agrees with the dynamic call: id, bias, names.
        public static long Legacy()
        {
            byte* information = stackalloc byte[172];
            int id = GetTimeZoneInformation(information);
            return Pack(Pack(Pack(Pack(0, id), *(int*)information / 10), Hash(information + 4, 32)), Hash(information + 88, 32));
        }

        // TzSpecificLocalTimeToSystemTime(NULL, local): the UTC day and hour * 10 + minute / 10 for a local time.
        private static long Convert(long packed, int year, int month, int day, int hour, int minute)
        {
            ushort* local = stackalloc ushort[8];
            ushort* universal = stackalloc ushort[8];
            local[0] = (ushort)year; local[1] = (ushort)month; local[2] = 0; local[3] = (ushort)day;
            local[4] = (ushort)hour; local[5] = (ushort)minute; local[6] = 0; local[7] = 0;
            int result = TzSpecificLocalTimeToSystemTime(null, local, universal);
            if (result == 0) return Pack(packed, -1);
            return Pack(packed, (universal[3] % 32) * 25 + universal[4]) * 10 + universal[5] / 10;
        }

        // Mid-January and mid-July noon (one in each season), and the local hours around 2026's transitions in the first
        // week of April and October, where southern- and northern-hemisphere rules change.
        public static long Conversions()
        {
            long packed = Convert(0, 2026, 1, 15, 12, 0);
            packed = Convert(packed, 2026, 7, 15, 12, 0);
            return Convert(packed, 2026, 3, 29, 2, 30);
        }

        public static long TransitionHours()
        {
            long packed = Convert(0, 2026, 4, 5, 2, 30);
            packed = Convert(packed, 2026, 10, 4, 2, 30);
            return Convert(packed, 2026, 11, 1, 1, 30);
        }
    }
}
