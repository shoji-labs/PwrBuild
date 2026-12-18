---
name: pwrbuild-binlog
description: "Read before looking inside an MSBuild .binlog from PowerShell or VTree - why a target ran or was slow, what a property or item evaluated to, a task's command line, which imports a project pulled in - or when working on PwrBuild's binlog provider (src/PwrBuild.BinLog). Covers Mount-BinLog / Test-BinLog / Dismount-BinLog, the drive's tree (the MSBuild Structured Log Viewer's, read with MSBuild.StructuredLogger), how node names are made path-safe and numbered, what Get-Content returns per node kind, the Node property, the per-process cache, the pwsh 7.6 gate and the build-on-first-import, and VTree's Container viewer entry."
---

# PwrBuild - a binlog as a drive

`Mount-BinLog` mounts an MSBuild binary log as a read-only PSDrive (provider
`BinLog`) whose tree is the one the MSBuild Structured Log Viewer shows. Use it
instead of replaying a binlog to text or grepping `.vs\build.log` when the
question is about structure: which target, which project, which evaluation.

```powershell
Mount-BinLog                          # the last build's log: $env:lastBuildLog, else newest .vs\build*.binlog -> build:
Mount-BinLog .\msbuild.binlog -Name log
Get-ChildItem log:\                   # Kind, Duration, Result (ok/FAIL), Items (child count), Name
Get-ChildItem log:\ -Recurse -Depth 3 | Where-Object Kind -eq Error | Select-Object Title, File, Line
Get-ChildItem 'log:\app.csproj' | Where-Object Kind -eq Target | Sort-Object Duration -Descending
Get-Content 'log:\app.csproj\CoreCompile\Csc'      # command line + messages
Get-Content 'log:\Embedded Files\C\src\app\app.csproj' -Raw
Dismount-BinLog log
```

## The tree

The root is the build (`Get-Item log:\`: Succeeded, Duration). Under it, in the
log's order: the build's messages and properties, `Environment`, `Evaluation`
(one `ProjectEvaluation` per evaluation, with properties, items and imports),
each project (targets, then tasks, then messages), errors and warnings, the
analyzer's folders (`Top 10 most expensive tasks`, AssemblySearchPaths), and
the drive's own `Embedded Files` folder: every file the log embeds, laid out by
its original path with the drive colon dropped (`C:\src\a.csproj` is
`Embedded Files\C\src\a.csproj`). The log is analyzed after reading
(`BuildAnalyzer.AnalyzeBuild`), as the viewer does.

## Names

- A node's name is the viewer's title (`Name = Value` for a property or
  metadata), made path-safe: `:` `/` `\` become the look-alikes `꞉` (U+A789)
  `∕` (U+2215) `⧵` (U+29F5), `*` `?` become `_`, `[` `]` become `(` `)`,
  whitespace runs collapse to one space, ends are trimmed of dots and spaces,
  and anything past 120 characters is cut with `…`.
- Siblings with the same name are numbered in order: `Copy`, `Copy (2)`.
- So a Message task is named `Message꞉ <its text>`. Type paths with tab
  completion or wildcards (`Get-ChildItem 'log:\Message*'`) rather than
  spelling the look-alikes.

## Items and content

Each item is a `PwrBuild.BinLog.BinLogItem`: `Name`, `Kind`, `Title` (uncut),
`StartTime`, `EndTime`, `Duration`, `Succeeded`, `File`, `Line`,
`ChildCount`, and `Node`, the StructuredLogger node itself for anything else
(`$item.Node.GlobalProperties`, `.TargetFramework`, `.CommandLineArguments`).

`Get-Content` (with `-Raw` for one string) reads:

| Node | Content |
|---|---|
| Embedded file | its text |
| Project, ProjectEvaluation, Import | the project or imported file's source, when the log embeds it |
| Task | its command line, then its messages |
| Property, Metadata | the value |
| anything else | the viewer's full text of the node |

## Behaviour worth knowing

- **Read once per process.** The first touch of a log reads and analyzes it
  (about a second for a 2 MB log); later calls and other drives over the same
  file reuse it, and a rewritten file is read again. The last drive removed
  over a log lets the tree go. A whole-log `-Recurse` visits every node (2.1M
  for a 2 MB log, about 50 s): prefer `-Depth`, or start lower in the tree.
- **Read-only.** New/Set/Remove/Rename-Item and Set-Content are refused.
- **pwsh 7.6+ only.** `PwrBuild.psm1` loads the provider and dot-sources
  `BinLog.ps1` only there; Windows PowerShell gets the rest of the module.
- **Built on first import.** A clone runs
  `src/PwrBuild.BinLog/Build-BinLogProvider.ps1` from the psm1, which builds
  into `lib/` (gitignored) when it is missing or the clone moved to another
  commit (`lib/.commit`); it needs the .NET 10 SDK. A pwsh holding the old
  build keeps it until it closes (.NET cannot unload): test a change in a new
  pwsh, and `Build-BinLogProvider.ps1 -Force` after an uncommitted edit.
- **VTree.** `V` on a `.binlog` opens it in the tree through a viewer entry
  (`Show = 'Container'`, `Requires = 'Test-BinLog', 'Mount-BinLog'`,
  `Mount = 'Mount-BinLog -Path $Path -Name $Name -Scope Global -ErrorAction Stop'`).
  Containers go to the tree pane (sorted by VTree, not in log order), leaves to
  the file pane, and the Info panel shows the item's properties.

## Working on the provider

Sources are in `src/PwrBuild.BinLog` (`BinLogProvider` over `BinLogTree`,
`BinLogCache`, `NodeName`, `BinLogText`); tests in
`tests/PwrBuild.BinLog.Tests` make a real binlog at run time by building a
generated project with `dotnet msbuild -bl`, and drive the provider through a
hosted PowerShell engine. `dotnet test PwrBuild.slnx` at the module root.
