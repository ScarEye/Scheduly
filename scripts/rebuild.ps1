# Pull third-party images, build each app image on its own, then recreate those containers.
# NuGet and npm downloads time out when every image restores at once, so builds stay serial and each one retries.
# From the repository root:
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild.ps1
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild.ps1 -Service identity

param(
    [string[]]$Service
)

$ErrorActionPreference = "Stop"
Set-Location (Resolve-Path (Join-Path $PSScriptRoot ".."))

$retries = 3

function Invoke-WithRetry {
    param(
        [string]$Label,
        [scriptblock]$Action
    )

    for ($attempt = 1; $attempt -le $retries; $attempt++) {
        Write-Host "$Label ($attempt/$retries)"
        $failed = $false
        try {
            & $Action
            if ($LASTEXITCODE -ne 0) { $failed = $true }
        } catch {
            $failed = $true
            Write-Host $_.Exception.Message
        }

        if (-not $failed) { return }
        if ($attempt -lt $retries) {
            Write-Host "$Label failed. Retrying."
            Start-Sleep -Seconds 8
        }
    }

    throw "$Label failed after $retries attempts."
}

Invoke-WithRetry "Pulling third-party images" { docker compose pull --ignore-buildable }

$configJson = docker compose config --format json
if ($LASTEXITCODE -ne 0) { throw "docker compose config failed." }

$config = $configJson | ConvertFrom-Json
$services = @($config.services.PSObject.Properties | Where-Object { $null -ne $_.Value.build } | ForEach-Object { $_.Name })
if ($services.Count -eq 0) { throw "No services with a build section were found." }

if ($Service) {
    $unknown = @($Service | Where-Object { $services -notcontains $_ })
    if ($unknown.Count -gt 0) { throw "Unknown service: $($unknown -join ', ')." }
    $services = @($services | Where-Object { $Service -contains $_ })
}

foreach ($name in $services) {
    Invoke-WithRetry "Building $name" { docker compose build $name }
}

Write-Host "Recreating $($services -join ', ')"
docker compose up -d --force-recreate --wait --wait-timeout 300 @services
if ($LASTEXITCODE -ne 0) { throw "docker compose up failed." }

Write-Host "Stack is up."
