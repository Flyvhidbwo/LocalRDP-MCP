$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (!$env:GITHUB_ACTIONS -or !$env:RUNNER_TEMP) { throw 'This release smoke is for a disposable GitHub-hosted runner' }

$root = Join-Path $env:RUNNER_TEMP ('LocalRDP Harness smoke ' + [guid]::NewGuid().ToString('N'))
$runtime = Join-Path $root 'harness'
$archive = Join-Path $root 'release.zip'
$env:DSH_HOME = Join-Path $root 'dsh-home'
$env:DSH_TELEMETRY_DISABLED = '1'
$null = New-Item -ItemType Directory -Path $runtime, $env:DSH_HOME

try {
    $asset = 'https://github.com/Flyvhidbwo/LocalRDP-MCP/raw/d42f0bd70dd12965601725cbadcab30889edb3c1/LocalRDP-MCP-v1.2.0-win-x64.zip'
    Invoke-WebRequest -Uri $asset -OutFile $archive -TimeoutSec 45 -MaximumRetryCount 2 -RetryIntervalSec 3
    $expected = '9236fffc8c4db471c5b784b88eeb11be814b00618d3428e7060d78077a046f25'
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
        throw 'Downloaded release is not the pinned v1.2.0 archive'
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $root
    $release = Join-Path $root 'LocalRDP-MCP'
    $exe = Join-Path $release 'bin\LocalRdpMcp.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Release MCP executable is missing' }

    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'static-registration.mjs') -Destination $runtime
    Push-Location -LiteralPath $runtime
    try {
        npm install --ignore-scripts --no-audit --no-fund --registry=https://registry.npmjs.org --fetch-retries=1 --fetch-timeout=30000 @deepseek-ai/dsh@0.4.0-alpha.2

        # Run only the DSH target of the verified release installer; it has a dedicated
        # DSH_HOME and does not need to change PATH, start a tray, or configure other clients.
        & (Join-Path $release 'Register.ps1') -Targets DSH
        $cli = Join-Path $runtime 'node_modules\@deepseek-ai\dsh\lib\bin.js'
        $rows = @(node $cli web --dump-config | Select-String 'mcp-localrdp\b')
        if ($rows.Count -ne 1) { throw 'Expected one static LocalRDP row in the resolved Web profile' }
        node ./static-registration.mjs
    } finally {
        Pop-Location
    }

    # Check the exact release executable path, not similarly named processes.
    $procs = @(Get-CimInstance -ClassName Win32_Process -Filter "Name = 'LocalRdpMcp.exe'" |
        Where-Object { $_.ExecutablePath -eq $exe })
    if ($procs.Count) { throw "Released MCP process did not exit after Web shutdown ($($procs.Count) remain)" }
    Write-Host 'Released LocalRdpMcp.exe is no longer running.'
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
