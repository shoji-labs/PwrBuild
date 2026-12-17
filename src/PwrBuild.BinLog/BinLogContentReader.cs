using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Management.Automation.Provider;

namespace PwrBuild.BinLog;

/// <summary>Get-Content's switches on a binlog path (the engine binds them here).</summary>
public sealed class BinLogContentReaderDynamicParameters
{
    /// <summary>The whole text as one string instead of line by line.</summary>
    [Parameter]
    public SwitchParameter Raw { get; set; }
}

/// <summary>Hands Get-Content a node's text: line by line, or whole with -Raw.</summary>
internal sealed class BinLogContentReader : IContentReader
{
    private readonly string _text;
    private readonly bool _raw;
    private IEnumerator<string>? _lines;
    private bool _rawDone;

    internal BinLogContentReader(string text, bool raw)
    {
        _text = text;
        _raw = raw;
    }

    public IList Read(long readCount)
    {
        var block = new List<object>();
        if (_raw)
        {
            if (!_rawDone)
            {
                block.Add(_text);
                _rawDone = true;
            }

            return block;
        }

        _lines ??= Lines(_text).GetEnumerator();
        while ((readCount <= 0 || block.Count < readCount) && _lines.MoveNext())
        {
            block.Add(_lines.Current);
        }

        return block;
    }

    private static IEnumerable<string> Lines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    public void Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException("A binlog node's text is read from its start.");

    public void Close() => _lines?.Dispose();

    public void Dispose() => Close();
}
