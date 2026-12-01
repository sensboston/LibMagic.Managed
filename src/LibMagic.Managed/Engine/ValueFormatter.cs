// Upstream: src/print.c, src/funcs.c, src/cdf_time.c, src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_fmtdatetime() (src/print.c:309-350), file_fmtdate() (src/print.c:356-376),
// file_fmttime() (src/print.c:378-396), and file_print_leguid() / file_print_beguid()
// (src/funcs.c:949-995), together with cdf_timestamp_to_timespec()
// and helpers cdf_getdays(), cdf_getday(), cdf_getmonth() (src/cdf_time.c:51-145),
// plus MAX_CTIME (src/file.h:172-173) and FILE_T_LOCAL / FILE_T_WINDOWS
// (src/file.h:540-541).
//
// Upstream formats timestamps with gmtime_r()/localtime_r() + asctime_r() in the C
// locale, stripping the trailing newline. To guarantee culture-invariant output and
// support years outside System.DateTime's 0001..9999 range (upstream formats years
// -999..9999 and accepts local-time instants up to MAX_CTIME = 0x3afff487cf even when
// the UTC year is 10000), civil calendar conversion and C-locale asctime formatting
// are implemented directly in integer arithmetic.
//
// Upstream note on FILE_T_WINDOWS overflow (src/print.c:315-318, src/cdf_time.c:121-122):
// file_fmtdatetime() ignores cdf_timestamp_to_timespec()'s -1 return value and reads
// an uninitialized stack `struct timespec ts` when `tm.tm_year > 9999`. Safe C# avoids
// uninitialized stack memory and returns "*Invalid datetime*" on that error path.

using System.Buffers.Binary;
using System.Globalization;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Flags passed to <see cref="ValueFormatter.FormatDateTime"/>, mirroring
/// <c>FILE_T_LOCAL</c> and <c>FILE_T_WINDOWS</c> (src/file.h:540-541).
/// </summary>
[Flags]
internal enum DateTimeFormatFlags
{
    None = 0,

    /// <summary><c>FILE_T_LOCAL</c> (1): interpret timestamp in the configured local timezone.</summary>
    Local = 1,

    /// <summary><c>FILE_T_WINDOWS</c> (2): interpret 64-bit value as 100ns ticks since 1601-01-01.</summary>
    Windows = 2,
}

/// <summary>
/// Port of date and value formatting helpers from <c>src/print.c</c> and <c>src/cdf_time.c</c>.
/// </summary>
internal static class ValueFormatter
{
    /// <summary>
    /// <c>MAX_CTIME</c> on 64-bit <c>time_t</c> platforms (<c>0x3afff487cf</c>, src/file.h:172-173).
    /// </summary>
    internal const long MaxCtime = 0x3afff487cfL;

    /// <summary>Fallback text returned by <c>file_fmtdatetime()</c> when conversion fails (src/print.c:348).</summary>
    internal const string InvalidDateTime = "*Invalid datetime*";

    private const long CdfTimePrecision = 10_000_000L; // CDF_TIME_PREC (src/cdf.h:76)
    private const int CdfBaseYear = 1601;              // CDF_BASE_YEAR (src/cdf.h:77)

    // Lower guard well below year -999 (-93,692,592,000 UTC) with >1 day of slack for any
    // timezone offset, preventing 64-bit integer underflow when adding local UTC offsets.
    private const long MinCandidateUnixSeconds = -93_700_000_000L;

    private const long MinDtoUnixSeconds = -62_135_596_800L; // 0001-01-01T00:00:00Z
    private const long MaxDtoUnixSeconds = 253_402_300_799L; // 9999-12-31T23:59:59Z

    private static readonly string[] DayNames = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    private static readonly string[] MonthNames =
    [
        "Jan", "Feb", "Mar", "Apr", "May", "Jun",
        "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
    ];

