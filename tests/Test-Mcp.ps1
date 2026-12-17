#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Tree,[switch]$Live,[switch]$Window,[switch]$WaitForIdle,[switch]$Concurrent,[switch]$PointerOnly,[ValidateRange(1,20)][int]$Rounds=1)
$ErrorActionPreference='Stop'
if($Tree -and ($Live -or $Window -or $PointerOnly -or $Concurrent)){throw 'Use -Tree separately.'}
if($Concurrent -and (!$Live -or $WaitForIdle -or $Window)) {throw 'Use -Concurrent with -Live only.'}
if($PointerOnly -and ($Live -or $Window -or $Concurrent)) {throw 'Use -PointerOnly by itself.'}
$root=Split-Path $PSScriptRoot -Parent
if (-not ('McpMonitor' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class McpMonitor {
 [StructLayout(LayoutKind.Sequential)] struct Pt { public int x,y; }
 [StructLayout(LayoutKind.Sequential)] struct InputTick { public uint cb,time; }
 [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputTick i);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
 public static bool NearCenter(){
   Pt pt; if(!GetCursorPos(out pt))return false;
   // The old, merely hidden preview was centered on the primary display.
   return Math.Abs(GetSystemMetrics(0)/2-pt.x)<350 && Math.Abs(GetSystemMetrics(1)/2-pt.y)<230;
 }
 [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window,out int pid);
 public static int ForegroundPid(){int pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return pid;}
 public static string State(){
   Pt p; InputTick tick=new InputTick(); tick.cb=8;
   if(!GetCursorPos(out p) || !GetLastInputInfo(ref tick)) throw new Exception("Parent desktop not accessible.");
   return p.x+","+p.y+";"+GetForegroundWindow().ToInt64()+";"+tick.time;
 }
}
'@
}
$psi=[Diagnostics.ProcessStartInfo]::new((Join-Path $root 'bin\LocalRdpMcp.exe'),'--stdio')
$psi.UseShellExecute=$false
$psi.CreateNoWindow=$true
$psi.RedirectStandardInput=$true
$psi.RedirectStandardOutput=$true
$psi.StandardOutputEncoding=[Text.UTF8Encoding]::new($false)
if($psi.PSObject.Properties['StandardInputEncoding']) { $psi.StandardInputEncoding=[Text.UTF8Encoding]::new($false) }
$p=[Diagnostics.Process]::Start($psi)
$writer=[IO.StreamWriter]::new($p.StandardInput.BaseStream,[Text.UTF8Encoding]::new($false),4096,$true)
$writer.AutoFlush=$true
$script:seq=0
$script:samples=0
$script:quiet=0
$script:parentSame=0
$script:distinct=0
$script:sidToClose=0
$script:awaiting=$false
function Assert-Check($cond,[string]$msg) { if (!$cond) { throw $msg } }
function Invoke-Request([string]$method,$params,[switch]$Monitor,[switch]$Notify) {
  $script:seq++
  $req=@{jsonrpc='2.0';method=$method;params=$params}
  if (!$Notify) { $req.id=$script:seq }
  $payload=ConvertTo-Json -InputObject $req -Depth 12 -Compress
  if($Monitor -and $WaitForIdle) {
    $base=[McpMonitor]::State()
    $quietTicks=0
    foreach($attempt in 1..220) {
      Start-Sleep -Milliseconds 75
      $sample=[McpMonitor]::State()
      if($sample -eq $base) { $quietTicks++ } else { $quietTicks=0 }
      $base=$sample
      if($quietTicks -ge 12) {break}
    }
    Assert-Check ($quietTicks -ge 12) 'No idle interval; no test input sent.'
  }
  if ($Monitor) { $start=[McpMonitor]::State();$fgBefore=[McpMonitor]::ForegroundPid();$same=$true }
  $checkMove=$Monitor -and $Concurrent -and $params.name -eq 'desktop_pointer'
  if($checkMove) {
    $dest="$($params.arguments.x),$($params.arguments.y)"
    $overlap=$start.StartsWith("$dest;")
  }
  $writer.WriteLine($payload)
  if ($Notify) {return}
  $script:awaiting=$true
  $pending=$p.StandardOutput.ReadLineAsync()
  $timer=[Diagnostics.Stopwatch]::StartNew()
  do {
    $complete=$pending.Wait($(if($PointerOnly -and $Monitor){2}else{15}))
    if ($Monitor) {
      $sample=[McpMonitor]::State()
      $script:samples++
      if($checkMove -and $sample.StartsWith("$dest;")) { $overlap=$true }
      if ($sample -ne $start) { $same=$false }
    }
    if ($timer.Elapsed.TotalSeconds -gt 130) {throw 'MCP response timeout'}
  } until($complete)
  $script:awaiting=$false
  if ($Monitor) {
    if ($PointerOnly) {Write-Host "During request / unchanged=$same, samples=$script:samples, duration=$($timer.ElapsedMilliseconds)ms"; $afterChange=0 }
    $n=if($PointerOnly){200}else{12}
    for ($k=0;$k -lt $n;$k++) {
      if($PointerOnly){[Threading.Thread]::Sleep(3)}else{Start-Sleep -Milliseconds 12}
      $sample=[McpMonitor]::State()
      if($PointerOnly -and $sample -ne $start) {$afterChange++}
      $script:samples++
      if($checkMove -and $sample.StartsWith("$dest;")) { $overlap=$true }
      if ($sample -ne $start) { $same=$false }
    }
    $script:quiet++
    if ($PointerOnly) {Write-Host "After request / changed samples=$afterChange of $n"}
    if($checkMove) {
      Assert-Check (!$overlap) 'Same target observed on parent. Cannot establish pointer independence.'
      $script:distinct++
    }
    if ($same) { $script:parentSame++ }
    $fields=$start.Split(';');$after=$sample.Split(';')
    if(!$same){Write-Host "Before PID $fgBefore; after PID $([McpMonitor]::ForegroundPid()); test PID $($w.pid)"}
    Write-Host "Unchanged / cursor=$($fields[0] -eq $after[0]) focus=$($fields[1] -eq $after[1]) inputTick=$($fields[2] -eq $after[2]); all samples=$same"
  }
  $reply=$pending.Result | ConvertFrom-Json
  Assert-Check ($null -ne $reply -and $reply.id -eq $script:seq) 'Invalid response ID or unexpected EOF'
  return $reply
}
function Invoke-Tool([string]$name,$params=@{},[switch]$Monitor,[switch]$ExpectFailure) {
  $reply=Invoke-Request 'tools/call' @{name=$name;arguments=$params} -Monitor:$Monitor
  if ($ExpectFailure) {
    Assert-Check ($null -ne $reply.error -or $reply.result.isError) "Expected rejection of $name"
    return
  }
  if ($reply.error) {throw "$name / $($reply.error.message)"}
  if ($reply.result.isError) {throw "$name / $($reply.result.content[0].text)"}
  if($name -eq 'desktop_tree'){Assert-Check ($reply.result.content.Count -eq 1 -and $reply.result.content[0].type -eq 'text') 'Tree must contain text only'}
  if ($name -eq 'desktop_observe') {
    $img=$reply.result.content[1]
    Assert-Check ($img.type -eq 'image' -and $img.data.Length -gt 300) 'Missing image response'
    $bytes=[Convert]::FromBase64String($img.data)
    Assert-Check (($bytes[0] -eq 137 -and $bytes[1] -eq 80) -or ($bytes[0] -eq 255 -and $bytes[1] -eq 216)) 'Invalid image header'
    $script:digest=[Convert]::ToBase64String([Security.Cryptography.SHA256]::Create().ComputeHash($bytes))
    $script:frameBytes=$bytes
  }
  return ($reply.result.content[0].text | ConvertFrom-Json)
}
function Get-Observation([int]$delay=200) {
  for($i=0;$i -lt 4;$i++) {
    try { return Invoke-Tool 'desktop_observe' @{waitMs=$delay} }
    catch { if($_.Exception.Message -notmatch 'Window changed during screenshot' -or $i -eq 3) {throw} }
  }
}
function Assert-TestFocus($obs) {
  Assert-Check ($obs.sessionId -eq $script:sidToClose -and @($obs.windows | Where-Object { $_.pid -eq $app.startedPid -and $_.id -eq $obs.foreground -and $_.title -like 'LocalRDP | TestPad*' }).Count -eq 1) 'TestPad is not foreground. Refusing input.'
}
function Assert-PadPixels {
  Add-Type -AssemblyName System.Drawing
  $ms=[IO.MemoryStream]::new($script:frameBytes)
  $bmp=[Drawing.Bitmap]::new($ms)
  try {
    $matchesTeal=0
    foreach($dx in -48,-24,0,24,48,67,80) {
      foreach($dy in -15,-8,7,18) {
        $px=$bmp.GetPixel(($bx+$dx),($by+$dy))
        if ($px.R -lt 25 -and [Math]::Abs($px.G-109) -lt 15 -and [Math]::Abs($px.B-104) -lt 15) { $matchesTeal++ }
      }
    }
    $editPixel=$bmp.GetPixel($tx,$ty)
    Assert-Check ($matchesTeal -ge 13 -and $editPixel.R -gt 225 -and $editPixel.G -gt 225 -and $editPixel.B -gt 225) 'TestPad pixels not visible. No click sent.'
  } finally { $bmp.Dispose(); $ms.Dispose() }
}
try {
  $hello=Invoke-Request initialize @{protocolVersion='2025-06-18';capabilities=@{};clientInfo=@{name='isolation-test';version='1'}}
  Assert-Check ($hello.result.protocolVersion -eq '2025-06-18') 'Failed protocol negotiation'
  Invoke-Request notifications/initialized @{} -Notify
  $list=Invoke-Request tools/list @{}
  Assert-Check ($list.result.tools.Count -eq 18) 'Unexpected tool list'
  $s=Invoke-Tool desktop_status
  Write-Host "Handshake OK, 18 tools. Enabled=$($s.enabled) parent=$($s.parentSessionId) existingChild=$($s.childSessionId)"
  if(!$s.connected) {
    Invoke-Tool desktop_start @{} -ExpectFailure
    Invoke-Tool desktop_observe @{} -ExpectFailure
    Invoke-Tool desktop_launch @{app='testpad'} -ExpectFailure
  }
  Invoke-Tool desktop_pointer @{frame='bad';action='drag';x=2;y=3} -ExpectFailure
  Invoke-Tool desktop_pointer @{frame='bad';action='click';x=-1;y=3} -ExpectFailure
  Invoke-Tool desktop_key @{frame='bad';keys='Enter';extra=2} -ExpectFailure
  Invoke-Tool desktop_unknown @{} -ExpectFailure
  Invoke-Tool window_observe @{} -ExpectFailure
  Invoke-Tool window_open @{app='unknown-app-id'} -ExpectFailure
  Invoke-Tool window_action @{frame='bad';element=1;action='set_value'} -ExpectFailure
  Write-Host 'Protocol, schema and fail-closed checks passed.'
  Invoke-Tool desktop_tree @{limit=201} -ExpectFailure
  Invoke-Tool desktop_acquire @{ttlSeconds=5} -ExpectFailure
  Invoke-Tool desktop_launch @{app='notepad';autoCloseTest=$true} -ExpectFailure
  if($Tree){
    Assert-Check ($s.connected -and $s.owned -and $s.inputReady -and $s.canControl) 'Child not available for test'
    $lease=Invoke-Tool desktop_acquire @{ttlSeconds=45}
    Assert-Check $lease.granted 'Busy. No test started'
    try{
      $pad=Invoke-Tool desktop_launch @{app='testpad';autoCloseTest=$true}
      $snapshot=Invoke-Tool desktop_tree @{waitMs=950;limit=100}
      Assert-Check ($snapshot.frame -and $snapshot.sessionId -eq $s.childSessionId) 'Missing child tree frame'
      $target=@($snapshot.windows | Where-Object {$_.pid -eq $pad.startedPid -and $_.title -like 'LocalRDP | TestPad | ready*'})
      Assert-Check ($target.Count -eq 1) 'TestPad missing. No action sent.'
      if($target[0].id -ne $snapshot.foreground){
        $snapshot=Invoke-Tool desktop_tree @{window=$target[0].id;waitMs=250;limit=100}
      }
      Assert-Check (@($snapshot.windows | Where-Object {$_.pid -eq $pad.startedPid -and $_.id -eq $snapshot.inspected}).Count -eq 1) 'Wrong test window'
      Assert-Check ($snapshot.focusOnly -eq ($snapshot.foreground -ne $snapshot.inspected)) 'Incorrect background frame guard'
      Write-Host "TestPad verified. Foreground=$(!$snapshot.focusOnly)"
      $roles=@($snapshot.tree.nodes | ForEach-Object {$_.role})
      Write-Host "Tree nodes $($roles.Count), found edit=$($roles -contains 'Edit'), button=$($roles -contains 'Button')"
      Assert-Check (($roles -contains 'Edit') -and ($roles -contains 'Button')) 'Missing controls'
      Assert-Check (@($snapshot.tree.nodes | Where-Object {$_.name -eq 'Verify input' -and $_.bounds.width -gt 0}).Count -eq 1) 'Missing button name or bounds'
      $other=Invoke-Tool desktop_launch @{app='testpad';autoCloseTest=$true}
      $active=Invoke-Tool desktop_tree @{waitMs=800;limit=1}
      $bg=$active.windows | Where-Object {($_.pid -eq $other.startedPid -or $_.pid -eq $pad.startedPid) -and $_.id -ne $active.foreground -and $_.title -like 'LocalRDP | TestPad | ready*'} | Select-Object -First 1
      Assert-Check ($null -ne $bg) 'No background TestPad'
      $second=Invoke-Tool desktop_tree @{window=$bg.id;limit=100}
      Assert-Check ($second.focusOnly -and $second.foreground -eq $active.foreground -and $second.inspected -eq $bg.id) 'Focus changed'
      Assert-Check (@($second.tree.nodes|Where-Object {$_.name -eq 'Test input'}).Count -eq 1) 'Missing background input'
      Write-Host 'PASS background tree by window ID. Focus unchanged. No mouse or keyboard actions. Blank test forms close after 15 seconds.'
    }finally{$null=Invoke-Tool desktop_release}
  }
  if($PointerOnly) {
    Assert-Check ($s.connected -and $s.inputReady -and $s.viewerOffScreen -and !$s.previewVisible -and $s.owned) 'Preview guard not satisfied. No move sent.'
    $obs=Get-Observation
    $targetX=[int]($obs.width*0.22)
    $targetY=[int]($obs.height*0.34)
    if([Math]::Abs($targetX-$obs.cursor.x) -lt 90){$targetX=[int]($obs.width*0.72)}
    $baseline=[McpMonitor]::State()
    $idleSamples=0
    for($tick=0;$tick -lt 460;$tick++){
      [Threading.Thread]::Sleep(75)
      $v=[McpMonitor]::State()
      if([McpMonitor]::NearCenter() -and $baseline -eq $v){$idleSamples++}else{$idleSamples=0}
      $baseline=$v
      if($idleSamples -ge 23){break}
    }
    Assert-Check ($idleSamples -ge 23) 'Idle pointer near display center not observed. Nothing sent.'
    Write-Host "Before request / stable near center for $idleSamples samples."
    $obs=Get-Observation 0
    Assert-Check ($baseline -eq [McpMonitor]::State() -and $obs.sessionId -eq $s.childSessionId) 'Baseline changed. Nothing sent.'
    Write-Host "One child move, no clicks or keys. Session $($obs.sessionId), start=($($obs.cursor.x),$($obs.cursor.y)), target=($targetX,$targetY)"
    $m=Invoke-Tool desktop_pointer @{frame=$obs.frame;action='move';x=$targetX;y=$targetY} -Monitor
    Assert-Check ($script:parentSame -eq 1) 'Parent activity detected. Test stopped after the single move.'
    Assert-Check ($m.sessionId -eq $s.childSessionId -and $m.cursor.x -eq $targetX -and $m.cursor.y -eq $targetY) 'Child position did not change as expected.'
    $after=Get-Observation 50
    Assert-Check ($after.cursor.x -eq $targetX -and $after.cursor.y -eq $targetY -and $baseline -eq [McpMonitor]::State()) 'Final state changed.'
    Write-Host "Child pointer verified independently. Parent stable across $($script:samples) samples including input timestamp and foreground."
  }
  if($Window) {
    Assert-Check (!$s.brokerPid) 'Local visible tests require the tray to be stopped'
    $w=Invoke-Tool window_open @{app='testpad'}
    try {
      for($round=1;$round -le $Rounds;$round++) {
      $o=Invoke-Tool window_observe @{waitMs=250}
      Assert-Check ($w.pid -eq $o.pid) 'Window binding changed'
      $edit=$o.elements | Where-Object {$_.automationId -eq 'testText' -or $_.name -eq 'Test input'} | Select-Object -First 1
      if(!$edit) { Write-Host ($o.elements | ConvertTo-Json -Depth 4 -Compress) }
      Assert-Check ($edit.actions -contains 'set_value') 'Editable control not found'
      $sampleText="MCP-$([char]0x4E2D)$([char]0x6587)-$(41+$round)"
      Assert-Check ($edit.directAction -eq 'set_value') 'Expected direct edit control'
      $sent=Invoke-Tool window_action @{frame=$o.frame;element=$edit.element;action='set_value';text=$sampleText} -Monitor
      Write-Host "Set value via $($sent.mode)"
      Invoke-Tool window_action @{frame=$o.frame;element=$edit.element;action='set_value';text='stale'} -ExpectFailure
      $o=Invoke-Tool window_observe @{waitMs=180}
      $button=$o.elements | Where-Object {$_.automationId -eq 'testButton' -or $_.name -eq 'Verify input'} | Select-Object -First 1
      Assert-Check ($button.actions -contains 'invoke') 'Button not found'
      Assert-Check ($button.directAction -eq 'invoke') 'Expected direct button control'
      $sent=Invoke-Tool window_action @{frame=$o.frame;element=$button.element;action='invoke'} -Monitor
      Write-Host "Invoke via $($sent.mode)"
      $o=Invoke-Tool window_observe @{waitMs=400}
      Assert-Check ($o.elements[0].name -ceq "LocalRDP | TestPad | $round | $sampleText") 'Incorrect text or click count'
      Write-Host "Window result: $($o.elements[0].name)"
      }
      Write-Host "Parent checks unchanged for $($script:parentSame)/$($script:quiet) calls, $($script:samples) samples."
      Assert-Check ($script:parentSame -eq $script:quiet) 'Parent input or focus changed during observation.'
    } finally {
      $null=Invoke-Tool window_release @{closeTestPad=$true}
    }
    Invoke-Tool window_observe @{} -ExpectFailure
  }
  if($Live) {
    Assert-Check ($s.connected -and $s.owned -and $s.inputReady -and $s.viewerOffScreen -and !$s.paused -and !$s.previewVisible) 'Requires a signed-in, parked, unpaused LocalRdpDesk. No new login initiated.'
    $s=Invoke-Tool desktop_start
    Assert-Check ($s.connected -and $s.owned -and ($s.childSessionId -ne $s.parentSessionId) -and $s.childSessionId -gt 0) 'Child handshake failed'
    $script:sidToClose=$s.childSessionId
    Write-Host "Connected: parent=$($s.parentSessionId), child=$($s.childSessionId), preview=$($s.previewVisible)"
    Invoke-Tool desktop_stop @{sessionId=$s.parentSessionId;confirm=$true} -ExpectFailure
    Invoke-Tool desktop_stop @{sessionId=$s.childSessionId;confirm=$false} -ExpectFailure
    Invoke-Tool desktop_launch @{app='not-a-listed-app'} -ExpectFailure
    $app=Invoke-Tool desktop_launch @{app='testpad'}
    for($i=0;$i -lt 10;$i++) {
      $obs=Get-Observation 550
      $w=$obs.windows | Where-Object {$_.pid -eq $app.startedPid -and $_.title -like 'LocalRDP | TestPad | ready*'} | Select-Object -First 1
      if ($w) {break}
    }
    Assert-Check ($null -ne $w) 'TestPad not found in child'
    Assert-Check ($w.title -match 'ready (\d+),(\d+) (\d+),(\d+)') 'No test control coordinates'
    $tx=[int]$Matches[1];$ty=[int]$Matches[2];$bx=[int]$Matches[3];$by=[int]$Matches[4]
    # A background process may not be allowed to force a foreground change.
    # Confirm the test app and the known control colors before the first physical click.
    if($obs.foreground -ne $w.id) {
      Assert-PadPixels
      $null=Invoke-Tool desktop_pointer @{frame=$obs.frame;action='click';x=$tx;y=$ty} -Monitor
      $obs=Get-Observation
      Assert-TestFocus $obs
    }
    $null=Invoke-Tool desktop_focus @{frame=$obs.frame;window=$w.id}
    $obs=Get-Observation
    Assert-TestFocus $obs
    Write-Host "TestPad ready, screenshot $($obs.width)x$($obs.height), verified foreground."
    if($Concurrent) {
      foreach($dx in 23,99,178,251,313) {
        $destX=$tx+$dx
        $moved=Invoke-Tool desktop_pointer @{frame=$obs.frame;action='move';x=$destX;y=$ty} -Monitor
        Assert-Check ($moved.cursor.x -eq $destX -and $moved.cursor.y -eq $ty -and $moved.sessionId -eq $script:sidToClose) 'Incorrect child movement'
        $obs=Get-Observation 100
        Assert-TestFocus $obs
        Assert-Check ($obs.cursor.x -eq $destX -and $obs.cursor.y -eq $ty) 'Child cursor moved unexpectedly'
      }
    }
    Invoke-Tool desktop_pointer @{frame=$obs.frame;action='click';x=8000;y=8000} -ExpectFailure
    $obs=Get-Observation
    Assert-TestFocus $obs
    $null=Invoke-Tool desktop_pointer @{frame=$obs.frame;action='click';x=$tx;y=$ty} -Monitor
    Invoke-Tool desktop_key @{frame=$obs.frame;keys='Enter'} -ExpectFailure
    $obs=Get-Observation
    Assert-TestFocus $obs
    $null=Invoke-Tool desktop_type @{frame=$obs.frame;text='replace-me'} -Monitor
    $obs=Get-Observation
    Assert-TestFocus $obs
    $null=Invoke-Tool desktop_key @{frame=$obs.frame;keys='Ctrl+A'} -Monitor
    $hiddenStatus=Invoke-Tool desktop_view @{visible=$false}
    Assert-Check (!$hiddenStatus.previewVisible) 'Preview was not hidden'
    $obs=Get-Observation 350
    Assert-TestFocus $obs
    $first=$script:digest
    $testText="MCP-$([char]0x4E2D)$([char]0x6587)-42"
    $null=Invoke-Tool desktop_type @{frame=$obs.frame;text=$testText} -Monitor
    $obs=Get-Observation
    Assert-TestFocus $obs
    $click=Invoke-Tool desktop_pointer @{frame=$obs.frame;action='click';x=$bx;y=$by} -Monitor
    Assert-Check ([Math]::Abs($click.cursor.x-$bx) -le 1 -and [Math]::Abs($click.cursor.y-$by) -le 1) 'Wrong child cursor'
    $obs=Get-Observation 450
    Assert-TestFocus $obs
    $title=($obs.windows | Where-Object {$_.pid -eq $app.startedPid -and $_.id -eq $obs.foreground}).title
    Assert-Check ($title -ceq "LocalRDP | TestPad | 1 | $testText") 'TestPad did not receive the expected click and Unicode text'
    Assert-Check ($script:digest -ne $first) 'Frozen screenshot after hidden input'
    Write-Host "Hidden preview passed: $title. Screen content changed."
    $null=Invoke-Tool desktop_key @{frame=$obs.frame;keys='Alt+F4'}
    $final=Get-Observation 500
    Assert-Check (@($final.windows | Where-Object {$_.pid -eq $app.startedPid}).Count -eq 0) 'Check TestPad closure.'
    $state=Invoke-Tool desktop_status
    Assert-Check ($state.connected -and $state.childSessionId -eq $script:sidToClose -and !$state.previewVisible) 'Persistent child lost'
    Write-Host "Only TestPad closed. Child $($state.childSessionId) remains connected with preview hidden."
    Write-Host "Parent checks unchanged for $($script:parentSame)/$($script:quiet) input calls ($($script:samples) samples)."
    if($Concurrent) {
      Assert-Check ($script:distinct -ge 7) 'Not enough independent pointer observations.'
      Write-Host "Functional test only: $($script:distinct) child pointer actions. Raw coordinates do not detect offset pointer updates. Use the separate -PointerOnly test for an idle comparison."
    } else {
      Assert-Check ($script:parentSame -eq $script:quiet) 'Concurrent physical parent activity during test. Repeat with the mouse and keyboard idle for an unambiguous sample.'
    }
  }
} finally {
  # Never close the persistent child or try to log in from a test client.
    $writer.Close()
    $p.StandardInput.Close()
    $null=$p.WaitForExit(3500)
    $p.Dispose()
}
Write-Host 'PASS'
