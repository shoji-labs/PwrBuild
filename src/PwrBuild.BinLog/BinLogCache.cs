using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace PwrBuild.BinLog;

/// <summary>
/// One read of each log per process: reading a binlog takes seconds and every
/// provider call (and each of VTree's read lanes) asks for the tree again. A
/// log rewritten since (the next build into the same file) is read again.
/// </summary>
internal static class BinLogCache
{
    private sealed record Entry(DateTime LastWriteUtc, long Length, Lazy<BinLogTree> Tree);

    private static readonly ConcurrentDictionary<string, Entry> s_entries = new(StringComparer.OrdinalIgnoreCase);

    internal static BinLogTree For(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new FileNotFoundException($"The binlog '{path}' is gone.", path);
        }

        Entry entry = s_entries.AddOrUpdate(
            path,
            _ => NewEntry(info),
            (_, existing) => existing.LastWriteUtc == info.LastWriteTimeUtc && existing.Length == info.Length ? existing : NewEntry(info));

        try
        {
            return entry.Tree.Value;
        }
        catch
        {
            // A failed read is not kept: the next call tries the file again.
            s_entries.TryRemove(new(path, entry));
            throw;
        }
    }

    /// <summary>Lets the tree of <paramref name="path"/> go (the drive was removed).</summary>
    internal static void Forget(string path) => s_entries.TryRemove(path, out _);

    private static Entry NewEntry(FileInfo info) =>
        new(info.LastWriteTimeUtc, info.Length, new Lazy<BinLogTree>(() => BinLogTree.Read(info.FullName), LazyThreadSafetyMode.ExecutionAndPublication));
}