    private static readonly int[] MonthDays = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    /// <summary>
    /// Resolves the default timezone when <see cref="MagicOptions.TimeZone"/> is <see langword="null"/>,
    /// honoring the process <c>TZ</c> environment variable like <c>tzset()</c> before falling back to
    /// <see cref="TimeZoneInfo.Local"/>.
    /// </summary>
    public static TimeZoneInfo ResolveDefaultTimeZone() =>
        ResolveTimeZone(Environment.GetEnvironmentVariable("TZ"));

    /// <summary>
    /// Resolves a <c>TZ</c> string to a <see cref="TimeZoneInfo"/>, falling back to
    /// <see cref="TimeZoneInfo.Local"/> when <paramref name="tzValue"/> is null or unrecognized.
    /// </summary>
    internal static TimeZoneInfo ResolveTimeZone(string? tzValue)
    {
        if (tzValue is null)
        {
            return TimeZoneInfo.Local;
        }

        string trimmed = tzValue.Trim();
        if (trimmed.StartsWith(':'))
        {
            trimmed = trimmed[1..].Trim();
        }

        if (trimmed.Length == 0 ||
            string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "GMT", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "UTC0", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "GMT0", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "UCT", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Universal", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Zulu", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Etc/UTC", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Etc/GMT", StringComparison.OrdinalIgnoreCase))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(trimmed);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Local;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Local;
        }
    }

    /// <summary>
    /// Port of <c>file_fmtdatetime()</c> (src/print.c:309-350).
    /// </summary>
    public static string FormatDateTime(ulong value, DateTimeFormatFlags flags, TimeZoneInfo? timeZone = null)
    {
        TimeZoneInfo tz = timeZone ?? ResolveDefaultTimeZone();

        long t;
        if ((flags & DateTimeFormatFlags.Windows) != 0)
        {
            if (!TryCdfTimestampToUnixSeconds(unchecked((long)value), tz, out t))
            {
                return InvalidDateTime;
            }
        }
        else
        {
            t = unchecked((long)value);
        }

        if (t > MaxCtime || t < MinCandidateUnixSeconds)
        {
            return InvalidDateTime;
        }

        long displaySeconds = (flags & DateTimeFormatFlags.Local) != 0
            ? t + GetLocalUtcOffsetSeconds(t, tz)
            : t;

        long days = FloorDiv(displaySeconds, 86400L, out long secOfDay);
        int hour = (int)(secOfDay / 3600L);
        int rem = (int)(secOfDay % 3600L);
        int minute = rem / 60;
        int second = rem % 60;

        CivilFromDays(days, out long year, out int month0To11, out int mday, out int wday);

        // glibc asctime_r() writes into a 26-byte buffer ("%.3s %.3s%3d %.2d:%.2d:%.2d %d\n\0")
        // and returns NULL when the year exceeds 4 characters (< -999 or > 9999).
        if (year < -999 || year > 9999)
        {
            return InvalidDateTime;
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{DayNames[wday]} {MonthNames[month0To11]} {mday,2} {hour:D2}:{minute:D2}:{second:D2} {year}");
    }

    /// <summary>
    /// Port of <c>file_fmtdate()</c> (src/print.c:356-376): formats a 16-bit MS-DOS packed
    /// date as C-locale <c>strftime("%b %d %Y")</c>. Out-of-range month indices (<c>&lt; 0</c>
    /// or <c>&gt; 11</c>) clamp to January (<c>0</c>), and day <c>0..31</c> / year <c>1980..2107</c>
    /// are formatted literally without calendar validation, matching POSIX/glibc <c>strftime</c>.
    /// </summary>
    public static string FormatMsDosDate(ushort v)
    {
        int mday = v & 0x1F;
        int mon = ((v >> 5) & 0x0F) - 1;
        if (mon < 0 || mon > 11)
        {
            mon = 0;
        }

        int year = (v >> 9) + 1980;
        return string.Create(CultureInfo.InvariantCulture, $"{MonthNames[mon]} {mday:D2} {year:D4}");
    }

    /// <summary>
    /// Port of <c>file_fmttime()</c> (src/print.c:378-396): formats a 16-bit MS-DOS packed
    /// time as C-locale <c>strftime("%T")</c> (<c>%H:%M:%S</c>). Out-of-range hour (<c>24..31</c>),
    /// minute (<c>60..63</c>), and second (<c>60, 62</c>) fields are formatted literally without
    /// range rejection, matching POSIX/glibc <c>strftime</c>.
    /// </summary>
    public static string FormatMsDosTime(ushort v)
    {
        int sec = (v & 0x1F) * 2;
        int min = (v >> 5) & 0x3F;
        int hour = v >> 11;
        return string.Create(CultureInfo.InvariantCulture, $"{hour:D2}:{min:D2}:{sec:D2}");
    }

    /// <summary>
    /// Port of <c>file_print_leguid()</c> (src/funcs.c:965-975): formats a 16-byte
    /// mixed-endian Microsoft/EFI GUID (<c>data1</c> LE32, <c>data2</c> LE16, <c>data3</c>
    /// LE16, <c>data4[8]</c> raw) in uppercase <c>XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX</c> form.
    /// </summary>
    public static string FormatLeGuid(ReadOnlySpan<byte> guidBytes)
    {
        if (guidBytes.Length < 16)
        {
            throw new ArgumentException("GUID buffer must be at least 16 bytes.", nameof(guidBytes));
        }

        uint data1 = BinaryPrimitives.ReadUInt32LittleEndian(guidBytes[..4]);
        ushort data2 = BinaryPrimitives.ReadUInt16LittleEndian(guidBytes.Slice(4, 2));
        ushort data3 = BinaryPrimitives.ReadUInt16LittleEndian(guidBytes.Slice(6, 2));
        return FormatGuidFields(data1, data2, data3, guidBytes.Slice(8, 8));
    }

    /// <summary>
    /// Port of <c>file_print_beguid()</c> (src/funcs.c:985-995): formats a 16-byte
    /// RFC 4122 big-endian UUID (<c>data1</c> BE32, <c>data2</c> BE16, <c>data3</c>
    /// BE16, <c>data4[8]</c> raw) in uppercase <c>XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX</c> form.
    /// </summary>
    public static string FormatBeGuid(ReadOnlySpan<byte> guidBytes)
    {
        if (guidBytes.Length < 16)
        {
            throw new ArgumentException("GUID buffer must be at least 16 bytes.", nameof(guidBytes));
        }

        uint data1 = BinaryPrimitives.ReadUInt32BigEndian(guidBytes[..4]);
        ushort data2 = BinaryPrimitives.ReadUInt16BigEndian(guidBytes.Slice(4, 2));
        ushort data3 = BinaryPrimitives.ReadUInt16BigEndian(guidBytes.Slice(6, 2));
        return FormatGuidFields(data1, data2, data3, guidBytes.Slice(8, 8));
    }

    // file_print_guid_impl() (src/funcs.c:949-962).
    private static string FormatGuidFields(uint data1, ushort data2, ushort data3, ReadOnlySpan<byte> data4) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{data1:X8}-{data2:X4}-{data3:X4}-{data4[0]:X2}{data4[1]:X2}-{data4[2]:X2}{data4[3]:X2}{data4[4]:X2}{data4[5]:X2}{data4[6]:X2}{data4[7]:X2}");

    /// <summary>
    /// Port of <c>file_fmtnum(buf, blen, us, 8)</c> (src/print.c:395-411): parses a
    /// NUL-terminated ASCII octal string with C <c>strtoull(..., 8)</c> semantics and
    /// formats it as an unsigned base-10 integer, or <c>*Invalid number*</c> on invalid
    /// characters or 64-bit unsigned overflow.
    /// </summary>
    public static string FormatOctalNumber(ReadOnlySpan<byte> cStringBytes)
    {
        const string InvalidNumber = "*Invalid number*";
        const ulong MaxBeforeShift = ulong.MaxValue >> 3;

        int nul = cStringBytes.IndexOf((byte)0);
        ReadOnlySpan<byte> s = nul < 0 ? cStringBytes : cStringBytes[..nul];
        if (s.IsEmpty)
        {
            // strtoull("", &endptr, 8) leaves *endptr == '\0' and errno == 0, returning 0.
            return "0";
        }

        int i = 0;
        while (i < s.Length && IsAsciiSpace(s[i]))
        {
            i++;
        }

        bool negative = false;
        if (i < s.Length && (s[i] == (byte)'+' || s[i] == (byte)'-'))
        {
            negative = s[i] == (byte)'-';
            i++;
        }

        // If no digits follow optional whitespace/sign, strtoull sets endptr = us (*endptr != '\0').
        if (i >= s.Length || s[i] is < (byte)'0' or > (byte)'7')
        {
            return InvalidNumber;
        }

        ulong val = 0;
        while (i < s.Length)
        {
            byte ch = s[i++];
            if (ch is < (byte)'0' or > (byte)'7')
            {
                return InvalidNumber;
            }

            if (val > MaxBeforeShift)
            {
                return InvalidNumber;
            }

            val = (val << 3) | (uint)(ch - (byte)'0');
        }

        if (negative)
        {
            val = unchecked(0UL - val);
        }

        return val.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsAsciiSpace(byte b) =>
        b is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or 0x0B or 0x0C;

    /// <summary>
    /// Port of <c>cdf_timestamp_to_timespec()</c> (src/cdf_time.c:94-145) together with
    /// <c>cdf_getdays()</c>, <c>cdf_getday()</c>, and <c>cdf_getmonth()</c> (src/cdf_time.c:51-92).
    /// Preserves upstream's exact integer division, month-end boundary behavior, pre-1601
    /// behavior, and <c>mktime(&amp;tm)</c> standard-time (<c>tm_isdst = 0</c>) offset semantics.
    /// </summary>
    internal static bool TryCdfTimestampToUnixSeconds(long t, TimeZoneInfo timeZone, out long unixSeconds)
    {
        t /= CdfTimePrecision;
        int tmSec = (int)(t % 60L);
        t /= 60L;

        int tmMin = (int)(t % 60L);
        t /= 60L;

        int tmHour = (int)(t % 24L);
        t /= 24L;

        // tm.tm_year = CAST(int, CDF_BASE_YEAR + (t / 365)) (src/cdf_time.c:120-122).
        int tmYear = unchecked((int)(CdfBaseYear + (t / 365L)));
        if (tmYear > 9999)
        {
            unixSeconds = 0;
            return false;
        }

        int rdays = CdfGetDays(tmYear);
        t -= rdays - 1;
        int dayParam = unchecked((int)t);
        int tmMday = CdfGetDay(tmYear, dayParam);
        int tmMon = CdfGetMonth(tmYear, dayParam);

        // mktime(&tm) normalizes out-of-range tm_mon / tm_mday / tm_hour / tm_min / tm_sec
        // and interprets the broken-down time as standard local time (tm_isdst = 0).
        long monthCarry = FloorDiv(tmMon, 12L, out long normMon0To11);
        long normYear = tmYear + monthCarry;
        long days = DaysFromCivil(normYear, (int)normMon0To11 + 1, tmMday);
        long utcSec = (days * 86400L) + (tmHour * 3600L) + (tmMin * 60L) + tmSec;

        long standardOffset = GetStandardUtcOffsetSeconds(utcSec, timeZone);
        unixSeconds = utcSec - standardOffset;
        return true;
    }

    // cdf_getdays() (src/cdf_time.c:51-60).
    private static int CdfGetDays(int year)
    {
        int days = 0;
        for (int y = CdfBaseYear; y < year; y++)
        {
            days += (IsLeapYear(y) ? 1 : 0) + 365;
        }

        return days;
    }

    // cdf_getday() (src/cdf_time.c:65-77).
    private static int CdfGetDay(int year, int days)
    {
        for (int m = 0; m < MonthDays.Length; m++)
        {
            int sub = MonthDays[m] + (m == 1 && IsLeapYear(year) ? 1 : 0);
            if (days < sub)
            {
                return days;
            }

            days -= sub;
        }

        return days;
    }

    // cdf_getmonth() (src/cdf_time.c:82-93).
    private static int CdfGetMonth(int year, int days)
    {
        int m = 0;
        for (; m < MonthDays.Length; m++)
        {
            days -= MonthDays[m];
            if (m == 1 && IsLeapYear(year))
            {
                days--;
            }

            if (days <= 0)
            {
                return m;
            }
        }

        return m;
    }

    // isleap(y) (src/cdf_time.c:41-42).
    private static bool IsLeapYear(int year) =>
        (year % 4) == 0 && (((year % 100) != 0) || ((year % 400) == 0));

    private static bool IsUtcEquivalent(TimeZoneInfo timeZone) =>
        ReferenceEquals(timeZone, TimeZoneInfo.Utc) ||
        (timeZone.BaseUtcOffset == TimeSpan.Zero && !timeZone.SupportsDaylightSavingTime);

    private static long GetLocalUtcOffsetSeconds(long unixSeconds, TimeZoneInfo timeZone)
    {
        if (IsUtcEquivalent(timeZone))
        {
            return 0L;
        }

        long clamped = Math.Clamp(unixSeconds, MinDtoUnixSeconds, MaxDtoUnixSeconds);
        TimeSpan offset = timeZone.GetUtcOffset(DateTimeOffset.FromUnixTimeSeconds(clamped));
        return (long)offset.TotalSeconds;
    }

    private static long GetStandardUtcOffsetSeconds(long utcSeconds, TimeZoneInfo timeZone)
    {
        if (IsUtcEquivalent(timeZone))
        {
            return 0L;
        }

        long clamped = Math.Clamp(utcSeconds, MinDtoUnixSeconds, MaxDtoUnixSeconds);
        DateTime approxDate = DateTimeOffset.FromUnixTimeSeconds(clamped).UtcDateTime.Date;
        TimeZoneInfo.AdjustmentRule[] rules = timeZone.GetAdjustmentRules();
        for (int i = 0; i < rules.Length; i++)
        {
            TimeZoneInfo.AdjustmentRule rule = rules[i];
            if (rule.DateStart <= approxDate && approxDate <= rule.DateEnd)
            {
                TimeSpan stdOffset = timeZone.BaseUtcOffset + rule.BaseUtcOffsetDelta;
                return (long)stdOffset.TotalSeconds;
            }
        }

        return (long)timeZone.BaseUtcOffset.TotalSeconds;
    }

    // Proleptic Gregorian civil-to-days conversion (days since 1970-01-01; linear in day `d`).
    private static long DaysFromCivil(long year, int month1To12, int day)
    {
        long y = year - (month1To12 <= 2 ? 1L : 0L);
        long era = FloorDiv(y, 400L, out long yoe);
        long doy = (((153L * (month1To12 + (month1To12 <= 2 ? 9 : -3))) + 2L) / 5L) + day - 1L;
        long doe = (yoe * 365L) + (yoe / 4L) - (yoe / 100L) + doy;
        return (era * 146097L) + doe - 719468L;
    }

    // Proleptic Gregorian days-to-civil conversion (days since 1970-01-01).
    private static void CivilFromDays(
        long daysSinceEpoch,
        out long year,
        out int month0To11,
        out int mday,
        out int wday)
    {
        _ = FloorDiv(daysSinceEpoch + 4L, 7L, out long weekdayRem);
        wday = (int)weekdayRem;

        long z = daysSinceEpoch + 719468L;
        long era = FloorDiv(z, 146097L, out long doe);
        long yoe = (doe - (doe / 1460L) + (doe / 36524L) - (doe / 146096L)) / 365L;
        long y = yoe + (era * 400L);
        long doy = doe - ((365L * yoe) + (yoe / 4L) - (yoe / 100L));
        long mp = ((5L * doy) + 2L) / 153L;
        mday = (int)(doy - (((153L * mp) + 2L) / 5L) + 1L);
        int m = (int)(mp + (mp < 10L ? 3L : -9L));
        if (m <= 2)
        {
            y++;
        }

        year = y;
        month0To11 = m - 1;
    }

    private static long FloorDiv(long a, long b, out long rem)
    {
        long q = a / b;
        rem = a % b;
        if (rem < 0)
        {
            q--;
            rem += b;
        }

        return q;
    }
}
