using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Provider;
using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>A BinLog drive: the log file it reads, decided at mount.</summary>
public sealed class BinLogDriveInfo : PSDriveInfo
{
    public BinLogDriveInfo(PSDriveInfo drive, string logPath)
        : base(drive)
    {
        LogPath = logPath;
    }

    /// <summary>The full path of the .binlog behind the drive.</summary>
    public string LogPath { get; }
}

/// <summary>
/// A read-only PowerShell provider over an MSBuild binary log: the drive's
/// tree is the MSBuild Structured Log Viewer's tree of the build.
///
///   New-PSDrive log -PSProvider BinLog -Root .vs\build.binlog
///   Get-ChildItem log:\                 the build's top: evaluation, projects, errors...
///   Get-ChildItem 'log:\Evaluation'     each project's evaluation
///   Get-Content 'log:\Embedded Files\C\src\app\app.csproj'
///
/// The log is read once per process (BinLogCache) and read again when the
/// file changes; the file itself is never written.
/// </summary>
[CmdletProvider("BinLog", ProviderCapabilities.None)]
public sealed class BinLogProvider : NavigationCmdletProvider, IContentCmdletProvider
{
    private const string ReadOnlyMessage =
        "A binlog drive reads the log; it does not change it. Get-Content gives a node's text, "
        + "and the item's Node property is the StructuredLogger node.";

    #region Drive lifetime

    protected override PSDriveInfo NewDrive(PSDriveInfo drive)
    {
        if (drive is null)
        {
            WriteError(new ErrorRecord(new ArgumentNullException(nameof(drive)), "NullDrive", ErrorCategory.InvalidArgument, null));
            return null!;
        }

        if (string.IsNullOrWhiteSpace(drive.Root))
        {
            WriteError(new ErrorRecord(
                new ArgumentException("A BinLog drive needs -Root: the .binlog file to read."),
                "NoRoot", ErrorCategory.InvalidArgument, drive));
            return null!;
        }

        string logPath = SessionState.Path.GetUnresolvedProviderPathFromPSPath(drive.Root);
        if (!BinLogProbe.IsBinLog(logPath))
        {
            WriteError(new ErrorRecord(
                new ArgumentException($"{logPath} is not an MSBuild binary log. Test-BinLog checks a file."),
                "NotABinLog", ErrorCategory.InvalidArgument, drive));
            return null!;
        }

        return new BinLogDriveInfo(drive, logPath);
    }

    protected override PSDriveInfo RemoveDrive(PSDriveInfo drive)
    {
        // The read tree is held for the next drive over the same file; the
        // last drive over it lets it go (a large log holds a lot of memory).
        if (drive is BinLogDriveInfo removed
            && !ProviderInfo.Drives.OfType<BinLogDriveInfo>().Any(other =>
                !ReferenceEquals(other, removed) && string.Equals(other.LogPath, removed.LogPath, PathComparison)))
        {
            BinLogCache.Forget(removed.LogPath);
        }

        return drive;
    }

    #endregion

    #region Paths

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>A node of a log: the file it is in, and the names that lead to it from the build.</summary>
    private readonly record struct Place(string LogPath, string[] Segments)
    {
        public bool IsRoot => Segments.Length == 0;

        public BinLogTree Tree => BinLogCache.For(LogPath);
    }

