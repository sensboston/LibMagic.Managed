// Managed counterpart of the database in src/apprentice.c (FILE5_48).
// LMDB is a portable wire format, not an upstream .mgc struct image.
namespace LibMagic.Managed.Database;

internal static class MagicBinaryFormat
{
    internal const uint Signature = 0x42444D4C; // "LMDB", little-endian
    internal const ushort Version = 1;
    internal const ushort Brotli = 1;
    internal const int UpstreamVersion = 548;
    internal const int MaxBodyBytes = 32 * 1024 * 1024;
    internal const int MaxRows = 262144;
    internal const int RulePrefixBytes = 49;
}
