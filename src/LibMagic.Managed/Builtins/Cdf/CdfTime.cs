// Upstream: src/cdf_time.c, src/cdf.c (cdf_print_elapsed_time) (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

using System.Globalization;
using System.Text;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins.Cdf;

internal static class CdfTime
{
    private const long CdfTimePrecision = 10_000_000L;

    /// <summary>
    /// Port of <c>cdf_print_elapsed_time()</c> (<c>src/cdf.c:1100-1131</c>).
    /// </summary>
    public static string FormatElapsedTime(long ts)
    {
        ts /= CdfTimePrecision;
        int secs = unchecked((int)(ts % 60));
        ts /= 60;
        int mins = unchecked((int)(ts % 60));
        ts /= 60;
        int hours = unchecked((int)(ts % 24));
        ts /= 24;
        int days = unchecked((int)ts);

        var sb = new StringBuilder(32);
        if (days != 0)
        {
            sb.Append(days.ToString(CultureInfo.InvariantCulture));
            sb.Append("d+");
        }

        if (days != 0 || hours != 0)
        {
            sb.Append(hours.ToString("D2", CultureInfo.InvariantCulture));
            sb.Append(':');
        }

        sb.Append(mins.ToString("D2", CultureInfo.InvariantCulture));
        sb.Append(':');
        sb.Append(secs.ToString("D2", CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>
    /// Port of <c>cdf_timestamp_to_timespec()</c> + <c>cdf_ctime()</c> (<c>src/cdf_time.c:94-187</c>).
    /// </summary>
    public static string FormatTimestamp(long tp, TimeZoneInfo timeZone)
    {
        if (!ValueFormatter.TryCdfTimestampToUnixSeconds(tp, timeZone, out long sec))
        {
            sec = -1;
        }

        if (sec > ValueFormatter.MaxCtime)
        {
            return string.Create(CultureInfo.InvariantCulture, $"*Bad* 0x{sec:x16}");
        }

        string formatted = ValueFormatter.FormatDateTime(
            unchecked((ulong)sec),
            DateTimeFormatFlags.Local,
            timeZone);

        if (string.Equals(formatted, ValueFormatter.InvalidDateTime, StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture, $"*Bad* 0x{sec:x16}");
        }

        return formatted;
    }
}
