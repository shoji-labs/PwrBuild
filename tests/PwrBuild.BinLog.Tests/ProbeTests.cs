using System.IO.Compression;

namespace PwrBuild.BinLog.Tests;

[Collection(BinLogCollection.Name)]
public sealed class ProbeTests(BinLogFixture fixture)
{
    [Fact]
    public void IsBinLog_TrueForALogMSBuildWrote()
    {
        Assert.True(BinLogProbe.IsBinLog(fixture.LogPath));
    }

    [Fact]
    public void IsBinLog_FalseForAProjectFile()
    {
        Assert.False(BinLogProbe.IsBinLog(fixture.ProjectPath));
    }

    [Fact]
    public void IsBinLog_FalseForGzippedTextWhateverItsName()
    {
        // Text's first four bytes read as an int far past any format version.
        const string text = "this is gzipped text, not a log";
        string path = Path.Combine(fixture.Directory, "text.binlog");
        using (var gzip = new GZipStream(File.Create(path), CompressionLevel.Fastest))
        using (var writer = new StreamWriter(gzip))
        {
            writer.Write(text);
        }

        Assert.False(BinLogProbe.IsBinLog(path));
    }

    [Fact]
    public void IsBinLog_FalseForAMissingFile()
    {
        string missing = Path.Combine(fixture.Directory, "missing.binlog");

        Assert.False(BinLogProbe.IsBinLog(missing));
    }
}
