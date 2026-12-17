#Requires -Version 7.0
[CmdletBinding()]
param(
  [ValidateSet('Codex','DSH','Claude')][string[]]$Targets=@('Codex'),
  [switch]$All,[switch]$Remove,[string]$ExportOnly,[string]$PreviousCodexCommand
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
if($All){$Targets='Codex','DSH','Claude'}
if($Remove -and ($ExportOnly -or $PreviousCodexCommand)){throw 'Choose remove, export, or install separately.'}
$exe=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'bin\LocalRdpMcp.exe')).Path
$utf8=[Text.UTF8Encoding]::new($false,$true)
$quoted=$exe.Replace("'","''")
$block=@"
# BEGIN LocalRDP-MCP managed
- insert:
    - id: mcp-localrdp
      name: '@deepseek-ai/dsh-mcp-client'
      config:
        serverName: localrdp
        transport: stdio
        command: '$quoted'
        args: ['--stdio']
        toolCallTimeoutMs: 125000
# END LocalRDP-MCP managed
"@
$block=$block.Replace([string][char]13,'')
$cmdJson=ConvertTo-Json -InputObject $exe -Compress
if($ExportOnly){
    $null=New-Item -Path $ExportOnly -ItemType Directory -Force
    $files=@{
        'localrdp.patch.yml'=$block
        'codex.toml'="[mcp_servers.localrdp]$([char]10)command = $cmdJson$([char]10)args = [""--stdio""]$([char]10)startup_timeout_sec = 15$([char]10)tool_timeout_sec = 125"
        'mcp.json'=(@{mcpServers=@{localrdp=@{type='stdio';command=$exe;args=@('--stdio')}}}|ConvertTo-Json -Depth 6)
    }
    foreach($name in $files.Keys) {
        $path=Join-Path $ExportOnly $name
        if(Test-Path -LiteralPath $path){throw "Export file already exists: $name"}
        Set-Content -LiteralPath $path -Value $files[$name] -Encoding utf8
    }
    Write-Host 'Exported local registration snippets only.'
    return
}
# Preserve unrelated settings byte for byte. Write a same-directory replacement
# and refuse to replace a file that changed between reading and writing.
function Set-CheckedContent([string]$Path,[string]$Before,[string]$After) {
    $tmp=$Path+'.localrdp-'+[guid]::NewGuid().ToString('N')
    try {
        [IO.File]::WriteAllBytes($tmp,$utf8.GetBytes($After))
        if(Test-Path -LiteralPath $Path) {
            if((Get-Item -LiteralPath $Path -Force).LinkType){throw "Refusing to replace a link: $Path"}
            if($utf8.GetString([IO.File]::ReadAllBytes($Path)) -cne $Before){throw "File changed: $Path"}
            [IO.File]::Replace($tmp,$Path,[System.Management.Automation.Language.NullString]::Value)
        }else{
            if($Before.Length){throw "Config was moved: $Path"}
            [IO.File]::Move($tmp,$Path)
        }
    } finally {if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp}}
}
function Set-CodexServer {
    if(!$PreviousCodexCommand){
        & "$PSScriptRoot\Register-Codex.ps1" -Remove:$Remove
        return
    }
    $cli=(Get-Command codex.exe -ErrorAction Stop).Source
    $current=(& $cli mcp get localrdp --json | ConvertFrom-Json)
    if($LASTEXITCODE -or !$current.enabled){throw 'Expected an enabled Codex entry.'}
    if($current.transport.command -eq $exe){return}
    if($current.transport.command -ne $PreviousCodexCommand -or ($current.transport.args -join ' ') -ne '--stdio'){throw 'Codex path differs from supplied source.'}
    $cfgRoot=if($env:CODEX_HOME){$env:CODEX_HOME}else{Join-Path $env:USERPROFILE '.codex'}
    $path=Join-Path $cfgRoot 'config.toml'
    $before=$utf8.GetString([IO.File]::ReadAllBytes($path))
    $original=ConvertTo-Json -Compress -InputObject $current.transport.command
    $pattern='(?m)(^\[mcp_servers\.localrdp\][ \t]*\r?\n[ \t]*command[ \t]*=[ \t]*)'+[regex]::Escape($original)+'(?=[ \t]*\r?$)'
    if([regex]::Matches($before,$pattern).Count -ne 1){throw 'Expected one project-generated Codex entry.'}
    $after=[regex]::Replace($before,$pattern,{param($m) $m.Groups[1].Value+$cmdJson})
    Set-CheckedContent $path $before $after
    try {
        $r=(& $cli mcp get localrdp --json | ConvertFrom-Json)
        if($LASTEXITCODE -or $r.transport.command -ne $exe -or !$r.enabled){throw 'Codex verification failed.'}
    }catch{ Set-CheckedContent $path $after $before; throw }
}
function Set-DshServer {
    $root=if($env:DSH_HOME){$env:DSH_HOME}else{Join-Path $env:USERPROFILE '.dsh'}
    if(!(Test-Path -LiteralPath $root -PathType Container)){throw 'Initialize DSH first.'}
    $path=Join-Path $root 'cordis.patch.yml'
    $before=if(Test-Path -LiteralPath $path){$utf8.GetString([IO.File]::ReadAllBytes($path))}else{''}
    $nl=if($before.Contains([string][char]13)){"$([char]13)$([char]10)"}else{[string][char]10}
    $snippet=$block.Replace([string][char]10,$nl)
    $marker=$nl+$snippet+$nl
    if($before.Contains($marker)){
        if(!$Remove){return}
        $after=$before.Replace($marker,'')
    }else{
        if($before -match '(?i)localrdp'){throw 'DSH already has a different LocalRDP entry. Original kept.'}
        if($Remove){return}
        $profiles=Join-Path $root 'profiles'
        if(Test-Path -LiteralPath $profiles){
            foreach($dir in Get-ChildItem -LiteralPath $profiles -Directory){
                $patch=Join-Path $dir.FullName 'cordis.patch.yml'
                if((Test-Path -LiteralPath $patch) -and (Select-String -LiteralPath $patch -Pattern 'localrdp' -Quiet)){throw 'Duplicate DSH profile entry. Original kept.'}
            }
        }
        $first=($before.TrimStart([char]0xfeff) -split '\r?\n' | Where-Object {$_ -notmatch '^\s*(#.*)?$'} | Select-Object -First 1)
        if($first -and ($first -notmatch '^-\s' -or $before -match '(?m)^\.\.\.\s*$')){throw 'Unsupported DSH YAML layout. Use -ExportOnly.'}
        $after=$before+$marker
    }
    Set-CheckedContent $path $before $after
    try {
        if($utf8.GetString([IO.File]::ReadAllBytes($path)) -cne $after){throw 'DSH write verification failed.'}
        $cli=Get-Command dsh.cmd -ErrorAction SilentlyContinue | Select-Object -First 1
        if($cli -and (Test-Path -LiteralPath (Join-Path $root 'profiles\web\package.json'))){
            $rows=@(& $cli.Source web --dump-config 2>&1)
            $n=@($rows | Where-Object {$_ -match 'mcp-localrdp\b'}).Count
            if($LASTEXITCODE -or $n -ne [int](!$Remove)){throw 'DSH web profile verification failed.'}
        }
    } catch {Set-CheckedContent $path $after $before; throw}
}
function Set-ClaudeServer {
    $cli=(Get-Command claude.cmd -ErrorAction Stop | Select-Object -First 1).Source
    $result=(@(& $cli mcp get localrdp 2>&1) -join [char]10)
    if(!$LASTEXITCODE) {
        if(!$result.Contains($exe,[StringComparison]::OrdinalIgnoreCase) -or $result -notmatch '(?i)scope:\s*user' -or $result -notmatch 'args:\s*--stdio'){throw 'Different Claude entry, scope or arguments. Original kept.'}
        if($Remove){
            & $cli mcp remove -s user localrdp
            if($LASTEXITCODE){throw 'Claude removal failed.'}
        }
        return
    }
    if($result -notmatch 'No MCP server (named|found)'){throw 'Cannot determine Claude MCP registration.'}
    if($Remove){return}
    & $cli mcp add -s user --transport stdio localrdp -- $exe --stdio
    if($LASTEXITCODE){throw 'Claude registration failed.'}
    $verify=(@(& $cli mcp get localrdp 2>&1) -join [char]10)
    if($LASTEXITCODE -or !$verify.Contains($exe,[StringComparison]::OrdinalIgnoreCase)){throw 'Check Claude registration.'}
}
$failed=@()
$completed=0
foreach($target in ($Targets | Select-Object -Unique)){
    if($All) {
        $dshPath=if($env:DSH_HOME){$env:DSH_HOME}else{Join-Path $env:USERPROFILE '.dsh'}
        if(($target -eq 'Codex' -and !(Get-Command codex.exe -ErrorAction SilentlyContinue)) -or
           ($target -eq 'Claude' -and !(Get-Command claude.cmd -ErrorAction SilentlyContinue)) -or
           ($target -eq 'DSH' -and !(Test-Path -LiteralPath $dshPath -PathType Container))){
            Write-Warning "$target skipped. Required CLI or configuration directory not found."
            continue
        }
    }
    try {
        switch($target){
            Codex {Set-CodexServer}
            DSH {Set-DshServer}
            Claude {Set-ClaudeServer}
        }
        $completed++
        Write-Host "$target OK"
    } catch {
        if(!$All){throw}
        $failed+=$target
        Write-Warning "$target failed. $($_.Exception.Message)"
    }
}
if($failed.Count){throw ('Review failed registrations: '+($failed -join ', '))}
if($completed -eq 0){throw 'No supported clients found. Use -ExportOnly to generate configuration files.'}
