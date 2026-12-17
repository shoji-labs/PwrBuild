using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace PwrBuild.BinLog;

/// <summary>
/// Whether a file is an MSBuild binary log, by its bytes and not its name: a
/// binlog is a gzip stream whose first decompressed four bytes are the file
/// format version, a small positive little-endian integer.
/// </summary>
public static class BinLogProbe
{
    // MSBuild 17.x writes format 18 to 25; the bound only keeps any gzip
    // file (a .tar.gz, a .svgz) from passing as a log.
    private const int HighestPlausibleFormat = 1000;

    public static bool IsBinLog(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> magic = stackalloc byte[2];
            if (file.ReadAtLeast(magic, 2, throwOnEndOfStream: false) < 2 || magic[0] != 0x1F || magic[1] != 0x8B)
            {
                return false;
            }

            file.Position = 0;
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            Span<byte> version = stackalloc byte[4];
            if (gzip.ReadAtLeast(version, 4, throwOnEndOfStream: false) < 4)
            {
                return false;
            }

            int format = BinaryPrimitives.ReadInt32LittleEndian(version);
            return format is > 0 and <= HighestPlausibleFormat;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }
}
