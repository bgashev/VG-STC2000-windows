# Рисует камеру для окна установщика и значок: src/camera.png, src/app.ico
Add-Type -AssemblyName System.Drawing
$src="$PSScriptRoot\..\src"; $k=4; $w=270*$k; $h=186*$k
function C($hex,$a=255){ [Drawing.Color]::FromArgb($a,[Drawing.ColorTranslator]::FromHtml($hex)) }
function Round($x,$y,$ww,$hh,$r){ $p=New-Object Drawing.Drawing2D.GraphicsPath; $d=2*$r
 $p.AddArc($x,$y,$d,$d,180,90);$p.AddArc($x+$ww-$d,$y,$d,$d,270,90);$p.AddArc($x+$ww-$d,$y+$hh-$d,$d,$d,0,90);$p.AddArc($x,$y+$hh-$d,$d,$d,90,90);$p.CloseFigure(); ,$p }
function Grad($y,$hh,$a,$b,$angle=90){ New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.RectangleF 0,($y-1),270,($hh+2)),$a,$b,([float]$angle) }
function Dot($x,$y,$r,$c){ $g.FillEllipse((New-Object Drawing.SolidBrush $c),[float]($x-$r),[float]($y-$r),[float](2*$r),[float](2*$r)) }
$c=New-Object Drawing.Bitmap $w,$h; $g=[Drawing.Graphics]::FromImage($c); $g.SmoothingMode='AntiAlias'; $g.PixelOffsetMode='HighQuality'; $g.ScaleTransform($k,$k)
# подставка
$g.FillPath((Grad 44 140 (C '#34363C') (C '#0E0F12')),(Round 18 44 234 140 10))
$g.FillPath((Grad 150 26 (C '#3A3C42') (C '#1C1D21')),(Round 26 150 218 26 6))
$g.DrawPath((New-Object Drawing.Pen (C '#FFFFFF' 34),0.8),(Round 18.6 44 232.8 139.4 9.5))
$g.FillRectangle((Grad 56 16 (C '#000000' 130) (C '#000000' 0)),18,57,234,14)
# корпус с решёткой микрофонов
$g.FillPath((Grad 4 54 (C '#E3E5E9') (C '#A6A9B1')),(Round 2 4 266 54 9))
$g.DrawPath((New-Object Drawing.Pen (C '#8D9098'),0.8),(Round 2.4 4.4 265.2 53.2 8.8))
for($y=11;$y -le 51;$y+=5){ for($x=10;$x -le 260;$x+=5){ if([math]::Abs($x-135) -gt 19){ Dot $x $y 1.05 (C '#62656D') } } }
# объектив
$g.FillPath((Grad 14 32 (C '#2B2D33') (C '#0B0C0E')),(Round 119 14.2 32 32 8))
Dot 135 30.2 11.5 (C '#3C3F47'); Dot 135 30.2 10 (C '#101115'); Dot 135 30.2 6.6 (C '#1D2A3F'); Dot 135 30.2 3.6 (C '#07080B'); Dot 132.2 27.2 1.7 (C '#FFFFFF' 215)
$g.Dispose(); $c.Save("$src\camera.png",[Drawing.Imaging.ImageFormat]::Png)
$sizes=16,24,32,48,64,256; $png=@()
foreach($n in $sizes){ $b=New-Object Drawing.Bitmap $n,$n; $g=[Drawing.Graphics]::FromImage($b); $g.InterpolationMode='HighQualityBicubic'; $g.PixelOffsetMode='HighQuality'
 $hh=$n*$h/$w; $g.DrawImage($c,[float]0,[float](($n-$hh)/2),[float]$n,[float]$hh); $m=New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $png+=,$m.ToArray() }
$o=New-Object IO.BinaryWriter ([IO.File]::Create("$src\app.ico")); $o.Write([uint16]0);$o.Write([uint16]1);$o.Write([uint16]$sizes.Count); $pos=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $s=$sizes[$i]%256; $o.Write([byte]$s);$o.Write([byte]$s);$o.Write([uint16]0);$o.Write([uint16]1);$o.Write([uint16]32);$o.Write([uint32]$png[$i].Length);$o.Write([uint32]$pos);$pos+=$png[$i].Length }
foreach($p in $png){$o.Write([byte[]]$p)}; $o.Close()
