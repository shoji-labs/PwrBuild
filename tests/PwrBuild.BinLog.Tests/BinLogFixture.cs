using System.Diagnostics;

namespace PwrBuild.BinLog.Tests;

/// <summary>
/// A real binlog, made once per test run: a generated project with one
/// custom target that logs a known message, built with dotnet and -bl.
/// </summary>
public sealed class BinLogFixture : IDisposable
{
    public const string ProjectName = "Fixture";
    public const string TargetName = "SayMarker";
    public const string Marker = "pwrbuild-binlog-marker";

    // A message with a path separator, a colon and a wildcard, to see the
    // drive name it in a way a path can hold.
    public const string AwkwardMessage = "path a/b\\c: is * here?";

    private static readonly TimeSpan BuildTimeout = TimeSpan.FromMinutes(3);

    public BinLogFixture()
    {
        Directory = Path.Combine(Path.GetTempPath(), "PwrBuild.BinLog.Tests-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        ProjectPath = Path.Combine(Directory, ProjectName + ".proj");
        LogPath = Path.Combine(Directory, "fixture.binlog");

        File.WriteAllText(ProjectPath, $"""
            <Project>
              <!-- {Marker} -->
              <Target Name="{TargetName}">
                <Message Importance="high" Text="{Marker}" />
                <Message Importance="high" Text="{AwkwardMessage}" />
                <Message Importance="high" Text="{Marker}" />
              </Target>
            </Project>
            """);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in new[] { "msbuild", ProjectPath, $"-t:{TargetName}", $"-bl:{LogPath}", "-noautoresponse", "-nologo" })
        {
            start.ArgumentList.Add(argument);
        }

        using Process build = Process.Start(start)!;
        string output = build.StandardOutput.ReadToEnd() + build.StandardError.ReadToEnd();
        if (!build.WaitForExit(BuildTimeout) || build.ExitCode != 0 || !File.Exists(LogPath))
        {
            throw new InvalidOperationException($"The fixture build failed:\n{output}");
        }
    }

    public string Directory { get; }

    public string ProjectPath { get; }

    public string LogPath { get; }

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
            // A reader still holds it; the temp folder keeps it.
        }
    }
}

[CollectionDefinition(Name)]
public sealed class BinLogCollection : ICollectionFixture<BinLogFixture>
{
    public const string Name = "binlog";
}
