# The binlog drive's functions. PwrBuild.psm1 dot-sources this file on pwsh
# 7.6 and later only, after loading the provider (lib/PwrBuild.BinLog.dll).

function Test-BinLog {
    <#
    .SYNOPSIS
        Whether a file is an MSBuild binary log.
    .DESCRIPTION
        Reads the file's bytes, never its name: a binlog is a gzip stream whose
        first decompressed bytes are the log's format version.
    .PARAMETER Path
        The file to test.
    .EXAMPLE
        Test-BinLog .vs\build.binlog

    .LINK
        https://shoji-labs.github.io/docs/pwrbuild/test-binlog
    #>
    [CmdletBinding(HelpUri = 'https://shoji-labs.github.io/docs/pwrbuild/test-binlog')]
    [OutputType([bool])]
    param(
        [Parameter(Mandatory, Position = 0, ValueFromPipeline, ValueFromPipelineByPropertyName)]
        [Alias('FullName')]
        [string]$Path
    )

    process {
        $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
        [PwrBuild.BinLog.BinLogProbe]::IsBinLog($resolved)
    }
}

function Get-LastBinLogPath {
    # The log of the last build: the one build recorded in $env:lastBuildLog,
    # else the newest under the repository's .vs folder (Open-LastBinLog's rule).
    if ($env:lastBuildLog -and (Test-Path -LiteralPath "$($env:lastBuildLog).binlog")) {
        return (Resolve-Path -LiteralPath "$($env:lastBuildLog).binlog").ProviderPath
    }

    $repoRoot = Get-RepoRoot
    if (-not $repoRoot) {
        return $null
    }

    $vsDir = Join-Path $repoRoot '.vs'
    Get-ChildItem -LiteralPath $vsDir -Filter 'build*.binlog' -File -ErrorAction Ignore |
        Sort-Object LastWriteTime | Select-Object -Last 1 | ForEach-Object FullName
}

function Mount-BinLog {
    <#
    .SYNOPSIS
        Mount an MSBuild binary log as a drive, browsed as the MSBuild
        Structured Log Viewer shows it.
    .DESCRIPTION
        Wraps New-PSDrive -PSProvider BinLog. The drive's tree is the viewer's:
        the build at the root, then its evaluations, projects, targets, tasks,
        messages, properties, items, errors and warnings, plus an
        'Embedded Files' folder with the projects and imports the log carries.

        Get-ChildItem lists a node's children (Kind, Duration, Result, Items,
        Name), Get-Content reads a node's text (an embedded file, a task's
        command line and messages, a message), and each item's Node property
        is the StructuredLogger node. Enter-VTree on the drive, or V on a
        .binlog file in VTree, browses it as a tree.

        The log is read once per session and read again when the file changes.
    .PARAMETER Path
        The .binlog file. Without it, the last build's log: $env:lastBuildLog,
        else the newest .vs\build*.binlog in the repository.
    .PARAMETER Name
        The drive's name. Defaults to the file name up to its first dot
        (build.20261217-101500.binlog is build:), numbered when taken by
        another log.
    .PARAMETER Scope
        PSDrive scope. Defaults to Global so the drive outlives the call.
    .EXAMPLE
        Mount-BinLog
        Get-ChildItem build:\
    .EXAMPLE
        Mount-BinLog .\msbuild.binlog -Name log
        Get-ChildItem 'log:\Evaluation'
        Get-Content 'log:\Embedded Files\C\src\app\app.csproj'

    .LINK
        https://shoji-labs.github.io/docs/pwrbuild/mount-binlog
    #>
    [CmdletBinding(HelpUri = 'https://shoji-labs.github.io/docs/pwrbuild/mount-binlog')]
    [OutputType([System.Management.Automation.PSDriveInfo])]
    param(
        [Parameter(Position = 0, ValueFromPipeline, ValueFromPipelineByPropertyName)]
        [Alias('FullName')]
        [string]$Path,

        [Parameter(Position = 1)]
        [string]$Name,

        [ValidateSet('Global', 'Local', 'Script')]
        [string]$Scope = 'Global'
    )

    process {
        $resolved = if ($Path) {
            $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
        } else {
            Get-LastBinLogPath
        }

        if (-not $resolved) {
            Write-Error 'No binlog given and none found for the last build. Pass -Path, or run a build first.'
            return
        }

        if (-not [PwrBuild.BinLog.BinLogProbe]::IsBinLog($resolved)) {
            Write-Error "'$resolved' is not an MSBuild binary log."
            return
        }

        $existing = Get-PSDrive -PSProvider BinLog -ErrorAction Ignore | Where-Object LogPath -eq $resolved
        if (-not $Name -and $existing) {
            Write-Verbose "$resolved is already mounted as $($existing[0].Name):"
            return $existing[0]
        }

        $driveName = $Name
        if (-not $driveName) {
            $baseName = ([System.IO.Path]::GetFileName($resolved) -split '\.')[0] -replace '[^\w-]', ''
            if (-not $baseName) { $baseName = 'binlog' }
            $driveName = $baseName
            $number = 2
            while (Get-PSDrive -Name $driveName -ErrorAction Ignore) {
                $driveName = "$baseName$number"
                $number++
            }
        }

        Write-Verbose "Mounting $resolved as ${driveName}:"
        New-PSDrive -Name $driveName -PSProvider BinLog -Root $resolved -Scope $Scope
    }
}

function Dismount-BinLog {
    <#
    .SYNOPSIS
        Remove a binlog drive.
    .DESCRIPTION
        Remove-PSDrive by another name. The last drive over a log lets go of
        the tree read from it.
    .PARAMETER DriveName
        The drive to remove: a name, a PSDriveInfo, or pipeline input.
    .EXAMPLE
        Dismount-BinLog build
    .EXAMPLE
        Get-PSDrive -PSProvider BinLog | Dismount-BinLog

    .LINK
        https://shoji-labs.github.io/docs/pwrbuild/dismount-binlog
    #>
    [CmdletBinding(HelpUri = 'https://shoji-labs.github.io/docs/pwrbuild/dismount-binlog')]
    param(
        [Parameter(Mandatory, Position = 0, ValueFromPipeline, ValueFromPipelineByPropertyName)]
        [Alias('Name')]
        [string[]]$DriveName
    )

    process {
        foreach ($drive in $DriveName) {
            Remove-PSDrive -Name $drive -PSProvider BinLog -Force -ErrorAction Stop
        }
    }
}
