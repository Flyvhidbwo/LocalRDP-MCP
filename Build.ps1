[CmdletBinding()]
param([string]$BuildDir = (Join-Path $env:TEMP 'LocalRdpMcpBuild'),[switch]$SkipHost,[switch]$SetupOnly)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -version '[17.0,18.0)' -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if (!$vs) { throw 'Visual Studio 2022 with C++, ATL, CMake and Roslyn is required' }
$cc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$cmake = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
if (!(Test-Path $cmake)) { $cmake = (Get-Command cmake.exe).Source }
$flags = @("/win32icon:$root\assets\LocalRDP.ico",'/nologo','/deterministic+','/optimize+','/platform:x64','/utf8output','/codepage:65001','/warnaserror+','/langversion:9.0')
& $cc @flags "/out:$bin\ChildSessions.exe" "$root\src\ChildSessions.cs"
if ($LASTEXITCODE) { throw 'Setup build failed' }
if ($SetupOnly) { return }
if (!$SkipHost) {
    & $cmake -S "$root\vendor\LocalRDP" -B $BuildDir -G 'Visual Studio 17 2022' -A x64
    if ($LASTEXITCODE) { throw 'CMake configuration failed' }
    & $cmake --build $BuildDir --config Release --parallel
    if ($LASTEXITCODE) { throw 'Host build failed' }
    Copy-Item -LiteralPath "$BuildDir\bin\Release\localrdp.exe" -Destination $bin -Force
}
$shared = @("$root\src\Program.cs","$root\src\Catalog.cs")
$server = $shared + @("$root\src\Bridge.cs","$root\src\DesktopClient.cs","$root\src\WindowMode.cs")
$desk = $shared + @("$root\src\Bridge.cs","$root\src\Session.cs","$root\src\Desk.cs","$root\src\Lease.cs","$root\src\AgentLaunch.cs")
$agent = $shared + @("$root\src\Agent.cs","$root\src\ChildTree.cs","$root\src\Input.cs","$root\src\TestPad.cs")
$wpf = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$uia = @("/r:$wpf\WindowsBase.dll","/r:$wpf\UIAutomationTypes.dll","/r:$wpf\UIAutomationClient.dll")
& $cc @flags @uia "/out:$bin\LocalRdpMcp.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll @server
if ($LASTEXITCODE) { throw 'MCP build failed' }
& $cc @flags /target:winexe /define:DESK "/out:$bin\LocalRdpDesk.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll @desk
if ($LASTEXITCODE) { throw 'Tray broker build failed' }
& $cc @flags @uia /target:winexe /define:AGENT "/out:$bin\ChildAgent.exe" /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll @agent
if ($LASTEXITCODE) { throw 'Child agent build failed' }
Write-Host "Built $bin"
