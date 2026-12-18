using System;
using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>
/// What Get-ChildItem and Get-Item write for a node of a binlog drive: the
/// columns the Structured Log Viewer shows beside a node, and the node itself
/// (<see cref="Node"/>) for anything else StructuredLogger knows about it.
/// </summary>
public sealed class BinLogItem
{
    private readonly BinLogTree _tree;

    internal BinLogItem(string name, BaseNode node, BinLogTree tree)
    {
        Name = name;
        Node = node;
        _tree = tree;
    }

    /// <summary>The node's name in the drive (its path segment).</summary>
    public string Name { get; }

    /// <summary>What the node is: Project, Target, Task, Message, Property, Error...</summary>
    public string Kind => Node.TypeName ?? Node.GetType().Name;

    /// <summary>The viewer's title for the node, uncut.</summary>
    public string? Title => Node is NameValueNode pair ? $"{pair.Name} = {pair.Value}" : Node.Title;

    public DateTime? StartTime => Node is TimedNode { StartTime.Ticks: > 0 } timed ? timed.StartTime : null;

    public DateTime? EndTime => Node is TimedNode { EndTime.Ticks: > 0 } timed ? timed.EndTime : null;

    public TimeSpan? Duration => Node is TimedNode { StartTime.Ticks: > 0, EndTime.Ticks: > 0 } timed ? timed.Duration : null;

    /// <summary>For the build and a target: whether it succeeded. Otherwise empty.</summary>
    public bool? Succeeded => Node switch
    {
        Build build => build.Succeeded,
        Target target => target.Skipped ? null : target.Succeeded,
        _ => null,
    };

    /// <summary>The file the node is about or came from: a project, a diagnostic's file, a task's target file.</summary>
    public string? File => Node switch
    {
        AbstractDiagnostic diagnostic => diagnostic.File,
        Project project => project.ProjectFile,
        ProjectEvaluation evaluation => evaluation.ProjectFile,
        Import import => import.ImportedProjectFilePath,
        Target target => target.SourceFilePath,
        Task task => task.SourceFilePath,
        Message message => message.SourceFilePath,
        EmbeddedFileNode embedded => embedded.File.FullPath,
        Build build => build.LogFilePath,
        _ => null,
    };

    public int? Line => Node switch
    {
        AbstractDiagnostic { LineNumber: > 0 } diagnostic => diagnostic.LineNumber,
        Import { Line: > 0 } import => import.Line,
        Task { LineNumber: > 0 } task => task.LineNumber,
        Message { LineNumber: > 0 } message => message.LineNumber,
        _ => null,
    };

    /// <summary>How many nodes are directly under this one.</summary>
    public int ChildCount => _tree.ChildrenOf(Node).Count;

    /// <summary>The StructuredLogger node, for its other properties.</summary>
    public BaseNode Node { get; }

    /// <summary>The node's whole text, as Get-Content returns it.</summary>
    public string GetText() => BinLogText.Of(Node, _tree);

    public override string ToString() => Name;
}
