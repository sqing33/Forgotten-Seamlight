param([string[]]$Paths)
Add-Type -AssemblyName System.Drawing
if ($Paths.Count -eq 1 -and $Paths[0].Contains(',')) { $Paths = $Paths[0] -split ',' }
foreach ($p in $Paths) {
  $bmp = [System.Drawing.Bitmap]::FromFile($p)
  $lum = New-Object 'System.Collections.Generic.List[double]'
  $step = [Math]::Max(1, [Math]::Floor($bmp.Width * $bmp.Height / 200000))
  $i = 0
  for ($y = 0; $y -lt $bmp.Height; $y += 1) {
    for ($x = 0; $x -lt $bmp.Width; $x += $step) {
      $c = $bmp.GetPixel($x, $y)
      $lum.Add(0.2126 * $c.R + 0.7152 * $c.G + 0.0722 * $c.B)
    }
  }
  $bmp.Dispose()
  $sorted = $lum | Sort-Object
  $dark = ($lum | Where-Object { $_ -lt 16 }).Count / $lum.Count * 100
  $p95 = $sorted[[Math]::Min($sorted.Count - 1, [Math]::Floor($sorted.Count * 0.95))]
  $p50 = $sorted[[Math]::Min($sorted.Count - 1, [Math]::Floor($sorted.Count * 0.5))]
  '{0}: dark<16={1:N1}%  p50={2:N1}  p95={3:N1}' -f (Split-Path $p -Leaf | Split-Path -Leaf), $dark, $p50, $p95
}
