Add-Type -AssemblyName System.Drawing

function New-PngBytes {
    param([int]$Size)
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1, [int]($Size * 0.06))
    $w = $Size - $pad * 2
    $r = [Math]::Max(3, [int]($Size * 0.22))

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $r * 2, $r * 2, 180, 90)
    $path.AddArc($pad + $w - $r * 2, $pad, $r * 2, $r * 2, 270, 90)
    $path.AddArc($pad + $w - $r * 2, $pad + $w - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc($pad, $pad + $w - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()

    $rect = New-Object System.Drawing.Rectangle($pad, $pad, $w, $w)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 99, 102, 241),
        [System.Drawing.Color]::FromArgb(255, 6, 182, 212),
        45
    )
    $g.FillPath($brush, $path)

    # Crisp "</>" glyph
    $penW = [Math]::Max(1.6, $Size * 0.085)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penW)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    $cy = $Size * 0.50
    # Left <
    $g.DrawLine($pen, [float]($Size * 0.34), [float]($Size * 0.34), [float]($Size * 0.20), [float]$cy)
    $g.DrawLine($pen, [float]($Size * 0.20), [float]$cy, [float]($Size * 0.34), [float]($Size * 0.66))
    # Right >
    $g.DrawLine($pen, [float]($Size * 0.66), [float]($Size * 0.34), [float]($Size * 0.80), [float]$cy)
    $g.DrawLine($pen, [float]($Size * 0.80), [float]$cy, [float]($Size * 0.66), [float]($Size * 0.66))
    # Slash /
    $g.DrawLine($pen, [float]($Size * 0.56), [float]($Size * 0.29), [float]($Size * 0.44), [float]($Size * 0.71))

    $pen.Dispose()
    $brush.Dispose()
    $path.Dispose()
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = @(16, 32, 48, 256)
$images = @()
foreach ($s in $sizes) {
    $images += ,(New-PngBytes -Size $s)
}

$outDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$icoPath = Join-Path $outDir "default.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICONDIR
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -eq 256) { [byte]0 } else { [byte]$s }
    $bytes = $images[$i]
    $bw.Write($dim)
    $bw.Write($dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}

for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write([byte[]]$images[$i])
}

$bw.Close()
$fs.Close()
Write-Host "Generated $icoPath ($((Get-Item $icoPath).Length) bytes)"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = Join-Path $outDir "Html2ExeStub.cs"
$manifest = Join-Path $outDir "app.manifest"
$outExe = Join-Path $outDir "stub.exe"
$libsDir = Join-Path $outDir "libs"
$coreRef = Join-Path $libsDir "Microsoft.Web.WebView2.Core.dll"
$wfRef = Join-Path $libsDir "Microsoft.Web.WebView2.WinForms.dll"
$coreRes = (Join-Path $libsDir "Microsoft.Web.WebView2.Core.dll.gz") + ",Microsoft.Web.WebView2.Core.dll.gz"
$wfRes = (Join-Path $libsDir "Microsoft.Web.WebView2.WinForms.dll.gz") + ",Microsoft.Web.WebView2.WinForms.dll.gz"
$loaderRes = (Join-Path $libsDir "WebView2Loader.dll.gz") + ",WebView2Loader.dll.gz"

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /langversion:5 `
  /r:$coreRef /r:$wfRef `
  /resource:$coreRes /resource:$wfRes /resource:$loaderRes `
  /win32icon:$icoPath /win32manifest:$manifest /out:$outExe $src
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
Write-Host "Built $outExe ($((Get-Item $outExe).Length) bytes)"
