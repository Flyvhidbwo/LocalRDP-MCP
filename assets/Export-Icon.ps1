#Requires -Version 7.0
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$src=[Drawing.Bitmap]::new((Join-Path $PSScriptRoot 'LocalRDP.png'))
$frames=[ordered]@{}
# ICO supports PNG-encoded frames. Downsample through intermediate sizes to
# avoid losing the diagonal edges and the gap between the two windows.
try{
 foreach ($size in 16,20,24,32,40,48,64,96,128,256) {
    $cur=$src
    $n=$size
    while($n*2 -lt $src.Width){$n*=2}
    while($n -ge $size) {
       $next=[Drawing.Bitmap]::new($n,$n,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
       $g=[Drawing.Graphics]::FromImage($next)
       $g.InterpolationMode='HighQualityBicubic'
       $g.PixelOffsetMode='HighQuality'
       $g.CompositingMode='SourceCopy'
       $g.DrawImage($cur,0,0,$n,$n)
       $g.Dispose()
       if($cur -ne $src){$cur.Dispose()}
       $cur=$next
       $n=[int]($n/2)
    }
    $ms=[IO.MemoryStream]::new()
    $cur.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $frames["$size"]=$ms.ToArray()
    $ms.Dispose()
    $cur.Dispose()
 }
}finally{$src.Dispose()}
$w=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'LocalRDP.ico')))
try{
 $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
 $offset=6+16*$frames.Count
 foreach ($key in $frames.Keys) {
   $w.Write([byte]([int]$key%256));$w.Write([byte]([int]$key%256))
   $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32)
   $w.Write([int]$frames[$key].Length);$w.Write([int]$offset)
   $offset+=$frames[$key].Length
 }
 foreach ($data in $frames.Values){ $w.Write([byte[]]$data) }
}finally{$w.Dispose()}
