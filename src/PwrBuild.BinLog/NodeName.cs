using System;
using System.Text;
using Microsoft.Build.Logging.StructuredLogger;

namespace PwrBuild.BinLog;

/// <summary>
/// The path segment a log node goes by: the text the Structured Log Viewer
/// shows for it, made safe to sit in a PowerShell path. Uniqueness among
/// siblings is <see cref="ChildIndex"/>'s job, not this one's.
/// </summary>
internal static class NodeName
{
    /// <summary>Longer titles (a message, a command line) are cut here; Get-Content has the whole text.</summary>
    internal const int MaxLength = 120;

    // One character, not "...": a path segment ending in dots is trimmed or
    // refused by too many tools.
    private const string Ellipsis = "\u2026";

    internal static string Of(BaseNode node)
    {
        string? title = node switch
        {
            // A property, a metadata: "Name = Value", as the viewer shows it.
            NameValueNode pair => $"{pair.Name} = {pair.Value}",
            _ => node.Title,
        };

        if (string.IsNullOrWhiteSpace(title))
        {
            title = node.ToString();
        }

        string safe = Sanitize(title);
        return safe.Length > 0 ? safe : node.TypeName ?? node.GetType().Name;
    }

    /// <summary>
    /// One line, no separators, no drive colon, no wildcard characters, no
    /// leading or trailing dots or spaces, at most <see cref="MaxLength"/>.
    /// </summary>
    internal static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(text.Length, MaxLength + Ellipsis.Length));
        bool lastWasSpace = false;
        foreach (char c in text)
        {
            char mapped = c switch
            {
                '\r' or '\n' or '\t' => ' ',
                // Look-alikes keep the text readable ("Message: x", a path in
                // a message) where a path cannot hold the real characters;
                // tab completion and wildcards reach them.
                '\\' => '\u29F5',   // reverse solidus operator
                '/' => '\u2215',    // division slash
                ':' => '\uA789',    // modifier letter colon
                '*' or '?' => '_',
                '[' => '(',
                ']' => ')',
                '`' => '\'',
                _ when char.IsControl(c) => ' ',
                _ => c,
            };

            // Runs of whitespace (an indented message) collapse to one space.
            if (mapped == ' ')
            {
                if (lastWasSpace)
                {
                    continue;
                }

                lastWasSpace = true;
            }
            else
            {
                lastWasSpace = false;
            }

            builder.Append(mapped);
            if (builder.Length > MaxLength)
            {
                break;
            }
        }

        string result = builder.ToString().Trim(' ', '.');
        if (result.Length > MaxLength)
        {
            result = result[..MaxLength].TrimEnd(' ', '.') + Ellipsis;
        }

        return result;
    }
}
