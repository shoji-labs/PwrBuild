# PwrBuild

PowerShell module providing build, deploy, and error-navigation tooling for C++ and .NET projects in Visual Studio environments. Works natively on Windows and transparently bridges WSL to the Windows toolchain for builds that require it.

**Documentation:** [shoji-labs.github.io/docs/pwrbuild](https://shoji-labs.github.io/docs/pwrbuild/). `Get-Help <command> -Online` opens a command's page.

## Installation

**From the PowerShell Gallery:**
```powershell
Install-Module PwrBuild -Scope CurrentUser
```

**From source:**
```powershell
# PowerShell Core
git clone https://github.com/shoji-labs/PwrBuild.git "$HOME\Documents\PowerShell\Modules\PwrBuild"

# Windows PowerShell
git clone https://github.com/shoji-labs/PwrBuild.git "$env:USERPROFILE\Documents\WindowsPowerShell\Modules\PwrBuild"
```

Then in a PowerShell session:
```powershell
Import-Module PwrBuild
```

## Core Commands

### Build

```powershell
# Auto-detect solution/project and build
build

# Specific configuration and platform
build -Configuration Release -Platform ARM64ec

# Build a specific target
build -Target "Apps\MyApp\MyAppPackage"
```

`build` auto-detects `.sln` and `.*proj` files in the working directory. If a `.vcxproj` is found and you're in WSL, it transparently re-invokes on the Windows side.

### Deploy (Build + Sideload)

```powershell
# Build and sideload the default package (reads BUILD_CUSTOM_PARAM01)
dpb

# Build and sideload a Release build
dpb -Configuration Release

# Skip the build step, just redeploy last output
dpb -SkipBuild
```

`dpb` (`Deploy-ProjectBuild`) always runs on the Windows side (invokes Windows from WSL if needed).

### Build Errors

```powershell
# Open the first build error in your editor
goerror

# Open the 2nd and 3rd errors (skip first)
goerror -first 2 -skip 1

# List all errors as objects
Get-BuildErrors

# Include warnings
Get-BuildErrors -IncludeWarnings
```

### File Editing

```powershell
# Open a file at a specific line (terminal-aware editor)
edit src\foo.cpp 42
```

`Edit-File` (aliased as `edit`) selects the right editor based on the current terminal:

| Terminal | Editor |
|----------|--------|
| Visual Studio (DevHub) | VS DTE — opens in the running VS instance |
| VS Code | `code --goto file:line` |
| Claude Code | `vim.exe` in a new window |
| Other | `vim.exe` inline |

### VS Developer Shell

```powershell
# Initialize the Visual Studio developer environment
Enter-VsShell
```

Finds the latest Visual Studio installation (Enterprise → Professional → Community, 2022 → 2019) and loads its developer shell. Falls back to `dotnet msbuild` on Linux/macOS.

### Binlog Drive

On pwsh 7.6 and later, an MSBuild binary log mounts as a read-only drive whose
tree is the one the [MSBuild Structured Log Viewer](https://msbuildlog.com)
shows: the build, its evaluations, projects, targets, tasks, messages,
properties, items, errors and warnings, plus an `Embedded Files` folder with the
projects and imports the log carries. The log is read with the viewer's own
library, [MSBuild.StructuredLogger](https://www.nuget.org/packages/MSBuild.StructuredLogger).

```powershell
Mount-BinLog                                   # the last build's log, as build:
Get-ChildItem build:\                          # Kind, Duration, Result, Items, Name
Get-ChildItem 'build:\app.csproj' | Where-Object Kind -eq Target | Sort-Object Duration -Descending
Get-Content 'build:\app.csproj\CoreCompile\Csc'           # a task's command line and messages
Get-Content 'build:\Embedded Files\C\src\app\app.csproj'  # a file the log embeds
(Get-Item 'build:\app.csproj').Node            # the StructuredLogger node itself
Dismount-BinLog build
```

- A node's name is the viewer's title, made path-safe: `:` `/` `\` become
  look-alikes (`꞉` `∕` `⧵`), and long text is cut at 120 characters (Get-Content
  has the whole text). Siblings with the same title are numbered: `Copy (2)`.
- In [VTree](https://github.com/shoji-labs/VTree), `V` on a `.binlog` opens it
  in the tree with a `Show = 'Container'` viewer entry calling `Mount-BinLog`.
- The provider is compiled on the first import of a clone (it needs the .NET 10
  SDK once); the Gallery package ships it built. Windows PowerShell 5.1 loads
  the rest of PwrBuild without it.

## Environment Variables

These control default `dpb` behavior and can be set in your profile:

```powershell
$env:BUILD_CUSTOM_PARAM01  = "MyApp"              # Package name token
$env:BUILD_DEFAULT_TARGET  = "Apps\{0}\{0}Package" # MSBuild target template
$env:BUILD_APPX_RECIPE     = ".\BuildResults\{0}-{1}\{2}Package\bin\{2}Package\{2}Package.build.appxrecipe"
```

`{0}` = `BUILD_CUSTOM_PARAM01`, `{1}` = Platform, `{2}` = package name.

## Developer Mode (Windows)

Symlink creation during builds requires Windows Developer Mode. PwrBuild provides helpers:

```powershell
# Check whether Developer Mode is enabled
Confirm-DevMode

# Enable Developer Mode (requires admin)
Setup-DevMode
```

## WSL Support

`Invoke-OnWindowsIfWsl` transparently re-invokes the calling script on the Windows side when running from WSL. This is used automatically by `build` (for C++ projects) and `dpb` (always). You can use it in your own scripts:

```powershell
Invoke-OnWindowsIfWsl  # at the top of any script that requires Windows tooling
```

## All Exported Commands

| Command / Alias | Description |
|-----------------|-------------|
| `build` | Build project (auto-detects solution/project) |
| `dpb` / `Deploy-ProjectBuild` | Build and sideload appx package |
| `Enter-VsShell` | Initialize VS developer shell |
| `goerror` / `Edit-BuildErrors` | Open build errors in editor |
| `Get-BuildErrors` | List build errors as objects |
| `edit` / `Edit-File` | Open file at line in terminal-aware editor |
| `Invoke-OnWindowsIfWsl` | Re-invoke script on Windows side from WSL |
| `Get-RepoRoot` | Find the git repository root |
| `Confirm-DevMode` | Check Windows Developer Mode status |
| `Setup-DevMode` | Enable Windows Developer Mode (admin) |
| `test-build` | Run incremental build benchmarks |
| `Open-LastBinLog` | Open the last build `.binlog` in a viewer |
| `New-BuildResponseFile` | Put `Directory.Build.rsp` at the repo root: every build writes its logs to `.vs` |
| `Mount-BinLog` | Mount a `.binlog` as a drive, browsed as the Structured Log Viewer shows it (pwsh 7.6+) |
| `Dismount-BinLog` | Remove a binlog drive |
| `Test-BinLog` | Whether a file is an MSBuild binary log (by its bytes) |

## See Also

- [CHANGELOG](CHANGELOG.md)
- [GitHub repository](https://github.com/shoji-labs/PwrBuild)
