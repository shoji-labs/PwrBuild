using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog.Tests;

[Collection(BinLogCollection.Name)]
public sealed class BinLogTreeTests(BinLogFixture fixture)
{
    private const string ProjectFileName = BinLogFixture.ProjectName + ".proj";

    // The viewer titles a Message task "Message: <its text>"; the colon is
    // the look-alike a path can hold.
    private const string PathColon = "\uA789";
    private const string MessageTask = $"Message{PathColon} {BinLogFixture.Marker}";

    private BinLogTree Tree => BinLogCache.For(fixture.LogPath);

    [Fact]
    public void Root_HasTheProjectTheEvaluationAndTheEmbeddedFiles()
    {
        var names = Tree.ChildrenOf(Tree.Build).Items.Select(child => child.Name).ToList();

        Assert.Contains(ProjectFileName, names);
        Assert.Contains("Evaluation", names);
        Assert.Contains(BinLogTree.EmbeddedFilesName, names);
    }

    [Fact]
    public void Find_WalksProjectThenTargetThenTask()
    {
        BaseNode? task = Tree.Find([ProjectFileName, BinLogFixture.TargetName, MessageTask]);

        Assert.IsType<Microsoft.Build.Logging.StructuredLogger.Task>(task);
    }

    [Fact]
    public void Siblings_WithTheSameTextAreNumberedInOrder()
    {
        const int messageTasks = 3;
        // The marker task twice, the awkward one between them, its separators,
        // colon and wildcards replaced.
        string awkwardTask = NodeName.Sanitize($"Message: {BinLogFixture.AwkwardMessage}");
        string[] expected = [MessageTask, awkwardTask, $"{MessageTask} (2)"];

        BaseNode target = Tree.Find([ProjectFileName, BinLogFixture.TargetName])!;
        string[] tasks = Tree.ChildrenOf(target).Items
            .Where(child => child.Node is Microsoft.Build.Logging.StructuredLogger.Task)
            .Select(child => child.Name)
            .ToArray();

        Assert.Equal(messageTasks, tasks.Length);
        Assert.Equal(expected, tasks);
    }

    [Fact]
    public void TaskText_IsItsMessages()
    {
        BaseNode task = Tree.Find([ProjectFileName, BinLogFixture.TargetName, MessageTask])!;

        Assert.Contains(BinLogFixture.Marker, BinLogText.Of(task, Tree));
    }

    [Fact]
    public void Project_ReadsAsItsEmbeddedSource()
    {
        BaseNode project = Tree.Find([ProjectFileName])!;

        Assert.Contains($"<!-- {BinLogFixture.Marker} -->", BinLogText.Of(project, Tree));
    }

    [Fact]
    public void EmbeddedFiles_AreLaidOutByTheirOriginalPath()
    {
        string[] segments = [BinLogTree.EmbeddedFilesName, .. PathSegments(fixture.ProjectPath)];

        BaseNode? file = Tree.Find(segments);

        Assert.IsType<EmbeddedFileNode>(file);
        Assert.Contains(BinLogFixture.Marker, BinLogText.Of(file!, Tree));
    }

    [Fact]
    public void Cache_ReturnsTheSameTreeUntilTheFileChanges()
    {
        Assert.Same(BinLogCache.For(fixture.LogPath), BinLogCache.For(fixture.LogPath));
    }

    /// <summary>The names an embedded file's path becomes: the drive's colon off, each part sanitized.</summary>
    private static IEnumerable<string> PathSegments(string path)
    {
        string[] parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string part = i == 0 && parts[i].EndsWith(':') ? parts[i].TrimEnd(':') : parts[i];
            yield return NodeName.Sanitize(part);
        }
    }
}
