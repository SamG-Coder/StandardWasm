using System;
using System.Globalization;

namespace CalendarEras
{
    // TaiwanCalendar.GetYear/AddMonths/GetDaysInMonth threw a managed exception in a Wasm trapping build where
    // the CLR returns (lane G, #232). Each case runs one step and turns any exception into a code that names
    // its type, so a wrong throw shows which exception and which step.
    public static class Probe
    {
        private static int Code(Exception e)
        {
            if (e is TypeInitializationException t) return 1000 + (t.InnerException is null ? 0 : Code(t.InnerException));
            if (e is ArgumentOutOfRangeException) return -1;
            if (e is ArgumentNullException) return -2;
            if (e is ArgumentException) return -3;
            if (e is NullReferenceException) return -4;
            if (e is IndexOutOfRangeException) return -5;
            if (e is InvalidCastException) return -6;
            if (e is OverflowException) return -7;
            if (e is InvalidOperationException) return -8;
            if (e is PlatformNotSupportedException) return -9;
            if (e is NotSupportedException) return -10;
            if (e is DivideByZeroException) return -11;
            if (e is FormatException) return -12;
            return -99;
        }

        // The innermost exception's type name and message, folded, to name an exception outside Code's list.
        private static int Describe(Exception e)
        {
            while (e.InnerException != null) e = e.InnerException;
            if (e is DllNotFoundException) return -21;
            if (e is EntryPointNotFoundException) return -22;
            if (e is TypeLoadException load)
            {
                // The type it names, as up to four ASCII letters after its last '.' (or its length when empty).
                string type = load.TypeName;
                int dot = 0;
                for (int i = 0; i < type.Length; i++) if (type[i] == '.') dot = i + 1;
                int hash = type.Length;
                for (int i = dot; i < type.Length && i < dot + 3; i++) hash = hash * 128 + type[i];
                return -hash;
            }
            return e.GetType().Name.Length;
        }

        public static int Initializer()
        {
            try { return new TaiwanCalendar().TwoDigitYearMax; } catch (Exception e) { return Describe(e); }
        }

        private static readonly DateTime Day = new DateTime(2020, 3, 15);

        public static int Construct()
        {
            try { return new TaiwanCalendar().MinSupportedDateTime.Year; } catch (Exception e) { return Code(e); }
        }

        public static int Era()
        {
            try { return new TaiwanCalendar().GetEra(Day); } catch (Exception e) { return Code(e); }
        }

        public static int Year()
        {
            try { return new TaiwanCalendar().GetYear(Day); } catch (Exception e) { return Code(e); }
        }

        public static int Months()
        {
            try { return new TaiwanCalendar().AddMonths(Day, 14).Month; } catch (Exception e) { return Code(e); }
        }

        public static int DaysInMonth()
        {
            try { return new TaiwanCalendar().GetDaysInMonth(109, 2); } catch (Exception e) { return Code(e); }
        }

        public static int Eras()
        {
            try { return new TaiwanCalendar().Eras.Length; } catch (Exception e) { return Code(e); }
        }

        // The Gregorian helpers underneath, without the era table.
        public static int Gregorian()
        {
            try { return new GregorianCalendar().GetYear(Day) + new GregorianCalendar().GetDaysInMonth(2020, 2); }
            catch (Exception e) { return Code(e); }
        }

        public static int DateParts()
        {
            try { return Day.Year * 10000 + Day.Month * 100 + Day.Day + (int)(Day.Ticks % 1000); } catch (Exception e) { return Code(e); }
        }
    }
}
