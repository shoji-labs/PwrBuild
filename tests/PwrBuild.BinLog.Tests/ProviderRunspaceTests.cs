using System.Collections.ObjectModel;
using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace PwrBuild.BinLog.Tests;

/// <summary>The drive as a shell uses it: a hosted engine imports the provider and runs cmdlets.</summary>
[Collection(BinLogCollection.Name)]
public sealed class ProviderRunspaceTests : IDisposable
{
    private const string DriveName = "log";
    private const string ProjectFileName = BinLogFixture.ProjectName + ".proj";

    private readonly Runspace _runspace;

    public ProviderRunspaceTests(BinLogFixture fixture)
    {
        _runspace = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault2());
        _runspace.Open();
        Run("Import-Module -Name $args[0]", typeof(BinLogProvider).Assembly.Location);
        Run("New-PSDrive -Name $args[0] -PSProvider BinLog -Root $args[1] | Out-Null", DriveName, fixture.LogPath);
    }

    public void Dispose() => _runspace.Dispose();

    private Collection<PSObject> Run(string script, params object[] arguments)
    {
        using PowerShell shell = PowerShell.Create();
        shell.Runspace = _runspace;
        shell.AddScript(script);
        foreach (object argument in arguments)
        {
            shell.AddArgument(argument);
        }

        Collection<PSObject> output = shell.Invoke();
        if (shell.HadErrors)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, shell.Streams.Error));
        }

        return output;
    }

    [Fact]
    public void GetItem_OnTheRootIsTheBuild()
    {
        const string buildKind = "Build";

        var root = (BinLogItem)Run($"Get-Item {DriveName}:\\")[0].BaseObject;

        Assert.Equal(buildKind, root.Kind);
        Assert.True(root.Succeeded);
    }

    [Fact]
    public void GetChildItem_ListsTheTargetUnderItsProject()
    {
        var names = Run($"Get-ChildItem -LiteralPath '{DriveName}:\\{ProjectFileName}' | ForEach-Object Name")
            .Select(name => name.ToString());

        Assert.Contains(BinLogFixture.TargetName, names);
    }

    [Fact]
    public void GetChildItem_TakesWildcards()
    {
        const string pattern = "Fixture*";

        var names = Run($"Get-ChildItem -Path '{DriveName}:\\{pattern}' -Name -ErrorAction Stop | Select-Object -First 1");

        Assert.NotEmpty(names);
    }

    [Fact]
    public void SetLocation_ThenRelativePathsWork()
    {
        var names = Run(
            $"Set-Location -LiteralPath '{DriveName}:\\{ProjectFileName}'; Get-ChildItem -LiteralPath '{BinLogFixture.TargetName}' | ForEach-Object Kind")
            .Select(kind => kind.ToString());

        Assert.Contains("Task", names);
    }

    [Fact]
    public void GetContent_ReadsATasksMessages()
    {
        const string pathColon = "\uA789";
        string taskPath = $"{DriveName}:\\{ProjectFileName}\\{BinLogFixture.TargetName}\\Message{pathColon} {BinLogFixture.Marker}";

        var lines = Run("Get-Content -LiteralPath $args[0]", taskPath).Select(line => line.ToString());

        Assert.Contains(BinLogFixture.Marker, lines);
    }

    [Fact]
    public void GetContentRaw_IsOneString()
    {
        string projectPath = $"{DriveName}:\\{ProjectFileName}";

        var content = Run("Get-Content -LiteralPath $args[0] -Raw", projectPath);

        Assert.Contains(BinLogFixture.Marker, Assert.Single(content).ToString());
    }

    [Fact]
    public void RecurseWithDepth_StopsAtTheDepth()
    {
        const int depth = 1;
        const string allLevels = $"Get-ChildItem -LiteralPath '{DriveName}:\\{ProjectFileName}' -Recurse";
        string toDepth = $"Get-ChildItem -LiteralPath '{DriveName}:\\{ProjectFileName}' -Recurse -Depth {depth}";

        Assert.True(Run(toDepth).Count < Run(allLevels).Count);
    }

    [Fact]
    public void Writing_IsRefused()
    {
        Assert.ThrowsAny<Exception>(() => Run($"New-Item -Path '{DriveName}:\\new' -ErrorAction Stop"));
    }
}
