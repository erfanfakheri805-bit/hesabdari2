# Restore, build and test the whole solution (Windows).
param([string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

dotnet restore AccountingERP.sln
dotnet build AccountingERP.sln -c $Configuration --no-restore
dotnet test AccountingERP.sln -c $Configuration --no-build
