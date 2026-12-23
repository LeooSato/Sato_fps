<#
  compilar.ps1 - gera o Sato_fps com o compilador que ja vem no Windows (.NET Framework 4.8).
  Nao precisa instalar SDK nem Visual Studio.

    .\compilar.ps1            -> saida\Sato_fps.exe, saida\testes.exe e saida\Sato_fps.zip
    .\compilar.ps1 -Testes    -> compila e roda os testes
#>
param([switch]$Testes, [string]$Pasta)     # -Pasta: outra pasta de saida (quando o app esta aberto e trava o .exe)
$ErrorActionPreference = 'Stop'
$raiz = $PSScriptRoot
$fw = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$saida = if ($Pasta) { $Pasta } else { Join-Path $raiz 'saida' }
New-Item -ItemType Directory -Force $saida | Out-Null

$refs = @('System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.Management.dll', 'System.ServiceProcess.dll',
          'System.Web.Extensions.dll', 'System.Xaml.dll', 'System.Drawing.dll', 'System.IO.Compression.dll',
          'System.IO.Compression.FileSystem.dll', "$wpf\WindowsBase.dll", "$wpf\PresentationCore.dll",
          "$wpf\PresentationFramework.dll", "$wpf\UIAutomationTypes.dll", "$wpf\UIAutomationProvider.dll", "$wpf\PresentationFramework.Aero2.dll") | ForEach-Object { "/r:$_" }
$comum = @('/nologo', '/platform:x64', '/codepage:65001', '/optimize+', '/warn:4', '/nowarn:1607')
$motor = @(Get-ChildItem (Join-Path $raiz 'src') -Recurse -Filter *.cs | ForEach-Object FullName)

# O app e os testes compilam ao mesmo tempo: Comeca liga o compilador, Espera mostra o resultado
function Comeca($nome, [string[]]$argumentos) {
    $psi = New-Object Diagnostics.ProcessStartInfo $csc
    $psi.Arguments = ($argumentos | ForEach-Object { if ($_ -match ' ') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; $psi.RedirectStandardOutput = $true
    $p = [Diagnostics.Process]::Start($psi)
    return @{ Nome = $nome; Processo = $p; Texto = $p.StandardOutput.ReadToEndAsync() }
}
function Espera($c) {
    $nome = $c.Nome
    $texto = $c.Texto.Result
    $c.Processo.WaitForExit()
    $avisos = ($texto -split "`r?`n") | Where-Object { $_ -match 'warning CS' }
    $erros = ($texto -split "`r?`n") | Where-Object { $_ -match 'error CS' }
    $avisos | ForEach-Object { Write-Host $_ -ForegroundColor DarkYellow }
    if ($c.Processo.ExitCode -ne 0 -or $erros) {
        $erros | ForEach-Object { Write-Host $_ -ForegroundColor Red }
        throw "$nome nao compilou"
    }
    Write-Host "ok: $nome" -ForegroundColor Green
}

# ---- testes (sem a parte visual) ----
$testesExe = Comeca 'testes.exe' ($comum + $refs + @('/target:exe', "/out:$saida\testes.exe", '/main:Sato_fps.Testes') + $motor + @(Get-ChildItem (Join-Path $raiz 'testes') -Filter *.cs | ForEach-Object FullName))

# ---- app ----
$pastaUi = Join-Path $raiz 'ui'
$ui = @(Get-ChildItem $pastaUi -Recurse -Filter *.cs | ForEach-Object FullName)
$xaml = @(Get-ChildItem $pastaUi -Recurse -Filter *.xaml | ForEach-Object { "/resource:$($_.FullName),Sato_fps.ui.$($_.Name)" })

# icone: feito a partir de icone.png (o "S" roxo) e salvo como .ico com imagens PNG, mais o logo da janela
$ico = Join-Path $saida 'icone.ico'
$logo = Join-Path $saida 'logo.png'
$png = Join-Path $raiz 'icone.png'
$feitos = @($png, (Join-Path $raiz 'icone.ps1')) | ForEach-Object { (Get-Item $_).LastWriteTime } | Sort-Object | Select-Object -Last 1
if (-not (Test-Path $ico) -or -not (Test-Path $logo) -or (Get-Item $ico).LastWriteTime -lt $feitos) { & (Join-Path $raiz 'icone.ps1') -Saida $ico -Logo $logo }
if (-not (Test-Path $ico)) { throw 'icone nao foi gerado' }

$appExe = Comeca 'Sato_fps.exe' ($comum + $refs + @('/target:winexe', "/out:$saida\Sato_fps.exe", '/main:Sato_fps.Programa',
    "/win32manifest:$raiz\app.manifest", "/win32icon:$ico", "/resource:$ico,Sato_fps.icone.ico", "/resource:$logo,Sato_fps.logo.png") + $xaml + $motor + $ui)

Espera $testesExe
Espera $appExe
if ($Testes) {
    & "$saida\testes.exe"
    if ($LASTEXITCODE -ne 0) { throw 'os testes falharam' }
}

# ---- pacote para os amigos ----
$zip = Join-Path $saida 'Sato_fps.zip'
Remove-Item $zip -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$arq = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($arq, "$saida\Sato_fps.exe", 'Sato_fps.exe')
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($arq, (Join-Path $raiz 'LEIA-ME.txt'), 'LEIA-ME.txt')
} finally { $arq.Dispose() }
Write-Host "ok: Sato_fps.zip ($([math]::Round((Get-Item $zip).Length / 1KB)) KB)" -ForegroundColor Green
