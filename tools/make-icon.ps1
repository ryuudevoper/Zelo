# Gera src/Zelo/Assets/zelo.ico (e docs/imagens/zelo.png, usado no README) a partir do desenho vetorial do logo (mesmo traço de Theme.xaml).
# Uso: powershell -ExecutionPolicy Bypass -File tools/make-icon.ps1
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$xaml = @'
<Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Width="64" Height="64">
  <Border CornerRadius="16" Background="#1F2024" BorderBrush="#3A3B42" BorderThickness="1.2"/>
  <Path Data="M20,21 L44,21 L20,43 L44,43" Stroke="#ECECEE" StrokeThickness="5"
        StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
  <Ellipse Width="7" Height="7" Fill="#8CA3C7" HorizontalAlignment="Left" VerticalAlignment="Top" Margin="46.5,39.5,0,0"/>
</Grid>
'@

$out = Join-Path $PSScriptRoot '..\src\Zelo\Assets\zelo.ico'
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) {
    $el = [Windows.Markup.XamlReader]::Parse($xaml)
    $box = New-Object Windows.Controls.Viewbox
    $box.Child = $el; $box.Width = $s; $box.Height = $s
    $box.Measure((New-Object Windows.Size $s, $s)); $box.Arrange((New-Object Windows.Rect 0, 0, $s, $s)); $box.UpdateLayout()
    $rtb = New-Object Windows.Media.Imaging.RenderTargetBitmap $s, $s, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($box)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $ms = New-Object IO.MemoryStream; $enc.Save($ms); , $ms.ToArray()
}

# Arquivo .ico com as imagens em PNG (aceito desde o Windows Vista)
$fs = [IO.File]::Create((Resolve-Path (Split-Path $out)).Path + '\zelo.ico')
$bw = New-Object IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset); $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
$png = Join-Path $PSScriptRoot '..\docs\imagens\zelo.png'
New-Item -ItemType Directory (Split-Path $png) -Force | Out-Null
[IO.File]::WriteAllBytes((Join-Path (Resolve-Path (Split-Path $png)).Path 'zelo.png'), $pngs[-1])
"Ícone gerado: $out e $png"
