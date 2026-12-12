<#
.SYNOPSIS
    Puts Directory.Build.rsp at the root of a repository, so every MSBuild or
    dotnet build there writes its logs to the root's .vs folder.

.DESCRIPTION
    Copies Templates\Directory.Build.rsp and makes sure .gitignore keeps .vs
    out of the repository and Directory.Build.rsp in it. An existing
    Directory.Build.rsp is left alone unless -Force is given.

.EXAMPLE
    New-BuildResponseFile

.EXAMPLE
    New-BuildResponseFile -Path X:\source\MyRepo -Force
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    # A folder inside the repository; the file goes to the repository's root.
    [string]$Path = '.',
    # Replace a Directory.Build.rsp that is already there.
    [switch]$Force
)

Push-Location -LiteralPath $Path
try { $root = Get-RepoRoot } finally { Pop-Location }
if (-not $root) {
    Write-Error "No git repository at or above '$Path'."
    return
}

$template = Join-Path $PSScriptRoot 'Templates' 'Directory.Build.rsp'
$responseFile = Join-Path $root 'Directory.Build.rsp'
if ((Test-Path -LiteralPath $responseFile) -and -not $Force) {
    Write-Verbose "$responseFile exists; -Force replaces it."
} elseif ($PSCmdlet.ShouldProcess($responseFile, 'Write the build response file')) {
    Copy-Item -LiteralPath $template -Destination $responseFile -Force
}

# Appends a line to .gitignore, on a line of its own even when the file does not end with a newline.
function Add-IgnoreLine([string]$line) {
    $endsMidLine = (Test-Path -LiteralPath $ignoreFile) -and ((Get-Content -LiteralPath $ignoreFile -Raw) -match '[^\r\n]\z')
    Add-Content -LiteralPath $ignoreFile -Value ($endsMidLine ? "`n$line" : $line)
}

$ignoreFile = Join-Path $root '.gitignore'
$ignored = (Test-Path -LiteralPath $ignoreFile) -and (Get-Content -LiteralPath $ignoreFile | Where-Object { $_.Trim() -in '.vs', '.vs/', '/.vs', '/.vs/' })
if (-not $ignored -and $PSCmdlet.ShouldProcess($ignoreFile, 'Ignore .vs')) {
    Add-IgnoreLine '.vs/'
}

# The usual Visual Studio .gitignore ignores *.rsp; this one belongs in the repository.
git -C $root check-ignore --quiet Directory.Build.rsp
if ($LASTEXITCODE -eq 0 -and $PSCmdlet.ShouldProcess($ignoreFile, 'Stop ignoring Directory.Build.rsp')) {
    Add-IgnoreLine '!Directory.Build.rsp'
}

Get-Item -LiteralPath $responseFile -ErrorAction Ignore
