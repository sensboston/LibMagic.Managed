// Upstream: src/magic.c, src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Database;
using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed;

/// <summary>Immutable, thread-safe compiled magic rule database.</summary>
public sealed class MagicDatabase
{
    private static readonly Lazy<MagicDatabase> Embedded = new(static () =>
    {
        using Stream stream = EmbeddedDatabase.OpenRead();
        return MagicBinaryReader.Read(stream, trustedEmbedded: true);
    });

    private readonly MagicRule[] _rules;
    private readonly (int Start, int Count)[] _binaryEntries;
    private readonly (int Start, int Count)[] _textEntries;
    private RootDispatch? _binaryDispatch;
    private RootDispatch? _textDispatch;
    private int _binaryDispatchState; // 0 = initial, 1 = first pass seen, 2 = building/built
    private int _textDispatchState;
    private readonly Dictionary<string, (int Start, int Count)> _namedEntries;

    internal MagicDatabase(MagicRule[] rules, (int Start, int Count)[] binaryEntries,
        (int Start, int Count)[] textEntries, Dictionary<string, (int Start, int Count)> namedEntries)
    {
        _rules = rules;
        Rules = rules;
        _binaryEntries = binaryEntries;
        _textEntries = textEntries;
        _namedEntries = namedEntries;
    }

    /// <summary>Gets the shared, lazily loaded upstream database from LibMagic.Managed.Database.</summary>
    public static MagicDatabase Default => Embedded.Value;

    /// <summary>Loads a compiled <c>.lmdb</c> file, a text magic file or a Magdir directory.</summary>
    /// <param name="path">File or directory path.</param>
    /// <returns>The loaded database.</returns>
    public static MagicDatabase Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (MagicTextLoader.IsLmdbFile(path) && !Directory.Exists(path))
        {
            using Stream stream = File.OpenRead(path);
            return LoadCompiled(stream);
        }

        return Load([path]);
    }

    /// <summary>Loads text magic rules from the current stream position. Leaves the stream open.</summary>
    public static MagicDatabase Load(Stream stream) => FromText(MagicTextLoader.Load(stream));

    /// <summary>
    /// Loads and merges text files or directories. Reads directory entries in ordinal filename
    /// order, skipping compiled databases. Use a single path or <see cref="LoadCompiled"/> for LMDB.
    /// </summary>
    public static MagicDatabase Load(IEnumerable<string> paths) => FromText(MagicTextLoader.Load(paths));

    /// <summary>Loads an LMDB database from the current position to EOF. Leaves the stream open.</summary>
    /// <exception cref="InvalidDataException">The database is damaged or its version is unsupported.</exception>
    public static MagicDatabase LoadCompiled(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The magic database stream must be readable.", nameof(stream));
        }

        return MagicBinaryReader.Read(stream);
    }

    internal IReadOnlyList<MagicRule> Rules { get; }

    internal ReadOnlySpan<(int Start, int Count)> GetEntries(RuleFlags mode) =>
        mode == RuleFlags.BinTest ? _binaryEntries : _textEntries;

    // Only the outer regular pass uses this plan. Named entries and indirect recursion
    // keep their original traversal; the first byte is that of this pass's actual window.
    internal ReadOnlySpan<(int Start, int Count)> GetOuterEntries(RuleFlags mode, ReadOnlySpan<byte> front,
        out ReadOnlySpan<(int Start, int Count)> candidates)
    {
        if (front.IsEmpty)
        {
            candidates = default;
            return GetEntries(mode);
        }

        var dispatch = mode == RuleFlags.BinTest
            ? GetOrBuildDispatch(ref _binaryDispatch, ref _binaryDispatchState, _binaryEntries)
            : GetOrBuildDispatch(ref _textDispatch, ref _textDispatchState, _textEntries);
        if (dispatch is null)
        {
            candidates = default;
            return GetEntries(mode);
        }
        candidates = dispatch.ForByte(front[0]);
        return dispatch.Common;
    }

    private RootDispatch? GetOrBuildDispatch(ref RootDispatch? field, ref int state, (int Start, int Count)[] entries)
    {
        int s = Volatile.Read(ref state);
        if (s == 2)
        {
            return Volatile.Read(ref field);
        }

        if (s == 0 && Interlocked.CompareExchange(ref state, 1, 0) == 0)
        {
            // Skip building the index on the very first outer pass to avoid cold-start overhead.
            return null;
        }

        if (Interlocked.CompareExchange(ref state, 2, 1) == 1)
        {
            var built = RootDispatch.Build(_rules, entries);
            Volatile.Write(ref field, built);
            return built;
        }

        return Volatile.Read(ref field);
    }

    internal bool TryGetNamedEntry(string name, out (int Start, int Count) entry) =>
        _namedEntries.TryGetValue(name, out entry);

    private static MagicDatabase FromText(MagicTextParser parser)
    {
        var binary = new List<(int Start, int Count)>();
        var text = new List<(int Start, int Count)>();
        var names = new Dictionary<string, (int Start, int Count)>(StringComparer.Ordinal);
        foreach (var entry in parser.Entries)
        {
            MagicRule root = parser.Rules[entry.Start];
            if (root.IsInPass(RuleFlags.BinTest)) { binary.Add(entry); }
            if (root.IsInPass(RuleFlags.TextTest)) { text.Add(entry); }
            if (root.Type == MagicFileType.Name) { names.TryAdd(root.ReadValueCString(), entry); }
        }

        return new MagicDatabase(parser.Rules.ToArray(), binary.ToArray(), text.ToArray(), names);
    }
}
