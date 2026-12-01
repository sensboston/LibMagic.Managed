// End-to-end oracle test for OutputBuffer.FilePrintf: every row of the committed
// table PrintfOracle.tsv is a "(format, value kind, value) -> expected string"
// pair produced by native glibc printf (FILE5_48 oracle, see tools/PrintfOracle).
// The table covers every printf specifier found in Magdir (regenerated with
// tools/PrintfOracle/gen_cases.py from magic/Magdir) plus extra edge cases that
// pin glibc quirks (for example %#x of 0 prints "0", no "0x" prefix).
//
// Row format: Format \t Type \t Value \t Expected
// Type: i8/u8/i16/u16/i32/u32/i64/u64/f64/str/chr (<NULL> = NULL string).
// Non-printable characters are escaped with \\, \n, \t, \r, \0, \xHH.

using System.Globalization;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class PrintfOracleTests
{
    [Fact]
    public void EveryOracleRowMatchesNativePrintf()
    {
        // Resolve the oracle table: first check the output directory (CopyToOutputDirectory),
        // then fall back to the source tree for cases where file copying doesn't run.
        string path = Path.Combine(AppContext.BaseDirectory!, "PrintfOracle.tsv");
        if (!File.Exists(path))
        {
            string? assemblyDir = Path.GetDirectoryName(typeof(PrintfOracleTests).Assembly.Location);
            if (assemblyDir != null)
            {
                string candidate = Path.GetFullPath(
                    Path.Combine(assemblyDir, "..", "..", "..", "..",
                        "LibMagic.Managed.Tests", "Engine", "PrintfOracle.tsv"));
                if (File.Exists(candidate))
                    path = candidate;
            }
        }
        Assert.True(File.Exists(path), $"oracle table not found: {path}");

        string[] lines = File.ReadAllLines(path);
        int rows = 0;

        for (int line = 0; line < lines.Length; line++)
        {
            string lineText = lines[line];
            if (lineText.Length == 0)
            {
                continue;
            }

            string[] cols = lineText.Split('\t');
            Assert.True(cols.Length == 4, $"line {line + 1}: expected 4 tab-separated columns");

            string format = Unescape(cols[0]);
            string kind = cols[1];
            // The oracle generator writes esc(raw_value) to the value column but
            // passes unescape(raw_value) to printf, so recover the real argument
            // with a double unescape.
            string value = Unescape(Unescape(cols[2]));
            string expected = Unescape(cols[3]);

            object? arg = kind switch
            {
                "i8" => sbyte.Parse(value, CultureInfo.InvariantCulture),
                "u8" => byte.Parse(value, CultureInfo.InvariantCulture),
                "i16" => short.Parse(value, CultureInfo.InvariantCulture),
                "u16" => ushort.Parse(value, CultureInfo.InvariantCulture),
                "i32" => int.Parse(value, CultureInfo.InvariantCulture),
                "u32" => uint.Parse(value, CultureInfo.InvariantCulture),
                "i64" => long.Parse(value, CultureInfo.InvariantCulture),
                "u64" => ulong.Parse(value, CultureInfo.InvariantCulture),
                "f64" => double.Parse(value, CultureInfo.InvariantCulture),
                "str" => value == "<NULL>" ? null : value,
                "chr" => (char)int.Parse(value, CultureInfo.InvariantCulture),
                _ => throw new InvalidOperationException($"unknown oracle type '{kind}' on line {line + 1}")
            };

            var output = new OutputBuffer();
            Assert.True(output.FilePrintf(format, arg), $"line {line + 1}: format '{format}' failed");
            Assert.True(string.Equals(expected, output.Contents, StringComparison.Ordinal),
                $"line {line + 1}: format '{format}', kind '{kind}', value '{value}'");
            rows++;
        }

        Assert.True(rows > 0, "oracle table is empty");
    }

    private static string Unescape(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                switch (s[++i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case '\\': sb.Append('\\'); break;
                    case '0': sb.Append('\0'); break;
                    case 'x':
                        sb.Append((char)int.Parse(s.AsSpan(i + 1, 2), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture));
                        i += 2;
                        break;
                    default: sb.Append(s[i]); break;
                }
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
