#Requires -PSEdition Core
#Requires -Version 7.6
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$Force,
    [string]$DotnetVersion = '10'
)

# Builds the binlog provider into PwrBuild's lib/ when it is missing, or when
# the clone has moved to another commit since the last build (a pull), so a
# clone is importable with no step by hand. PwrBuild.psm1 runs this on pwsh
# 7.6 and later only; Windows PowerShell keeps the rest of the module.
#
# The body runs in a child scope so nothing it sets stays in the importing
# module's scope.
& {
    $ErrorActionPreference = 'Stop'

    $moduleRoot = Split-Path (Split-Path $PSScriptRoot)
    $lib = Join-Path $moduleRoot 'lib'
    $target = Join-Path $lib 'PwrBuild.BinLog.dll'
    $stamp = Join-Path $lib '.commit'
    $project = Join-Path $PSScriptRoot 'PwrBuild.BinLog.csproj'

    # The commit of the sources: an installed copy (the Gallery package) has
    # no git, and its lib/ is final.
    $commit = if (Get-Command git -CommandType Application -ErrorAction Ignore) { git -C $moduleRoot rev-parse HEAD 2>$null }
    $built = if (Test-Path -LiteralPath $stamp) { (Get-Content -LiteralPath $stamp -Raw).Trim() }
    if (-not $Force -and (Test-Path -LiteralPath $target) -and (-not $commit -or $commit -eq $built)) {
        Write-Verbose "The binlog provider is built for this commit in $lib; skipping. Pass -Force to rebuild."
        return
    }

    # dotnet: on PATH, else a user-mode install (~/.dotnet, or DOTNET_ROOT).
    $exe = if ($IsWindows) { 'dotnet.exe' } else { 'dotnet' }
    $dotnet = (Get-Command dotnet -CommandType Application -ErrorAction Ignore | Select-Object -First 1).Source
    if (-not $dotnet) {
        $dotnet = @($env:DOTNET_ROOT, (Join-Path $HOME '.dotnet')) | Where-Object { $_ } |
            ForEach-Object { Join-Path $_ $exe } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if ($dotnet) { $env:DOTNET_ROOT = Split-Path $dotnet }
    }

    $sdks = @(if ($dotnet) { & $dotnet --list-sdks 2>$null })
    $fits = @($sdks | Where-Object { $_ -match '^(\d+)\.' -and [int]$Matches[1] -ge [int]$DotnetVersion })
    if ($fits.Count -eq 0) {
        $how = if ($IsMacOS) { 'brew install --cask dotnet-sdk' }
            elseif ($IsWindows) { "winget install Microsoft.DotNet.SDK.$DotnetVersion" }
            else { 'https://dotnet.microsoft.com/download' }
        throw "PwrBuild's binlog drive is built on its first import and needs the .NET $DotnetVersion SDK. Install it ($how) and import again."
    }

    # A pwsh that loaded the previous build holds its files (.NET cannot
    # unload an assembly): that build is kept until those sessions close.
    $holders = @(Get-Process pwsh -ErrorAction Ignore | Where-Object {
            $_.Modules.FileName | Where-Object { $_ -and $_.StartsWith($lib, [System.StringComparison]::OrdinalIgnoreCase) }
        })
    if ($holders.Count -gt 0 -and (Test-Path -LiteralPath $target)) {
        Write-Warning "PwrBuild's binlog drive was updated, but pwsh $($holders.Id -join ', ') has the previous build loaded; it is used until those sessions close."
        return
    }

    Write-Information 'Building the PwrBuild binlog drive (once per update)...' -InformationAction Continue

    # Built aside, then copied in: intermediates stay out of the clone, and a
    # failed build leaves lib/ as it was.
    $temp = [System.IO.Path]::GetTempPath()
    $out = Join-Path $temp ('PwrBuild.BinLog.build-' + [guid]::NewGuid().ToString('N'))
    try {
        $log = [System.Collections.Generic.List[string]]::new()
        & $dotnet build $project -c $Configuration -o $out --artifacts-path (Join-Path $temp 'PwrBuild.BinLog.artifacts') -noautoresponse 2>&1 |
            ForEach-Object { $log.Add("$_"); $_ } | Write-Verbose
        if ($LASTEXITCODE -ne 0) {
            $errors = @($log | Where-Object { $_ -match ': error ' } | Select-Object -Unique)
            $shown = if ($errors.Count -gt 0) { $errors | Select-Object -First 10 } else { $log | Select-Object -Last 20 }
            throw "dotnet build failed with exit code $LASTEXITCODE (& '$PSCommandPath' -Verbose -Force shows the whole build):`n$($shown -join "`n")"
        }

        New-Item -ItemType Directory -Force $lib | Out-Null
        Copy-Item (Join-Path $out '*') $lib -Recurse -Force
        if ($commit) { Set-Content -LiteralPath $stamp -Value $commit }
        Write-Verbose "Built the binlog provider into $lib."
    } finally {
        Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue
    }
}
