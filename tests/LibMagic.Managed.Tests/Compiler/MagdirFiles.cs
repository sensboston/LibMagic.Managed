// Shared helpers for the parser tests: locate the vendored Magdir corpus and
// parse individual files with MagicTextParser.
//
// Expected values in the tests that use these helpers come from the upstream parser
// itself: the FILE5_48 tree was compiled with a patched load_1() that dumps every
// struct magic in file order, and the resulting 25,013-line oracle was compared field
// by field against this port (see the pull request description).

using System.Globalization;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

internal static class MagdirFiles
{
    /// <summary>
    /// Finds the vendored Magdir directory by walking up from the test assembly and
    /// from the current directory. Returns null when the corpus is not present (for
    /// example when only the LibMagic.Managed package is built).
    /// </summary>
    public static string? FindMagdir()
    {
        // The offline test host runs out of the compiler package directory, so
        // AppContext.BaseDirectory is not where the tests live; probe both anyway.
        string? assemblyDirectory = Path.GetDirectoryName(typeof(MagdirFiles).Assembly.Location);
        string?[] starts = [assemblyDirectory, Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (string? start in starts)
        {
            for (string? directory = start; !string.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
            {
                string candidate = Path.Combine(directory, "third_party", "file", "magic", "Magdir");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public static string ReadFile(string name)
    {
        string? magdir = FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null) { throw new InvalidOperationException("Magdir corpus not found."); }
        return Path.Combine(magdir, name);
    }

    /// <summary>Parses one Magdir file and asserts that no error was reported.</summary>
    public static MagicTextParser Parse(string name)
    {
        var parser = new MagicTextParser();
        parser.ParseFile(name, File.ReadAllBytes(ReadFile(name)));
        Assert.Equal(0, parser.ErrorCount);
        return parser;
    }

    /// <summary>Renders a rule the way the upstream dump prints it, for failure messages.</summary>
    public static string Describe(MagicRule rule) =>
        string.Create(CultureInfo.InvariantCulture,
            $"L{rule.LineNumber} C{rule.ContinuationLevel} T{(int)rule.Type} R{rule.Relation} O{rule.Offset} " +
            $"MO{(int)rule.MaskOp} M{rule.NumericMask} SR{rule.StringRange} SF{(uint)rule.StringFlags} " +
            $"V{rule.ValueLength} Q{rule.Value.Q:x} desc=[{rule.Description}]");
}
