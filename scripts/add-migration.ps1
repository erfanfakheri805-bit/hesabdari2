# Creates an EF Core migration (the project has none yet, see STATUS.md).
# Usage: ./scripts/add-migration.ps1 -Name InitialCreate
param([Parameter(Mandatory = $true)][string]$Name)
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

dotnet tool update --global dotnet-ef
dotnet ef migrations add $Name `
    --project src/AccountingERP.Infrastructure `
    --startup-project src/AccountingERP.Infrastructure `
    --output-dir Persistence/Migrations
