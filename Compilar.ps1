<#
.SYNOPSIS
Compila o aplicativo Windows e verifica o executável antes de publicá-lo.
.PARAMETER Saida
Caminho do executável produzido.
#>
[CmdletBinding()]
param([string]$Saida = (Join-Path $PSScriptRoot 'DarkMacro.exe'),
      [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificado)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'O compilador C# do .NET Framework não foi encontrado no Windows.'
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Saida)
if ([IO.Path]::GetExtension($destination) -ne '.exe' -or
    !(Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($destination)) -PathType Container)) {
    throw 'Informe um arquivo .exe em uma pasta existente.'
}
$code = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Windows') -Filter '*.cs' -File | Sort-Object Name)
if ($code.Count -eq 0) { throw 'O código C# não foi encontrado.' }

$stage = Join-Path ([IO.Path]::GetTempPath()) ('PainelAtalhos-build-' + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $stage
$candidate = Join-Path $stage 'DarkMacro.exe'
$report = Join-Path $stage 'verificacao.log'
$icon = Join-Path $PSScriptRoot 'DarkMacro.ico'
$saveIcon = Join-Path $PSScriptRoot 'DarkSave.ico'
try {
    $entry = 'PainelAtalhos.Program'
    $options = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/warnaserror+', '/codepage:65001',
        '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll',
        '/reference:System.Security.dll', "/main:$entry",
        "/out:$candidate", "/win32icon:$icon", "/resource:$saveIcon,DarkSave.ico",
        "/resource:$PSScriptRoot\Windows\AlarmClock.wav,AlarmClock.wav",
        "/resource:$PSScriptRoot\Windows\LicencaPublica.xml,LicencaPublica.xml")
    & $compiler @options @($code.FullName)
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação. Código $LASTEXITCODE." }

    & {
        $check = Start-Process -FilePath $candidate -ArgumentList ('--verificar "{0}"' -f $report) -WindowStyle Hidden -Wait -PassThru
        $result = if (Test-Path -LiteralPath $report) { (Get-Content -LiteralPath $report -Raw).Trim() }
        if ($check.ExitCode -ne 0 -or $result -ne 'OK') { throw "Falha na verificação: $result" }
    }
    if ($Certificado) {
        $signature = Set-AuthenticodeSignature -FilePath $candidate -Certificate $Certificado -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
        if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) { throw "Falha ao assinar: $($signature.StatusMessage)" }
    }
    Copy-Item -LiteralPath $candidate -Destination $destination -Force
    Get-Item -LiteralPath $destination
} finally {
    foreach ($file in @($candidate, $report)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (!(Get-ChildItem -LiteralPath $stage -Force | Select-Object -First 1)) { Remove-Item -LiteralPath $stage }
}
