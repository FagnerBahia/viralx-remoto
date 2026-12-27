# Gera o ViralXRemoto.exe (o arquivo que voce envia) ja apontando para o seu servidor.
# Uso: .\GERAR-APP.ps1 -Servidor https://remoto.seudominio.com
param([Parameter(Mandatory = $true)][ValidatePattern('^https?://[A-Za-z0-9.\-:]+/?$')][string]$Servidor)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$config = Join-Path $env:TEMP 'ViralXConfig.cs'
"static class Config { public const string Servidor = `"$($Servidor.TrimEnd('/'))`"; }" | Set-Content $config -Encoding utf8
$out = Join-Path $root 'cloudflare\public\baixar\ViralXRemoto.exe'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

& $csc /nologo /optimize+ /codepage:65001 /target:winexe "/out:$out" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.ServiceProcess.dll "$root\app\App.cs" "$root\app\Input.cs" "$root\app\Presence.cs" "$root\app\Service.cs" "$root\app\SystemAudio.cs" $config
if ($LASTEXITCODE -ne 0) { throw 'A compilacao falhou.' }
Write-Host "Pronto: $out"
