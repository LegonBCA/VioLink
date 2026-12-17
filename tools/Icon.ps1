$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
$sizes = @(16,24,32,48,64,128,256)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6+16*$sizes.Count
$frames = @()
foreach ($s in $sizes) {
    $bitmap=[Drawing.Bitmap]::new($s,$s)
    $g=[Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(($s/256.0),($s/256.0))
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(4,4,112,112,180,90); $path.AddArc(140,4,112,112,270,90)
    $path.AddArc(140,140,112,112,0,90); $path.AddArc(4,140,112,112,90,90); $path.CloseFigure()
    $paint=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,256,256),[Drawing.Color]::FromArgb(187,139,255),[Drawing.Color]::FromArgb(74,24,200),60)
    $g.FillPath($paint,$path)
    $pts=[Drawing.Point[]]@([Drawing.Point]::new(35,66),[Drawing.Point]::new(85,66),[Drawing.Point]::new(128,148),[Drawing.Point]::new(152,102),[Drawing.Point]::new(200,102),[Drawing.Point]::new(146,202),[Drawing.Point]::new(109,202))
    $g.FillPolygon([Drawing.Brushes]::White,$pts)
    $g.FillEllipse([Drawing.Brushes]::White,170,44,48,48)
    $png=[IO.MemoryStream]::new()
    $bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([byte]($s%256));$writer.Write([byte]($s%256));$writer.Write([uint16]0)
    $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([int]$png.Length);$writer.Write([int]$offset)
    $offset += $png.Length; $frames+=,$png.ToArray()
    $png.Dispose(); $paint.Dispose(); $path.Dispose(); $g.Dispose(); $bitmap.Dispose()
}
foreach($frame in $frames){$writer.Write([byte[]]$frame)}
[IO.File]::WriteAllBytes("$PSScriptRoot\..\assets\VioLink.ico",$stream.ToArray())
$writer.Dispose(); $stream.Dispose()
