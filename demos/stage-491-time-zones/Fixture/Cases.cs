using System;

namespace TimeZonesFixture
{
    // Stage 491 (lane E of #329, decision 0155): the launch time zone from Windows' recorded data, for a fixed list of zones
    // (Zone.Keys): UTC, Pacific, GMT (London), AUS Eastern, India (+5:30) and Lord Howe (a 30-minute daylight shift). For
    // each zone, ZoneN_Rules reads the current year's rules and names, ZoneN_Seasons and ZoneN_Transitions convert local times to UTC
    // in both seasons and around both of the year's transitions. In Edge, Zone answers through the launch with its time zone
    // pinned to the zone (GetDynamicTimeZoneInformation, TzSpecificLocalTimeToSystemTime); in the oracle, Zone names the
    // Windows key explicitly (GetTimeZoneInformationForYear, TzSpecificLocalTimeToSystemTimeEx), so the machine's own
    // zone is never used. Each case packs up to six fields of -100..899 into one long (see Pack).
    public static unsafe class Cases
    {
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

        // Bias / 10, standard and daylight biases, the standard and daylight names, and the rule dates (month * 10 + week).
        private static long Rules(int zone)
        {
            byte* information = stackalloc byte[432];
            Zone.Rules(zone, information);
            ushort* standard = (ushort*)(information + 68), daylight = (ushort*)(information + 152);
            long packed = Pack(0, *(int*)information / 10);
            packed = Pack(packed, *(int*)(information + 84) / 10 * 10 + *(int*)(information + 168) / 10 % 10);
            packed = Pack(packed, Hash(information + 4, 32));
            packed = Pack(packed, Hash(information + 88, 32));
            packed = Pack(packed, standard[1] * 10 + standard[3]);
            return Pack(packed, daylight[1] * 10 + daylight[3]);
        }

        // A rule's day of a year: week (5 = last) of the month, on the rule's day of week.
        private static int RuleDay(ushort* rule, int year)
        {
            int month = rule[1], dayOfWeek = rule[2], week = rule[3];
            int first = DayOfWeek(year, month, 1);
            int day = 1 + (dayOfWeek - first + 7) % 7 + 7 * (week - 1);
            int days = month == 2 ? (year % 4 == 0 ? 29 : 28) : month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;
            while (day > days) day -= 7;
            return day;
        }

        // Sakamoto's day of week (0 = Sunday).
        private static int DayOfWeek(int year, int month, int day)
        {
            int[] offsets = { 0, 3, 2, 5, 0, 3, 5, 1, 4, 6, 2, 4 };
            if (month < 3) year--;
            return (year + year / 4 - year / 100 + year / 400 + offsets[month - 1] + day) % 7;
        }

        // UTC day * 25 + hour, then minute / 10, of a local time; -1 when the conversion fails.
        private static long Convert(long packed, int zone, int year, int month, int day, int hour, int minute)
        {
            ushort* local = stackalloc ushort[8];
            ushort* universal = stackalloc ushort[8];
            local[0] = (ushort)year; local[1] = (ushort)month; local[2] = 0; local[3] = (ushort)day;
            local[4] = (ushort)hour; local[5] = (ushort)minute; local[6] = 0; local[7] = 0;
            if (!Zone.ToUniversal(zone, local, universal)) return Pack(packed, -1);
            return Pack(packed, (universal[3] % 32) * 25 + universal[4]) * 10 + universal[5] / 10;
        }

        // Mid-January and mid-July noon: one local time in each season.
        private static long Seasons(int zone)
        {
            int year = Zone.Year;
            return Convert(Convert(0, zone, year, 1, 15, 12, 0), zone, year, 7, 15, 12, 0);
        }

        // For each transition of the year, local times inside the skipped or repeated time: 15 minutes past the daylight
        // rule's hour, and 30 and 45 minutes past the hour before the standard rule's hour (Lord Howe's shift is 30 minutes).
        private static long Transitions(int zone)
        {
            byte* information = stackalloc byte[432];
            Zone.Rules(zone, information);
            int year = Zone.Year;
            ushort* standard = (ushort*)(information + 68), daylight = (ushort*)(information + 152);
            if (standard[1] == 0 || daylight[1] == 0) return 0;
            int startDay = RuleDay(daylight, year), endDay = RuleDay(standard, year);
            long packed = Convert(0, zone, year, daylight[1], startDay, daylight[4], 15);
            packed = Convert(packed, zone, year, standard[1], endDay, standard[4] == 0 ? 0 : standard[4] - 1, 30);
            return Convert(packed, zone, year, standard[1], endDay, standard[4] == 0 ? 0 : standard[4] - 1, 45);
        }

        public static long Zone0_Rules() => Rules(0);
        public static long Zone0_Seasons() => Seasons(0);
        public static long Zone0_Transitions() => Transitions(0);
        public static long Zone1_Rules() => Rules(1);
        public static long Zone1_Seasons() => Seasons(1);
        public static long Zone1_Transitions() => Transitions(1);
        public static long Zone2_Rules() => Rules(2);
        public static long Zone2_Seasons() => Seasons(2);
        public static long Zone2_Transitions() => Transitions(2);
        public static long Zone3_Rules() => Rules(3);
        public static long Zone3_Seasons() => Seasons(3);
        public static long Zone3_Transitions() => Transitions(3);
        public static long Zone4_Rules() => Rules(4);
        public static long Zone4_Seasons() => Seasons(4);
        public static long Zone4_Transitions() => Transitions(4);
        public static long Zone5_Rules() => Rules(5);
        public static long Zone5_Seasons() => Seasons(5);
        public static long Zone5_Transitions() => Transitions(5);
    }
}
