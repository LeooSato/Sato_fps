<#
  icone.ps1 - gera o icone do Sato_fps a partir de icone.png (o "S" roxo) e salva como .ico
  com imagens PNG de 16 a 256 px. Usado pelo compilar.ps1.
    -Logo: tambem salva um PNG de 128 px para o logo dentro da janela
    -Previa: salva todos os tamanhos lado a lado, para conferir
#>
param([Parameter(Mandatory = $true)][string]$Saida, [string]$Logo, [string]$Previa)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$Ns = 'System.Windows.Media.Imaging'

$fonte = New-Object "$Ns.BitmapImage"
$fonte.BeginInit()
$fonte.UriSource = New-Object System.Uri (Join-Path $PSScriptRoot 'icone.png')
$fonte.CacheOption = 'OnLoad'
$fonte.EndInit()

# Reduz em etapas de no maximo metade (fica nitido mesmo em 16 px)
function Reduz([int]$t) {
    $img = [System.Windows.Media.Imaging.BitmapSource]$fonte
    while ($img.PixelWidth -gt $t) {
        $novo = [Math]::Max($t, [int][Math]::Ceiling($img.PixelWidth / 2.0))
        $dv = New-Object System.Windows.Media.DrawingVisual
        [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($dv, 'HighQuality')
        $dc = $dv.RenderOpen()
        $dc.DrawImage($img, (New-Object System.Windows.Rect 0, 0, $novo, $novo))
        $dc.Close()
        $rtb = New-Object "$Ns.RenderTargetBitmap" $novo, $novo, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
        $rtb.Render($dv)
        $img = $rtb
    }
    return $img
}

function Png($img) {
    $enc = New-Object "$Ns.PngBitmapEncoder"
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($img))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    return , $ms.ToArray()
}

$tamanhos = 16, 20, 24, 32, 40, 48, 64, 128, 256
$reduzidas = @($tamanhos | ForEach-Object { Reduz $_ })
$imagens = @($reduzidas | ForEach-Object { , (Png $_) })
if ($Logo) { [IO.File]::WriteAllBytes($Logo, $imagens[$tamanhos.IndexOf(128)]) }

if ($Previa) {
    $largura = ($tamanhos | Measure-Object -Sum).Sum + 16 * ($tamanhos.Count + 1)
    $dv = New-Object System.Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $dc.DrawRectangle((New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromRgb(0x30, 0x30, 0x38))), $null, (New-Object System.Windows.Rect 0, 0, $largura, 290))
    $x = 16
    for ($i = 0; $i -lt $tamanhos.Count; $i++) {
        $dc.DrawImage($reduzidas[$i], (New-Object System.Windows.Rect $x, 16, $tamanhos[$i], $tamanhos[$i])); $x += $tamanhos[$i] + 16
    }
    $dc.Close()
    $rtb = New-Object "$Ns.RenderTargetBitmap" ([int]$largura), 290, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    [IO.File]::WriteAllBytes($Previa, (Png $rtb))
}

$fs = [IO.File]::Create($Saida)
$bw = New-Object System.IO.BinaryWriter $fs
try {
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$tamanhos.Count)
    $deslocamento = 6 + 16 * $tamanhos.Count
    for ($i = 0; $i -lt $tamanhos.Count; $i++) {
        $t = $tamanhos[$i]
        $lado = if ($t -ge 256) { 0 } else { $t }
        $bw.Write([byte]$lado); $bw.Write([byte]$lado); $bw.Write([byte]0); $bw.Write([byte]0)
        $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]$imagens[$i].Length); $bw.Write([uint32]$deslocamento)
        $deslocamento += $imagens[$i].Length
    }
    foreach ($img in $imagens) { $bw.Write([byte[]]$img) }
} finally { $bw.Dispose() }
