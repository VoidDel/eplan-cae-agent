param(
    [string]$OutputDir = "$PSScriptRoot\dist\Eplan.Worker"
)

$ErrorActionPreference = "Stop"
Write-Host "[EPLAN CAE Agent] Publishing Eplan.Worker (.NET Framework 4.8 x64) for EPLAN Platform 2022-2026..." -ForegroundColor Cyan
dotnet publish "$PSScriptRoot\src\Eplan.Worker\Eplan.Worker.csproj" -c Release -o $OutputDir
Write-Host "[Done] Output published to: $OutputDir" -ForegroundColor Green
