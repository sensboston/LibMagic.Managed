// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
using LibMagic.Managed.Compiler;
using LibMagic.Managed.Database;

namespace MagicCompiler;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length is not (2 or 3) || (args.Length == 3 && args[2] != "--stored"))
        {
            Console.Error.WriteLine("Usage: MagicCompiler <Magdir or text magic file> <output.lmdb> [--stored]");
            return 2;
        }

        try
        {
            MagicTextParser parser = MagicTextLoader.Load([args[0]]);
            // Do not leave a partial incremental-build output on failure.
            string directory = Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                using (Stream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    MagicBinaryWriter.Write(parser, stream, compress: args.Length == 2);
                }

                File.Move(temporary, args[1], overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }

            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
