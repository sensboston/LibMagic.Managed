// End-to-end verification against the FILE5_48 regression fixtures.
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Integration;

public sealed class MagicEndToEndTests
{
    private static readonly Lazy<MagicDatabase> TextMagdir = new(() => MagicDatabase.Load(MagdirFiles.FindMagdir()!));

    public static TheoryData<string> UpstreamFixtures()
    {
        var fixtures = new TheoryData<string>();
        foreach (string file in Directory.EnumerateFiles(FindTestsDirectory(), "*.testfile").Order(StringComparer.Ordinal))
        {
            fixtures.Add(Path.GetFileNameWithoutExtension(file));
        }

        Assert.Equal(88, fixtures.Count);
        return fixtures;
    }

    [Theory]
    [MemberData(nameof(UpstreamFixtures))]
    public void DefaultMatchesNativeMagdir(string fixture)
    {
        string prefix = Path.Combine(FindTestsDirectory(), fixture);
        byte[] input = File.ReadAllBytes(prefix + ".testfile");
        MagicFlags flags = ReadFlags(prefix);
        var options = new MagicOptions { TimeZone = TimeZoneInfo.Utc };
        string actual = new Magic(MagicDatabase.Default, flags, options).Identify(input).Description + "\n";

        // For three inputs upstream .result describes private -m scripts, NOT Magdir.
        // Their full-Magdir expectations below were obtained separately with native
        // FILE5_48: LC_ALL=C TZ=UTC file -b [-k] -m magic/Magdir <fixture>.testfile.
        string? nativeMagdir = fixture switch
        {
            "regex-eol" => "Ansible Vault, version 1.1, encryption AES256\n",
            "searchbug" or "multiple" => "ASCII text, with no line terminators\n",
            _ => null,
        };
        Assert.Equal(nativeMagdir ?? File.ReadAllText(prefix + ".result"), actual);
        if (nativeMagdir is not null)
        {
            Assert.Equal(new Magic(TextMagdir.Value, flags, options).Identify(input).Description + "\n", actual);
        }
    }

    [Theory]
    [InlineData("regex-eol")]
    [InlineData("searchbug")]
    [InlineData("multiple")]
    public void UpstreamPrivateMagicMatchesResult(string fixture)
    {
        string dir = FindTestsDirectory();
        string prefix = Path.Combine(dir, fixture);
        var database = MagicDatabase.Load(Directory.GetFiles(dir, fixture + "*.magic").Order(StringComparer.Ordinal));
        var magic = new Magic(database, ReadFlags(prefix), new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        string expected = File.ReadAllText(prefix + ".result");
        Assert.Equal(expected, magic.Identify(File.ReadAllBytes(prefix + ".testfile")).Description + "\n");
    }

    private static MagicFlags ReadFlags(string prefix)
    {
        if (!File.Exists(prefix + ".flags")) { return MagicFlags.None; }
        Assert.Equal("k", File.ReadAllText(prefix + ".flags").Trim());
        return MagicFlags.Continue;
    }

    private static string FindTestsDirectory()
    {
        string magdir = MagdirFiles.FindMagdir() ?? throw new DirectoryNotFoundException("Magdir not found.");
        return Path.GetFullPath(Path.Combine(magdir, "..", "..", "tests"));
    }
}
