<#
.SYNOPSIS
Publica o aplicativo Windows autocontido e verifica o executável antes de distribuí-lo.
.PARAMETER Saida
Caminho do executável produzido.
#>
[CmdletBinding()]
param([string]$Saida = (Join-Path $PSScriptRoot 'DarkMacro.exe'),
      [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificado,
      [switch]$SemCompressao)

$ErrorActionPreference = 'Stop'
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (!$dotnet) { throw 'O SDK do .NET 10 não foi encontrado. Instale-o em https://dotnet.microsoft.com/download.' }
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Saida)
if ([IO.Path]::GetExtension($destination) -ne '.exe' -or
    !(Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($destination)) -PathType Container)) {
    throw 'Informe um arquivo .exe em uma pasta existente.'
}
$project = Join-Path $PSScriptRoot 'DarkMacro.csproj'
if (!(Test-Path -LiteralPath $project -PathType Leaf)) { throw 'O projeto DarkMacro.csproj não foi encontrado.' }

$stage = Join-Path ([IO.Path]::GetTempPath()) ('DarkMacro-build-' + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $stage
$candidate = Join-Path $stage 'DarkMacro.exe'
$report = Join-Path $stage 'verificacao.log'
try {
    $compressao = (!$SemCompressao).ToString().ToLowerInvariant()
    & dotnet publish $project -c Release -r win-x64 --self-contained true -o $stage `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        "-p:EnableCompressionInSingleFile=$compressao" -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw "Falha na publicação. Código $LASTEXITCODE." }
    if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) { throw 'O executável publicado não foi encontrado.' }

    $check = Start-Process -FilePath $candidate -ArgumentList ('--verificar "{0}"' -f $report) -WindowStyle Hidden -Wait -PassThru
    $result = if (Test-Path -LiteralPath $report) { (Get-Content -LiteralPath $report -Raw).Trim() }
    if ($check.ExitCode -ne 0 -or $result -ne 'OK') { throw "Falha na verificação: $result" }
    if ($Certificado) {
        $signature = Set-AuthenticodeSignature -FilePath $candidate -Certificate $Certificado -HashAlgorithm SHA256 -TimestampServer 'https://timestamp.digicert.com'
        if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) { throw "Falha ao assinar: $($signature.StatusMessage)" }
    }
    Copy-Item -LiteralPath $candidate -Destination $destination -Force
    Get-Item -LiteralPath $destination
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
