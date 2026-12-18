namespace PwrBuild.BinLog.Tests;

public sealed class NodeNameTests
{
    [Theory]
    [InlineData("a/b", "a\u2215b")]
    [InlineData("a\\b", "a\u29F5b")]
    [InlineData("Message: hi", "Message\uA789 hi")]
    [InlineData("x*y?", "x_y_")]
    [InlineData("list[0]", "list(0)")]
    public void Sanitize_ReplacesWhatAPathCannotHold(string text, string expected)
    {
        Assert.Equal(expected, NodeName.Sanitize(text));
    }

    [Fact]
    public void Sanitize_MakesOneLineOfCollapsedWhitespace()
    {
        const string multiLine = "first\r\n    second\tthird";
        const string oneLine = "first second third";

        Assert.Equal(oneLine, NodeName.Sanitize(multiLine));
    }

    [Fact]
    public void Sanitize_TrimsDotsAndSpacesAtTheEnds()
    {
        const string padded = " .name. ";
        const string trimmed = "name";

        Assert.Equal(trimmed, NodeName.Sanitize(padded));
    }

    [Fact]
    public void Sanitize_CutsLongTextWithOneEllipsisCharacter()
    {
        const char filler = 'x';
        const string ellipsis = "\u2026";
        int tooLong = NodeName.MaxLength * 2;

        string name = NodeName.Sanitize(new string(filler, tooLong));

        Assert.Equal(NodeName.MaxLength + ellipsis.Length, name.Length);
        Assert.EndsWith(ellipsis, name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" . ")]
    public void Sanitize_IsEmptyForNothingToShow(string? text)
    {
        Assert.Equal(string.Empty, NodeName.Sanitize(text));
    }
}
