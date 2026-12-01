namespace LibMagic.Managed.Database;

/// <summary>The compiled, pinned upstream Magdir distributed with LibMagic.Managed.</summary>
public static class EmbeddedDatabase
{
    /// <summary>Opens a new read-only LMDB stream. The caller owns the stream.</summary>
    public static Stream OpenRead() =>
        typeof(EmbeddedDatabase).Assembly.GetManifestResourceStream("LibMagic.Managed.Database.Magdir.lmdb")
        ?? throw new InvalidOperationException("Magdir.lmdb is missing from LibMagic.Managed.Database.");
}
