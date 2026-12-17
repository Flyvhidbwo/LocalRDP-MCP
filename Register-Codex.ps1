#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Remove)
$ErrorActionPreference='Stop'
$cli=(Get-Command codex.exe -ErrorAction Stop).Source
$exe=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'bin\LocalRdpMcp.exe')).Path
$cfgRoot=if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $env:USERPROFILE '.codex' }
$cfg=Join-Path $cfgRoot 'config.toml'
$existing=(& $cli mcp get localrdp --json 2>$null)
if ($LASTEXITCODE -eq 0) {
    if (($existing | ConvertFrom-Json).transport.command -ne $exe) { throw 'Name localrdp is already registered to another executable.' }
    if ($Remove) {
        & $cli mcp remove localrdp
        if($LASTEXITCODE) { throw 'Cannot remove MCP registration.' }
    } else { Write-Host 'Already registered.' }
    return
}
if ($Remove) {return}
if (!(Test-Path -LiteralPath $cfgRoot)) {New-Item -ItemType Directory -Path $cfgRoot | Out-Null}
if ((Test-Path -LiteralPath $cfg) -and (Select-String -Path $cfg -Pattern '^\s*\[\s*mcp_servers\.localrdp\s*\]')) {
    throw 'Existing localrdp section found. Resolve the Codex CLI error before registering.'
}
$command=ConvertTo-Json -Compress -InputObject $exe
$section=@"

[mcp_servers.localrdp]
command = $command
args = ["--stdio"]
startup_timeout_sec = 15
tool_timeout_sec = 125

"@
$oldLength=if(Test-Path -LiteralPath $cfg){(Get-Item -LiteralPath $cfg).Length}else{0}
$bytes=[Text.UTF8Encoding]::new($false).GetBytes($section)
function Write-Registration([bool]$rollback) {
    $stream=[IO.File]::Open($cfg,'OpenOrCreate','ReadWrite','None')
    try {
        if ($rollback) {
            if($stream.Length -ne $oldLength+$bytes.Length){throw 'Config changed concurrently; inspect config.toml.'}
            $stream.Position=$oldLength
            $check=[byte[]]::new($bytes.Length)
            $null=$stream.Read($check,0,$check.Length)
            if([Convert]::ToBase64String($check) -ne [Convert]::ToBase64String($bytes)){throw 'Config changed concurrently; inspect config.toml.'}
            $stream.SetLength($oldLength)
        } else {
            if($stream.Length -ne $oldLength){throw 'Config changed concurrently; retry.'}
            $stream.Position=$oldLength
            $stream.Write($bytes,0,$bytes.Length)
        }
    } finally { $stream.Dispose() }
}
Write-Registration $false
try {
    $result=(& $cli mcp get localrdp --json | ConvertFrom-Json)
    if ($LASTEXITCODE -ne 0 -or $result.transport.command -ne $exe -or !$result.enabled) {throw 'Registration verification failed.'}
    Write-Host "Registered localrdp: $exe"
} catch {
    Write-Registration $true
    throw
}
