# Rebuilds StayDocked.ico and logo.png. Keep the shapes in step with logo.svg.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$root = Split-Path $PSScriptRoot

function New-Logo([int]$size) {
    $color = { [Windows.Media.ColorConverter]::ConvertFromString($args[0]) }
    $background = [Windows.Media.LinearGradientBrush]::new((& $color '#6655DF'), (& $color '#38248F'), [Windows.Point]::new(0, 0), [Windows.Point]::new(1, 1))
    $visual = [Windows.Media.DrawingVisual]::new()
    $draw = $visual.RenderOpen()
    $draw.PushTransform([Windows.Media.ScaleTransform]::new($size / 64, $size / 64))
    $draw.DrawRoundedRectangle($background, $null, [Windows.Rect]::new(0, 0, 64, 64), 14, 14)
    $draw.DrawGeometry([Windows.Media.SolidColorBrush]::new((& $color '#8FE0FF')), $null, [Windows.Media.Geometry]::Parse('M15,12 h5 v40 h-5 a3,3 0 0 1 -3,-3 V15 a3,3 0 0 1 3,-3 z'))
    $draw.DrawGeometry([Windows.Media.Brushes]::White, $null, [Windows.Media.Geometry]::Parse('M24,12 h8 a20,20 0 0 1 0,40 h-8 z'))
    $draw.Close()
    $image = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $image.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($image))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    return , $stream.ToArray()
}

[IO.File]::WriteAllBytes("$PSScriptRoot\logo.png", (New-Logo 512))

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = foreach ($size in $sizes) { , (New-Logo $size) }
$file = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($file)
foreach ($value in 0, 1, $sizes.Count) { $writer.Write([uint16]$value) }
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = [byte]($sizes[$i] % 256)
    $writer.Write($edge); $writer.Write($edge)
    foreach ($value in 0, 1, 32) { $writer.Write([uint16]$value) }
    $writer.Write([uint32]$images[$i].Length)
    $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
[IO.File]::WriteAllBytes("$root\src\StayDocked\StayDocked.ico", $file.ToArray())
