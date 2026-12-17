param([string]$Path)
Add-Type -AssemblyName System.Drawing
$b = [System.Drawing.Bitmap]::FromFile($Path)
# 采样点与 evidence/luma-bitworks.txt 一一对应(bitworks 实拍布局):
$points = @(
  @{ n = 'wall-pillar'; x = 510;  y = 540 },
  @{ n = 'cover-teal';  x = 300;  y = 210 },
  @{ n = 'floor-open';  x = 900;  y = 760 },
  @{ n = 'gridline';    x = 960;  y = 140 },
  @{ n = 'entry-mat';   x = 150;  y = 540 },
  @{ n = 'exit-mat';    x = 1800; y = 540 }
)
foreach ($p in $points) {
  $c = $b.GetPixel($p.x, $p.y)
  $luma = [int](0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B)
  Write-Output ("{0,-12} ({1,4},{2,4})  rgb=({3,3},{4,3},{5,3})  luma={6,3}" -f $p.n, $p.x, $p.y, $c.R, $c.G, $c.B, $luma)
}
$b.Dispose()
