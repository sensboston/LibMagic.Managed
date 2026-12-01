using System.Globalization;
using LibMagic.Managed.OutputOracle;

namespace LibMagic.Managed.Tests.Integration;

public sealed class RealFileParityTests
{
    [Fact]
    public void VendoredFilesMatchNativeInAllTwentyModes()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "fixtures", "real-files");
        using var deltas = new StringWriter(CultureInfo.InvariantCulture);
        var report = RealFileReplay.Run(directory, Path.Combine(directory, "files"), deltas);
        Assert.Equal(17, report.Files);
        Assert.Equal(340, report.Comparisons);
        Assert.True(report.Matches, deltas.ToString());
    }
}
