#Requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$exe=Join-Path (Split-Path $PSScriptRoot -Parent) 'bin\LocalRdpMcp.exe'
$expected=$null
foreach ($round in 1..3) {
    $lines=@(
        '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"desk-reuse-test","version":"1"}}}'
        '{"jsonrpc":"2.0","method":"notifications/initialized"}'
        '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"desktop_status","arguments":{}}}'
        '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"desktop_start","arguments":{}}}'
    )
    $replies=@($lines | & $exe --stdio | ForEach-Object { $_ | ConvertFrom-Json })
    if ($LASTEXITCODE -or $replies.Count -ne 3){throw 'Handshake failed'}
    foreach ($reply in $replies[1..2]) {
        if ($reply.error -or $reply.result.isError) {throw 'No ready tray. No new login attempted.'}
        $s=$reply.result.content[0].text | ConvertFrom-Json
        if (!$s.owned -or !$s.connected -or !$s.viewerOffScreen -or $s.previewVisible -or $s.childSessionId -eq $s.parentSessionId) {throw 'Expected a hidden, connected child'}
        $identity="$($s.parentSessionId)/$($s.childSessionId)/$($s.brokerPid)/$($s.agentPid)"
        if ($null -eq $expected) {$expected=$identity}
        if ($expected -ne $identity) {throw 'Session or broker changed'}
    }
    Write-Host "Client $round / parent, child, broker PID, agent PID = $identity / hidden, off screen"
    Start-Sleep -Milliseconds 350
}
Write-Host 'PASS. No input, screenshots or new Windows sign-in requested.'
