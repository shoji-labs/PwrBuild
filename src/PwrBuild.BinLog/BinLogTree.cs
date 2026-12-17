using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>
/// One binlog read into the Structured Log Viewer's tree, plus the names that
/// make it a drive: every node's children get names unique among themselves,
/// computed the first time the node is listed and kept.
/// </summary>
internal sealed class BinLogTree
{
    internal const string EmbeddedFilesName = "Embedded Files";

    private readonly ConditionalWeakTable<BaseNode, ChildIndex> _children = new();
    private readonly Lazy<Folder> _embeddedFiles;
    private readonly Lazy<Dictionary<string, ArchiveFile>> _filesByPath;

    internal BinLogTree(Build build)
    {
        Build = build;
        _filesByPath = new Lazy<Dictionary<string, ArchiveFile>>(IndexFiles);
        _embeddedFiles = new Lazy<Folder>(LayOutFiles);
    }

    internal Build Build { get; }

    /// <summary>Reads <paramref name="path"/> the way the viewer opens a log: read, then analyzed.</summary>
    internal static BinLogTree Read(string path)
    {
        Build build = BinaryLog.ReadBuild(path);

        // The analysis is what adds the viewer's own nodes (the summary of
        // the slowest targets and tasks, double writes); a log it cannot
        // analyze is still worth browsing.
        try
        {
            BuildAnalyzer.AnalyzeBuild(build);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Left unanalyzed.
        }

        return new BinLogTree(build);
    }

    /// <summary>The children of <paramref name="node"/>, by name, in the log's order.</summary>
    internal ChildIndex ChildrenOf(BaseNode node) =>
        _children.GetValue(node, n => new ChildIndex(EnumerateChildren(n)));

    private IEnumerable<BaseNode> EnumerateChildren(BaseNode node)
    {
        if (node is TreeNode tree && tree.HasChildren)
        {
            // A snapshot: the analyzer is finished, but the list is the log's own.
            foreach (BaseNode child in tree.Children.ToArray())
            {
                if (!IsEmptyPlaceholder(child))
                {
                    yield return child;
                }
            }
        }

        if (ReferenceEquals(node, Build) && _filesByPath.Value.Count > 0)
        {
            yield return _embeddedFiles.Value;
        }
    }

    // The analyzer always adds a node for C++ compiler timings; the viewer
    // shows it only when a C++ build filled it, and so does the drive.
    private static bool IsEmptyPlaceholder(BaseNode node) =>
        node is TreeNode { HasChildren: false } && node.GetType().Name == "CppAnalyzerNode";

    /// <summary>The node at <paramref name="segments"/> below the build, or null.</summary>
    internal BaseNode? Find(IReadOnlyList<string> segments)
    {
        BaseNode current = Build;
        foreach (string segment in segments)
        {
            if (!ChildrenOf(current).TryGet(segment, out BaseNode? next))
            {
                return null;
            }

            current = next!;
        }

        return current;
    }

    /// <summary>The text of a file the log embeds, or null when it does not carry it.</summary>
    internal string? EmbeddedText(string? fullPath) =>
        fullPath is not null && _filesByPath.Value.TryGetValue(fullPath, out ArchiveFile? file) ? file.Text : null;

    internal int EmbeddedFileCount => _filesByPath.Value.Count;

    private Dictionary<string, ArchiveFile> IndexFiles()
    {
        var files = new Dictionary<string, ArchiveFile>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<ArchiveFile>? sourceFiles = null;
        try
        {
            sourceFiles = Build.SourceFiles;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A damaged embedded archive leaves the tree browsable without it.
        }

        foreach (ArchiveFile file in sourceFiles ?? [])
        {
            if (!string.IsNullOrEmpty(file.FullPath))
            {
                files[file.FullPath] = file;
            }
        }

        return files;
    }

    /// <summary>The embedded files as folders by their original paths (C:\src\a.csproj is C\src\a.csproj).</summary>
    private Folder LayOutFiles()
    {
        var root = new Folder { Name = EmbeddedFilesName };
        var folders = new Dictionary<string, Folder>(StringComparer.OrdinalIgnoreCase) { [string.Empty] = root };

        foreach ((string fullPath, ArchiveFile file) in _filesByPath.Value.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            // A drive's colon comes off ("C:" is the folder "C"); the rest are names.
            string[] parts = fullPath.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
                .Select((part, i) => i == 0 && part.Length == 2 && part[1] == ':' ? part[..1] : part)
                .Select(NodeName.Sanitize)
                .Where(part => part.Length > 0)
                .ToArray();
            if (parts.Length == 0)
            {
                continue;
            }

            Folder parent = root;
            string key = string.Empty;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                key = key + "/" + parts[i];
                if (!folders.TryGetValue(key, out Folder? folder))
                {
                    folder = new Folder { Name = parts[i] };
                    parent.AddChild(folder);
                    folders[key] = folder;
                }

                parent = folder;
            }

            parent.AddChild(new EmbeddedFileNode(parts[^1], file));
        }

        return root;
    }
}

/// <summary>A node's children under names unique among them, in order.</summary>
internal sealed class ChildIndex
{
    private readonly Dictionary<string, BaseNode> _byName = new(StringComparer.OrdinalIgnoreCase);

    internal ChildIndex(IEnumerable<BaseNode> children)
    {
        var ordered = new List<(string, BaseNode)>();
        foreach (BaseNode child in children)
        {
            string name = NodeName.Of(child);

            // Siblings with the same text (two "Copy" tasks, a repeated
            // message) are told apart by their place: "Copy (2)", "Copy (3)".
            if (_byName.ContainsKey(name))
            {
                int n = 2;
                while (_byName.ContainsKey($"{name} ({n})"))
                {
                    n++;
                }

                name = $"{name} ({n})";
            }

            _byName[name] = child;
            ordered.Add((name, child));
        }

        Items = ordered;
    }

    internal IReadOnlyList<(string Name, BaseNode Node)> Items { get; }

    internal int Count => Items.Count;

    internal bool TryGet(string name, out BaseNode? node) => _byName.TryGetValue(name, out node);
}
