param([string]$Path)
Add-Type -AssemblyName System.Drawing
$b = [System.Drawing.Bitmap]::FromFile($Path)
# 采样点:地面/棋盘格/网格线/墙柱/掩体/门外背景(按 bitworks 实拍布局)
$points = @(
  @{ n = 'floor';   x = 100;  y = 300 },
  @{ n = 'tile';    x = 700;  y = 300 },
  @{ n = 'gridline';x = 960;  y = 300 },
  @{ n = 'wall';    x = 1400; y = 540 },
  @{ n = 'cover';   x = 460;  y = 560 },
  @{ n = 'outside'; x = 20;   y = 20 }
)
foreach ($p in $points) {
  $c = $b.GetPixel($p.x, $p.y)
  $luma = [int](0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B)
  Write-Output ("{0,-9} rgb=({1,3},{2,3},{3,3}) luma={4,3}" -f $p.n, $c.R, $c.G, $c.B, $luma)
}
$b.Dispose()
