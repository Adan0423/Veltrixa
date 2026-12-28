param (
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('Stop', 'Install', 'Uninstall')]
    [string]$Action,

    [string]$ServicePath
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'VeltrixaStandby'
$ServiceDisplayName = 'Veltrixa Standby Memory Service'
$ScExe = Join-Path $env:SystemRoot 'System32\sc.exe'

function Stop-StandbyService {
    $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($null -eq $service) { return $false }

    try {
        if ($service.Status -ne [System.ServiceProcess.ServiceControllerStatus]::Stopped) {
            Stop-Service -InputObject $service -Force
            $service.WaitForStatus(
                [System.ServiceProcess.ServiceControllerStatus]::Stopped,
                [TimeSpan]::FromSeconds(30))
        }
    }
    finally {
        $service.Dispose()
    }

    return $true
}

function Remove-StandbyService {
    if (-not (Stop-StandbyService)) { return }

    $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($null -eq $service) { return }
    $service.Dispose()

    & $ScExe delete $ServiceName | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "sc.exe no pudo eliminar el servicio $ServiceName (código $LASTEXITCODE)."
    }

    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    do {
        $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
        if ($null -eq $service) { return }
        $service.Dispose()
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)

    throw "Windows no terminó de eliminar el servicio $ServiceName."
}

try {
    switch ($Action) {
        'Stop' {
            Stop-StandbyService | Out-Null
        }
        'Install' {
            if ([string]::IsNullOrWhiteSpace($ServicePath) -or
                -not (Test-Path -LiteralPath $ServicePath -PathType Leaf)) {
                throw 'No se encontró el ejecutable del servicio Standby.'
            }

            Remove-StandbyService
            $fullServicePath = (Resolve-Path -LiteralPath $ServicePath).Path
            New-Service -Name $ServiceName `
                -BinaryPathName ('"{0}"' -f $fullServicePath) `
                -DisplayName $ServiceDisplayName `
                -Description 'Ejecuta la solicitud limitada de liberar memoria Standby de Veltrixa.' `
                -StartupType Manual | Out-Null

            # Add only SERVICE_START (RP) for interactive users (IU).
            $dacl = & $ScExe sdshow $ServiceName | Where-Object { $_ -match '^D:' }
            if ($LASTEXITCODE -ne 0 -or -not $dacl) {
                throw "No se pudieron leer los permisos de $ServiceName."
            }
            $dacl = ($dacl -split 'S:', 2)[0] + '(A;;RP;;;IU)'
            & $ScExe sdset $ServiceName $dacl | Out-Null
            if ($LASTEXITCODE -ne 0) {
                throw "No se pudo permitir el inicio de $ServiceName."
            }
        }
        'Uninstall' {
            Remove-StandbyService
        }
    }

    exit 0
}
catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
