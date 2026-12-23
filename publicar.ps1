<#
  publicar.ps1 - gera uma versao, assina e publica no GitHub.

    .\publicar.ps1 -Versao 1.1 -Ensaio     faz tudo menos publicar (deixa os arquivos em saida\)
    .\publicar.ps1 -Versao 1.1             publica de verdade

  As novidades vem do CHANGELOG.md (os itens embaixo de "## 1.1").
#>
param([Parameter(Mandatory = $true)][string]$Versao, [switch]$Ensaio)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$raiz = $PSScriptRoot
$saida = Join-Path $raiz 'saida'
if ($Versao -notmatch '^\d{1,4}\.\d{1,4}(\.\d{1,4})?$') { throw 'Versao no formato 1.1' }

# ---- confere tudo antes de gerar ----
$fonte = [IO.File]::ReadAllText((Join-Path $raiz 'src\Motor\Versao.cs'))
$noCodigo = [regex]::Match($fonte, 'Texto = "([^"]*)"').Groups[1].Value
$repo = [regex]::Match($fonte, 'Repositorio = "([^"]*)"').Groups[1].Value
$publica = [regex]::Match($fonte, 'ChavePublica = "([^"]*)"').Groups[1].Value
if ($noCodigo -ne $Versao) { throw "O Versao.cs diz $noCodigo, e voce pediu $Versao" }
if (-not $publica) { throw 'Falta a chave: rode .\chave.ps1 -Criar' }
if (-not $repo -and -not $Ensaio) { throw 'Falta o Repositorio no Versao.cs' }
$arqChave = Join-Path $env:USERPROFILE '.sato_fps\atualizacao.chave'
if (-not (Test-Path $arqChave)) { throw 'A chave privada nao esta neste PC: rode .\chave.ps1 -Restaura' }

$novidades = @(); $dentro = $false
foreach ($l in [IO.File]::ReadAllLines((Join-Path $raiz 'CHANGELOG.md'))) {
    if ($l -match '^## +(\S+)') { $dentro = $Matches[1] -eq $Versao; continue }
    if ($dentro -and $l -match '^- +(.+)$') { $novidades += ($Matches[1] -replace '\*\*', '') }
}
if ($novidades.Count -eq 0) { throw "O CHANGELOG.md nao tem itens em '## $Versao'" }

$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = Join-Path $env:ProgramFiles 'GitHub CLI\gh.exe' }
if (-not $Ensaio) {
    if (git -C $raiz status --porcelain) { throw 'Tem mudanca sem commit' }
    & $gh auth status --hostname github.com *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Entre no GitHub primeiro: gh auth login' }
    git -C $raiz fetch --quiet origin
    if ((git -C $raiz rev-parse HEAD) -ne (git -C $raiz rev-parse '@{u}')) { throw 'Mande os commits para o GitHub antes (git push)' }
}

# ---- compila, testa e assina ----
& (Join-Path $raiz 'compilar.ps1') -Testes
$exe = Join-Path $saida 'Sato_fps.exe'
$dados = [ordered]@{
    Versao = $Versao
    Data = (Get-Date).ToString('yyyy-MM-dd')
    Tamanho = (Get-Item $exe).Length
    Sha256 = (Get-FileHash $exe -Algorithm SHA256).Hash
    Novidades = $novidades
}
$bytes = [Text.Encoding]::UTF8.GetBytes(($dados | ConvertTo-Json -Depth 4))
$xml = [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($arqChave), $null, 'CurrentUser'))
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider
$rsa.PersistKeyInCsp = $false
$rsa.FromXmlString($xml); $xml = $null
$sha = [Security.Cryptography.HashAlgorithmName]::SHA256
$pkcs = [Security.Cryptography.RSASignaturePadding]::Pkcs1
$ass = $rsa.SignData($bytes, $sha, $pkcs)
$rsa.Dispose()

# a assinatura tem que valer com a chave publica que esta dentro do app
$conf = New-Object Security.Cryptography.RSACryptoServiceProvider
$conf.PersistKeyInCsp = $false
$conf.FromXmlString($publica)
if (-not $conf.VerifyData($bytes, $ass, $sha, $pkcs)) { throw 'A chave deste PC nao e a do Versao.cs: ninguem conseguiria atualizar' }
$conf.Dispose()
$lista = Join-Path $saida 'atualizacao.json'
$env2 = [ordered]@{ Dados = [Convert]::ToBase64String($bytes); Assinatura = [Convert]::ToBase64String($ass) } | ConvertTo-Json
[IO.File]::WriteAllText($lista, $env2, (New-Object Text.UTF8Encoding($false)))
Write-Host "ok: $Versao assinada" -ForegroundColor Green
$novidades | ForEach-Object { Write-Host "  - $_" }
if ($Ensaio) { Write-Host 'Ensaio: nada foi publicado.' -ForegroundColor Yellow; return }

# ---- publica ----
$notas = Join-Path $saida 'notas.md'
[IO.File]::WriteAllText($notas, (($novidades | ForEach-Object { "- $_" }) -join "`n") + "`n`nBaixe o **Sato_fps.zip**. Quem tem a 1.1 ou mais nova atualiza pela tela In$([char]0xED)cio.`n", (New-Object Text.UTF8Encoding($false)))
& $gh release create "v$Versao" (Join-Path $saida 'Sato_fps.zip') $exe $lista --repo $repo --title "Sato_fps $Versao" --notes-file $notas --target (git -C $raiz rev-parse HEAD)
if ($LASTEXITCODE -ne 0) { throw 'O GitHub nao aceitou a release' }
Write-Host "ok: publicada em https://github.com/$repo/releases/tag/v$Versao" -ForegroundColor Green
