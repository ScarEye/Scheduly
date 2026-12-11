# Rebuild the app images one at a time, then recreate the containers.
# From the repository root:
#   powershell -ExecutionPolicy Bypass -File .\scripts\rebuild.ps1

$ErrorActionPreference = "Stop"
Set-Location (Resolve-Path (Join-Path $PSScriptRoot ".."))

$retries = 3
$configJson = docker compose config --format json
if ($LASTEXITCODE -ne 0) { throw "docker compose config failed." }

$config = $configJson | ConvertFrom-Json
$services = @($config.services.PSObject.Properties | Where-Object { $null -ne $_.Value.build } | ForEach-Object { $_.Name })
if ($services.Count -eq 0) { throw "No services with a build section were found." }

foreach ($service in $services) {
    $built = $false
    for ($attempt = 1; $attempt -le $retries; $attempt++) {
        Write-Host "Building $service ($attempt/$retries)"
        docker compose build $service
        if ($LASTEXITCODE -eq 0) {
            $built = $true
            break
        }

        Write-Host "Build failed for $service. Retrying."
        Start-Sleep -Seconds 8
    }

    if (-not $built) { throw "Build failed for $service after $retries attempts." }
}

Write-Host "Restarting containers"
docker compose up -d --force-recreate
if ($LASTEXITCODE -ne 0) { throw "docker compose up failed." }

Write-Host "Stack is up."
