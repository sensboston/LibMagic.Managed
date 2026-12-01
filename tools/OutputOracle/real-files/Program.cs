using LibMagic.Managed.OutputOracle;

if (args is [_, _, "--standard-regex"])
{
    AppContext.SetSwitch("LibMagic.Managed.UseStandardRegexPrefilter", true);
    args = args[..2];
}
if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: RealFiles <fixture file directory> <delta report.tsv> [--standard-regex]");
    return 2;
}
using var deltas = new StreamWriter(args[1]) { NewLine = "\n" };
var report = RealFileReplay.Run(AppContext.BaseDirectory, args[0], deltas);
Console.WriteLine($".NET {Environment.Version}: {report.Files} files, {report.Comparisons - report.OutputDifferences}/{report.Comparisons} byte-exact outputs, {report.OutputDifferences} output differences, {report.MissingEmitters} missing emitter visits, {report.MetadataDifferences} metadata differences.");
return report.Matches ? 0 : 1;
