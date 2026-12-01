namespace LibMagic.Managed.OutputOracle;

// Shared by the offline public-output tests and the real-file delta reporter.
internal static class PublicResultChecks
{
    public static IEnumerable<(string Kind, string Native, string? Managed)> Differences(
        string expected, MagicResult result, MagicFlags flags, string emitters)
    {
        if (!string.Equals(expected, result.Description, StringComparison.Ordinal))
        {
            yield return ("output", expected, result.Description);
        }
        // Equal labels can come from different rules. Every native emitting rule
        // (source:line/kind) must also appear in this file and mode's managed trace.
        if (emitters != "-")
        {
            foreach (string hit in emitters.Split(','))
            {
                string prefix = hit[..hit.LastIndexOf('/')] + " ";
                if (!result.MatchedRules.Any(r => r.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    yield return ("emitter", hit, "not visited");
                }
            }
        }
        // Only plain annotation modes have an unambiguous metadata equivalent;
        // don't interpret a formatted Continue list as a single MIME type.
        string? metadata = flags switch
        {
            MagicFlags.MimeType => result.MimeType,
            MagicFlags.MimeEncoding => result.MimeEncoding,
            MagicFlags.Apple => result.AppleType,
            MagicFlags.Mime => result.MimeType + "; charset=" + result.MimeEncoding,
            _ => expected,
        };
        if (!string.Equals(expected, metadata, StringComparison.Ordinal))
        {
            yield return ("metadata", expected, metadata);
        }
        if (flags == MagicFlags.Extension)
        {
            string[] extensions = expected == "???" ? [] : expected.Split(['/', ','], StringSplitOptions.RemoveEmptyEntries);
            if (!extensions.SequenceEqual(result.Extensions, StringComparer.Ordinal))
            {
                yield return ("metadata", expected, string.Join('/', result.Extensions));
            }
        }
    }
}
