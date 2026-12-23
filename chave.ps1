<#
  chave.ps1 - a chave que assina as atualizacoes do Sato_fps.
  O app so aceita uma atualizacao assinada por ela. Quem perder a chave precisa pedir para
  todo mundo baixar a versao seguinte na mao. Ela NUNCA entra no repositorio.

    .\chave.ps1 -Criar          cria a chave (so se ainda nao existir) e grava a parte publica no Versao.cs
    .\chave.ps1 -Copia E:\      salva uma copia para guardar num pendrive
    .\chave.ps1 -Restaura E:\Sato_fps.chave     traz a chave de volta (PC novo ou formatado)

  Neste PC ela fica em %USERPROFILE%\.sato_fps\atualizacao.chave, cifrada pelo Windows para a sua conta.
  A copia do pendrive NAO e cifrada: guarde como guarda uma senha.
#>
param([switch]$Criar, [string]$Copia, [string]$Restaura)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$pasta = Join-Path $env:USERPROFILE '.sato_fps'
$arquivo = Join-Path $pasta 'atualizacao.chave'
$versao = Join-Path $PSScriptRoot 'src\Motor\Versao.cs'

function Grava-Chave([string]$xml) {
    New-Item -ItemType Directory -Force $pasta | Out-Null
    $b = [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($xml), $null, 'CurrentUser')
    [IO.File]::WriteAllBytes($arquivo, $b)
}
function Grava-Publica([string]$xml) {
    $rsa = New-Object Security.Cryptography.RSACryptoServiceProvider
    $rsa.PersistKeyInCsp = $false
    $rsa.FromXmlString($xml)
    $publica = $rsa.ToXmlString($false)
    $rsa.Dispose()
    $t = [IO.File]::ReadAllText($versao)
    $t = [regex]::Replace($t, 'ChavePublica = "[^"]*"', { 'ChavePublica = "' + $publica + '"' })
    [IO.File]::WriteAllText($versao, $t, (New-Object Text.UTF8Encoding($false)))
}

if ($Criar) {
    if (Test-Path $arquivo) { throw "Ja existe uma chave em $arquivo. Trocar de chave quebraria a atualizacao de quem ja tem o app." }
    $rsa = New-Object Security.Cryptography.RSACryptoServiceProvider 3072
    $rsa.PersistKeyInCsp = $false
    $xml = $rsa.ToXmlString($true)
    $rsa.Dispose()
    Grava-Chave $xml
    Grava-Publica $xml
    Write-Host "ok: chave criada em $arquivo" -ForegroundColor Green
    Write-Host 'Guarde uma copia num pendrive:  .\chave.ps1 -Copia E:\' -ForegroundColor Yellow
}
elseif ($Copia) {
    if (-not (Test-Path $arquivo)) { throw 'Nao ha chave neste PC. Use -Criar ou -Restaura.' }
    $xml = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($arquivo), $null, 'CurrentUser'))
    $destino = Join-Path $Copia 'Sato_fps.chave'
    [IO.File]::WriteAllText($destino, $xml)
    Write-Host "ok: copia em $destino. Nao mande para ninguem e nao coloque na nuvem." -ForegroundColor Green
}
elseif ($Restaura) {
    if (Test-Path $arquivo) { throw "Ja existe uma chave em $arquivo." }
    $xml = [IO.File]::ReadAllText($Restaura)
    if ($xml -notmatch '<D>') { throw 'Este arquivo nao e uma copia da chave.' }
    Grava-Chave $xml
    Grava-Publica $xml
    Write-Host "ok: chave restaurada" -ForegroundColor Green
}
else { Get-Help $PSCommandPath -Full | Out-String | Write-Host }
