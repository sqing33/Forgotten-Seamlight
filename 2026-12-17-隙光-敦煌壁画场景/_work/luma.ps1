param([string[]]$Paths)
Add-Type -AssemblyName System.Drawing
foreach ($p in $Paths) {
  $bmp = [System.Drawing.Bitmap]::FromFile($p)
  $rect = New-Object System.Drawing.Rectangle(0, 0, $bmp.Width, $bmp.Height)
  $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, $bmp.PixelFormat)
  $bytes = New-Object byte[] ($data.Stride * $bmp.Height)
  [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
  $bmp.UnlockBits($data)
  $sum = 0.0; $n = 0; $bright = 0
  for ($i = 0; $i -lt $bytes.Length; $i += 8) {
    $b = $bytes[$i]; $g = $bytes[$i + 1]; $r = $bytes[$i + 2]
    $l = 0.299 * $r + 0.587 * $g + 0.114 * $b
    $sum += $l; $n++
    if ($l -gt 128) { $bright++ }
  }
  $topRows = [math]::Max(1, [int]($bmp.Height / 20))
  $tsum = 0.0; $tn = 0
  for ($y = 0; $y -lt $topRows; $y++) {
    for ($x = 0; $x -lt $bmp.Width; $x += 2) {
      $off = $y * $data.Stride + $x * 4
      $b = $bytes[$off]; $g = $bytes[$off + 1]; $r = $bytes[$off + 2]
      $tsum += 0.299 * $r + 0.587 * $g + 0.114 * $b; $tn++
    }
  }
  [pscustomobject]@{
    file      = [System.IO.Path]::GetFileName($p)
    mean      = [math]::Round($sum / $n, 1)
    topMean   = [math]::Round($tsum / $tn, 1)
    brightPct = [math]::Round(100.0 * $bright / $n, 1)
  }
  $bmp.Dispose()
}
