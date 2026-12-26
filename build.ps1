param(
    [switch]$Run,
    [switch]$SkipIcon
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$outExe = Join-Path $root "QuotaWidget.exe"
$iconPath = Join-Path $srcDir "app.ico"

# 生成 iOS 风格渐变 squircle 应用图标（PNG 压缩 ICO）
if (-not $SkipIcon -and -not (Test-Path -LiteralPath $iconPath)) {
    Add-Type -AssemblyName System.Drawing
    $size = 256
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)
        $m = [int]($size * 0.05)
        $box = $size - $m * 2
        $rad = [int]($size * 0.23)
        $d = $rad * 2
        $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
        $gp.AddArc($m, $m, $d, $d, 180, 90)
        $gp.AddArc(($m + $box - $d), $m, $d, $d, 270, 90)
        $gp.AddArc(($m + $box - $d), ($m + $box - $d), $d, $d, 0, 90)
        $gp.AddArc($m, ($m + $box - $d), $d, $d, 90, 90)
        $gp.CloseFigure()
        $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Point($m, $m)), (New-Object System.Drawing.Point(($m + $box), ($m + $box))), ([System.Drawing.Color]::FromArgb(10, 132, 255)), ([System.Drawing.Color]::FromArgb(94, 92, 230)))
        $g.FillPath($lg, $gp)
        $lg.Dispose(); $gp.Dispose()

        $cx = $size * 0.5; $cy = $size * 0.45; $r = $size * 0.25
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, ($size * 0.052))
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawEllipse($pen, [float]($cx - $r), [float]($cy - $r), [float]($r * 2), [float]($r * 2))
        $g.DrawLine($pen, [float]$cx, [float]($cy - $r * 0.52), [float]$cx, [float]$cy)
        $g.DrawLine($pen, [float]$cx, [float]$cy, [float]($cx + $r * 0.46), [float]($cy + $r * 0.24))
        $pen.Dispose()

        $dotR = $size * 0.048
        $xs = @(($size * 0.31), ($size * 0.50), ($size * 0.69))
        $cols = @(([System.Drawing.Color]::FromArgb(64, 200, 255)), ([System.Drawing.Color]::FromArgb(191, 90, 242)), ([System.Drawing.Color]::FromArgb(255, 159, 10)))
        for ($i = 0; $i -lt 3; $i++) {
            $brush = New-Object System.Drawing.SolidBrush($cols[$i])
            $g.FillEllipse($brush, [float]($xs[$i] - $dotR), [float]($size * 0.80 - $dotR), [float]($dotR * 2), [float]($dotR * 2))
            $brush.Dispose()
        }
    } finally {
        $g.Dispose()
    }
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngBytes = $ms.ToArray()
    $ms.Dispose()
    $fs = [System.IO.File]::Open($iconPath, [System.IO.FileMode]::Create)
    try {
        $bw = New-Object System.IO.BinaryWriter($fs)
        $bw.Write([UInt16]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]1)
        $bw.Write([Byte]0)   # width 256
        $bw.Write([Byte]0)   # height 256
        $bw.Write([Byte]0)
        $bw.Write([Byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$pngBytes.Length)
        $bw.Write([UInt32]22)
        $bw.Write($pngBytes, 0, $pngBytes.Length)
        $bw.Flush()
        $bw.Dispose()
    } finally {
        $fs.Dispose()
    }
}

$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
$winBase = "C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll"

if (Test-Path -LiteralPath $outExe) {
    $proc = Get-Process -Name "QuotaWidget" -ErrorAction SilentlyContinue
    if ($proc) {
        $proc | Stop-Process -Force
        Start-Sleep -Milliseconds 400
    }
}

$refs = @(
    (Join-Path $fw "WPF\PresentationCore.dll"),
    (Join-Path $fw "WPF\PresentationFramework.dll"),
    $winBase,
    (Join-Path $fw "System.Xaml.dll"),
    (Join-Path $fw "System.Core.dll"),
    (Join-Path $fw "System.Xml.dll"),
    (Join-Path $fw "System.Runtime.Serialization.dll"),
    (Join-Path $fw "System.Drawing.dll"),
    (Join-Path $fw "System.Windows.Forms.dll")
)

$args = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/codepage:65001",
    "/out:$outExe",
    "/win32icon:$iconPath",
    "/resource:$srcDir\MainWindow.xaml,QuotaRefreshReminder.MainWindow.xaml"
) + ($refs | ForEach-Object { "/reference:$_" }) + @(
    "$srcDir\Models.cs",
    "$srcDir\CodexReader.cs",
    "$srcDir\ToggleSwitch.cs",
    "$srcDir\FrostedGlass.cs",
    "$srcDir\WidgetApp.cs"
)

& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Write-Output "Built: $outExe ($([Math]::Round((Get-Item -LiteralPath $outExe).Length / 1KB, 1)) KB)"

if ($Run) {
    Start-Process -FilePath $outExe
}
