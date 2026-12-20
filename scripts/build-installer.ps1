# Builds artifacts\AccountingERP-Setup-<version>.exe, the portable zips and SHA256SUMS.txt.
# Windows only; needs the .NET SDK and Inno Setup 6 (https://jrsoftware.org/isdl.php).
param([string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

$project = "src/AccountingERP.Presentation.Wpf/AccountingERP.Presentation.Wpf.csproj"
$version = (Select-String -Path Directory.Build.props -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value

function Publish-Build([string]$runtime) {
    $out = "publish/$runtime"
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish $project -c $Configuration -r $runtime --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o $out
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "ReadyToRun publishing for $runtime failed; publishing without it."
        if (Test-Path $out) { Remove-Item -Recurse -Force $out }
        dotnet publish $project -c $Configuration -r $runtime --self-contained true -p:DebugType=none -p:DebugSymbols=false -o $out
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $runtime" }
    }
    Copy-Item assets/START-HERE-FA.txt "$out/"
}

Publish-Build "win-x64"
$haveX86 = $true
try { Publish-Build "win-x86" } catch { $haveX86 = $false; Write-Warning "The 32-bit build failed: $_" }

New-Item -ItemType Directory -Force -Path artifacts | Out-Null
Compress-Archive -Path publish/win-x64/* -DestinationPath artifacts/AccountingERP-Portable-x64.zip -Force
if ($haveX86) { Compress-Archive -Path publish/win-x86/* -DestinationPath artifacts/AccountingERP-Portable-x86.zip -Force }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 (ISCC.exe) was not found. Install it from https://jrsoftware.org/isdl.php" }
$defines = @("/DAppVersion=$version")
if ($haveX86) { $defines += "/DHaveX86=1" }
& $iscc @defines installer/AccountingERP.iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }

Get-ChildItem artifacts -File | Where-Object { $_.Name -ne "SHA256SUMS.txt" } | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)"
} | Out-File -FilePath artifacts/SHA256SUMS.txt -Encoding ascii
Write-Host "Done: see the artifacts folder."
