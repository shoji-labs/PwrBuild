[CmdLetBinding()]
param(
  [Parameter(ValueFromRemainingArguments = $true)]
  [string[]]$args
)

begin {
  $aliasExecuted = $MyInvocation.InvocationName
  Write-Verbose "Executing alias: $aliasExecuted with arguments: $args"
  Enter-VsShell | Write-Verbose
  $cmd = Get-Command $aliasExecuted -ErrorAction Ignore
  if ($null -eq $cmd) {
    Write-Warning "Alias $aliasExecuted not found after entering VS Shell."
  }
}

process {
  Write-Verbose "Removing PwrBuild Aliases that are not needed in DevShell"
  $global:_pwrbuild_aliases | ForEach-Object {
    $aliasName = $_
    Remove-Item -Path "Alias:$aliasName" -Force -ErrorAction SilentlyContinue
  }
  $global:_pwrbuild_aliases = @()
}

end {
  .$aliasExecuted @args
}

