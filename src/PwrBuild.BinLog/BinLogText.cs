using System.Linq;
using System.Text;
using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>
/// The content of a node, what Get-Content reads: an embedded file's text, a
/// project's or import's own source when the log embeds it, a task's command
/// line and messages, otherwise the node's full text as the viewer copies it.
/// </summary>
internal static class BinLogText
{
    internal static string Of(BaseNode node, BinLogTree tree)
    {
        switch (node)
        {
            case EmbeddedFileNode embedded:
                return embedded.File.Text ?? string.Empty;

            case Import import when tree.EmbeddedText(import.ImportedProjectFilePath) is { } imported:
                return imported;

            case Project project when tree.EmbeddedText(project.ProjectFile) is { } projectText:
                return projectText;

            case ProjectEvaluation evaluation when tree.EmbeddedText(evaluation.ProjectFile) is { } evaluationText:
                return evaluationText;

            case Task task:
                return TaskText(task);

            case NameValueNode pair:
                return pair.Value ?? string.Empty;

            default:
                return node.GetFullText() ?? node.ToString() ?? string.Empty;
        }
    }

    private static string TaskText(Task task)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrEmpty(task.CommandLineArguments))
        {
            text.AppendLine(task.CommandLineArguments);
        }

        foreach (Message message in task.GetMessages() ?? Enumerable.Empty<Message>())
        {
            text.AppendLine(message.Text);
        }

        return text.Length > 0 ? text.ToString() : task.GetFullText() ?? task.ToString();
    }
}