    private static string[] ParseSegments(string path, string logPath)
    {
        if (string.IsNullOrEmpty(path))
        {
            return [];
        }

        string rest = path.StartsWith(logPath, PathComparison) ? path[logPath.Length..] : path;
        return rest.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Where a provider path points, or null when it is in no mounted log. A
    /// drive path (log:\a) comes with its drive; an item's PSPath
    /// (BinLog::C:\x\build.binlog\a) is in the mounted log its path starts with.
    /// </summary>
    private Place? Find(string path)
    {
        if (PSDriveInfo is BinLogDriveInfo drive)
        {
            return new Place(drive.LogPath, ParseSegments(path, drive.LogPath));
        }

        string? logPath = null;
        foreach (PSDriveInfo mounted in ProviderInfo.Drives)
        {
            if (mounted is BinLogDriveInfo candidate
                && IsWithin(path, candidate.LogPath)
                && candidate.LogPath.Length > (logPath?.Length ?? 0))
            {
                logPath = candidate.LogPath;
            }
        }

        return logPath is null ? null : new Place(logPath, ParseSegments(path, logPath));
    }

    private static bool IsWithin(string path, string logPath) =>
        !string.IsNullOrEmpty(path)
        && path.StartsWith(logPath, PathComparison)
        && (path.Length == logPath.Length || path[logPath.Length] is '/' or '\\');

    private Place Located(string path) =>
        Find(path) ?? throw new ItemNotFoundException($"Cannot find path '{path}' because it is in no mounted binlog.");

    private BaseNode? NodeAt(string path) => Find(path) is { } place ? place.Tree.Find(place.Segments) : null;

    private static string Join(string parent, string child) =>
        parent.Length == 0 ? child : parent.TrimEnd('/', '\\') + Path.DirectorySeparatorChar + child;

    #endregion

    #region Reading

    protected override bool IsValidPath(string path) => true;

    protected override bool ItemExists(string path) => NodeAt(path) is not null;

    protected override bool IsItemContainer(string path) =>
        Find(path) is { } place && place.Tree.Find(place.Segments) is { } node && (place.IsRoot || place.Tree.ChildrenOf(node).Count > 0);

    protected override bool HasChildItems(string path) =>
        Find(path) is { } place && place.Tree.Find(place.Segments) is { } node && place.Tree.ChildrenOf(node).Count > 0;

    protected override void GetItem(string path)
    {
        Place place = Located(path);
        BinLogTree tree = place.Tree;
        if (tree.Find(place.Segments) is not { } node)
        {
            return;
        }

        string name = place.IsRoot ? Path.GetFileName(place.LogPath) : place.Segments[^1];
        WriteItemObject(new BinLogItem(name, node, tree), path, place.IsRoot || tree.ChildrenOf(node).Count > 0);
    }

    protected override void GetChildItems(string path, bool recurse) => GetChildItems(path, recurse, uint.MaxValue);

    protected override void GetChildItems(string path, bool recurse, uint depth)
    {
        Place place = Located(path);
        BinLogTree tree = place.Tree;
        if (tree.Find(place.Segments) is { } node)
        {
            WriteChildren(tree, node, path, recurse ? depth : 0);
        }
    }

    // depth counts the levels below the first: 0 is the children only.
    private void WriteChildren(BinLogTree tree, BaseNode node, string path, uint depth)
    {
        foreach ((string name, BaseNode child) in tree.ChildrenOf(node).Items)
        {
            if (Stopping)
            {
                return;
            }

            string childPath = Join(path, name);
            bool isContainer = tree.ChildrenOf(child).Count > 0;
            WriteItemObject(new BinLogItem(name, child, tree), childPath, isContainer);
            if (isContainer && depth > 0)
            {
                WriteChildren(tree, child, childPath, depth - 1);
            }
        }
    }

    protected override void GetChildNames(string path, ReturnContainers returnContainers)
    {
        Place place = Located(path);
        BinLogTree tree = place.Tree;
        if (tree.Find(place.Segments) is not { } node)
        {
            return;
        }

        foreach ((string name, BaseNode child) in tree.ChildrenOf(node).Items)
        {
            WriteItemObject(name, Join(path, name), tree.ChildrenOf(child).Count > 0);
        }
    }

    #endregion

    #region Writing (refused)

    protected override void NewItem(string path, string itemTypeName, object newItemValue) =>
        throw new NotSupportedException(ReadOnlyMessage);

    protected override void RemoveItem(string path, bool recurse) =>
        throw new NotSupportedException(ReadOnlyMessage);

    protected override void SetItem(string path, object value) =>
        throw new NotSupportedException(ReadOnlyMessage);

    protected override void RenameItem(string path, string newName) =>
        throw new NotSupportedException(ReadOnlyMessage);

    #endregion

    #region Content (IContentCmdletProvider)

    IContentReader IContentCmdletProvider.GetContentReader(string path)
    {
        Place place = Located(path);
        BinLogTree tree = place.Tree;
        BaseNode node = tree.Find(place.Segments)
            ?? throw new ItemNotFoundException($"Cannot find path '{path}' because it does not exist.");

        bool raw = DynamicParameters is BinLogContentReaderDynamicParameters { Raw.IsPresent: true };
        return new BinLogContentReader(BinLogText.Of(node, tree), raw);
    }

    IContentWriter IContentCmdletProvider.GetContentWriter(string path) =>
        throw new NotSupportedException(ReadOnlyMessage);

    void IContentCmdletProvider.ClearContent(string path) =>
        throw new NotSupportedException(ReadOnlyMessage);

    object IContentCmdletProvider.GetContentReaderDynamicParameters(string path) => new BinLogContentReaderDynamicParameters();

    object IContentCmdletProvider.GetContentWriterDynamicParameters(string path) => null!;

    object IContentCmdletProvider.ClearContentDynamicParameters(string path) => null!;

    #endregion
}
