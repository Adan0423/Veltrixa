<#
.SYNOPSIS
    Publica Veltrixa para Windows x64 y crea un ZIP portable y, si existe ISCC, un instalador.
.DESCRIPTION
    Cada ejecucion utiliza una carpeta nueva en artifacts/publish. Conserva los paquetes
    existentes en dist y no instala ni modifica herramientas del equipo.
#>

[CmdletBinding()]
param (
    [switch]$SkipInstaller,
    [switch]$InstallerOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($SkipInstaller -and $InstallerOnly) { throw 'Selecciona un unico modo de empaquetado.' }

$ProjectDir = [IO.Path]::GetFullPath($PSScriptRoot)
$ProjectFile = Join-Path $ProjectDir 'Veltrixa.csproj'
$ServiceProjectFile = Join-Path $ProjectDir 'service\Veltrixa.StandbyService.csproj'
$ServiceManagerScript = Join-Path $ProjectDir 'service\Manage-StandbyService.ps1'
$DistDir = Join-Path $ProjectDir 'dist'
$RunId = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$PublishDir = Join-Path $ProjectDir "artifacts\publish\Veltrixa-$RunId"
$ServicePublishDir = Join-Path $PublishDir 'service'

function Find-ISCC {
    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $candidates = @(
        (Join-Path $ProjectDir 'artifacts\pack-tools\Inno\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return $null
}

function Get-UnusedArtifactPath {
    param([string]$BaseName, [string]$Extension)

    $candidate = Join-Path $DistDir "$BaseName$Extension"
    if (-not (Test-Path -LiteralPath $candidate)) { return $candidate }

    $candidate = Join-Path $DistDir "$BaseName-$RunId$Extension"
    $index = 1
    while (Test-Path -LiteralPath $candidate) {
        $candidate = Join-Path $DistDir "$BaseName-$RunId-$index$Extension"
        $index++
    }
    return $candidate
}

if (-not (Get-Command 'dotnet' -ErrorAction SilentlyContinue)) {
    throw 'No se encontro dotnet. Instala el SDK de .NET 9 para compilar Veltrixa.'
}

if (-not (Get-Command 'cargo' -ErrorAction SilentlyContinue)) {
    throw 'No se encontro Rust/Cargo. Instala Rust para compilar el componente nativo Veltrixa.Native.'
}

[xml]$ProjectXml = Get-Content -LiteralPath $ProjectFile -Raw
$AppVersion = [string]$ProjectXml.Project.PropertyGroup.Version
if ($AppVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "La version '$AppVersion' del proyecto no es valida para el empaquetado."
}

[xml]$serviceXml = Get-Content -LiteralPath $ServiceProjectFile -Raw
[xml]$manifestXml = Get-Content -LiteralPath (Join-Path $ProjectDir 'app.manifest') -Raw
$cargoVersion = (Select-String -LiteralPath (Join-Path $ProjectDir 'native\Cargo.toml') -Pattern '^version\s*=\s*"([^"]+)"' | Select-Object -First 1).Matches[0].Groups[1].Value
if ($serviceXml.Project.PropertyGroup.Version -ne $AppVersion -or $cargoVersion -ne $AppVersion -or
    $manifestXml.assembly.assemblyIdentity.version -ne "$AppVersion.0") {
    throw "Las versiones del servicio, Rust y app.manifest deben coincidir con Veltrixa $AppVersion."
}
New-Item -ItemType Directory -Path $PublishDir -Force | Out-Null
New-Item -ItemType Directory -Path $DistDir -Force | Out-Null

Write-Host 'Veltrixa: compilando componente nativo Rust...' -ForegroundColor Cyan
& cargo build --release --manifest-path (Join-Path $ProjectDir 'native\Cargo.toml') --target x86_64-pc-windows-msvc
if ($LASTEXITCODE -ne 0) {
    throw "cargo build fallo con codigo $LASTEXITCODE."
}

Write-Host 'Veltrixa: publicando Release autocontenido para Windows x64...' -ForegroundColor Cyan
$dotnetArgs = @(
    'publish', $ProjectFile,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:Platform=x64',
    '-p:PublishSingleFile=false',
    '--output', $PublishDir
)
& dotnet @dotnetArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish fallo con codigo $LASTEXITCODE. No se generaron paquetes."
}

Write-Host 'Veltrixa: publicando el servicio privilegiado Standby...' -ForegroundColor Cyan
$serviceDotnetArgs = @(
    'publish', $ServiceProjectFile,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-p:Platform=x64',
    '-p:PublishSingleFile=false',
    '--output', $ServicePublishDir
)
& dotnet @serviceDotnetArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish del servicio fallo con codigo $LASTEXITCODE. No se generaron paquetes."
}
Copy-Item -LiteralPath (Join-Path $ProjectDir 'LICENSE') -Destination (Join-Path $PublishDir 'LICENSE.txt')
Copy-Item -LiteralPath $ServiceManagerScript -Destination (Join-Path $ServicePublishDir 'Manage-StandbyService.ps1') -Force
Copy-Item -LiteralPath (Join-Path $ServicePublishDir 'veltrixa-native.exe') -Destination (Join-Path $PublishDir 'veltrixa-native.exe') -Force

# App-local VC++ redistributable for Windows machines without Visual Studio.
$crt = Get-ChildItem -Path "$env:ProgramFiles\Microsoft Visual Studio\*\*\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" -Directory -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($crt) { Copy-Item -Path (Join-Path $crt.FullName '*.dll') -Destination $PublishDir -Force }
if ($InstallerOnly -and !(Test-Path (Join-Path $PublishDir 'vcruntime140.dll'))) {
    throw 'Falta el redistribuible local VC++ x64.'
}

foreach ($requiredFile in @('Veltrixa.exe', 'Veltrixa.dll', 'Veltrixa.pri', 'resources.pri', 'veltrixa-native.exe', 'veltrixa_widget.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $PublishDir $requiredFile) -PathType Leaf)) {
        throw "La publicacion esta incompleta: falta $requiredFile en $PublishDir."
    }
}
foreach ($requiredFile in @('Veltrixa.StandbyService.exe', 'Veltrixa.StandbyService.dll', 'System.Management.dll', 'veltrixa-native.exe', 'Manage-StandbyService.ps1')) {
    if (-not (Test-Path -LiteralPath (Join-Path $ServicePublishDir $requiredFile) -PathType Leaf)) {
        throw "La publicacion del servicio esta incompleta: falta $requiredFile en $ServicePublishDir."
    }
}

if (-not $InstallerOnly) {
$ZipPath = Get-UnusedArtifactPath -BaseName "Veltrixa_v${AppVersion}_Portable_x64" -Extension '.zip'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory(
    $PublishDir, $ZipPath, [IO.Compression.CompressionLevel]::Optimal, $false)
Write-Host "Portable: $ZipPath" -ForegroundColor Green
}

if (-not $SkipInstaller) {
    $IsccPath = Find-ISCC
    if ($IsccPath) {
        $SetupPath = Get-UnusedArtifactPath -BaseName "Veltrixa_Setup_v${AppVersion}_x64_Completo" -Extension '.exe'
        $SetupBaseName = [IO.Path]::GetFileNameWithoutExtension($SetupPath)
        $isccArgs = @(
            "/DMyAppVersion=$AppVersion",
            "/DPublishDir=$PublishDir",
            "/O$DistDir",
            "/F$SetupBaseName",
            (Join-Path $ProjectDir 'installer.iss')
        )
        & $IsccPath @isccArgs
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $SetupPath -PathType Leaf)) {
            throw "No se pudo crear el instalador en $SetupPath."
        }
        Write-Host "Instalador: $SetupPath" -ForegroundColor Green
    }
    else {
        if ($InstallerOnly) { throw 'No se encontro el compilador ISCC.exe.' }
        Write-Warning 'No se encontro Inno Setup. Se genero el portable.'
    }
}

Write-Host "Carpeta de publicacion: $PublishDir"
