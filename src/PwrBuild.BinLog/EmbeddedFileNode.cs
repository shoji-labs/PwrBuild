using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>
/// A file the log carries (a project, a .props or .targets it imported, a
/// response file): a leaf under the drive's Embedded Files folder, laid out by
/// its original path, as the viewer's Files tab shows them.
/// </summary>
internal sealed class EmbeddedFileNode : NamedNode
{
    internal EmbeddedFileNode(string name, ArchiveFile file)
    {
        Name = name;
        File = file;
    }

    internal ArchiveFile File { get; }

    public override string TypeName => "EmbeddedFile";
}
