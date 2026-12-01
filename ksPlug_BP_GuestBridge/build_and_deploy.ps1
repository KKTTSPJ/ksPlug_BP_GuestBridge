# Build ksPlug_BP_GuestBridge (Koikatsu Sunshine) and copy the DLL to ..\Deploy\ksPlug_BP_GuestBridge.
# Place this folder directly under the game folder (the project references ..\..\BepInEx and ..\..\KoikatsuSunshine_Data).
# Requires the .NET SDK. Do not install the original ksPlug_BP_GuestBridge.dll together with this one (same plugin ID).

$ErrorActionPreference = "Stop"

$Project = "$PSScriptRoot\ksPlug_BP_GuestBridge\ksPlug_BP_GuestBridge.csproj"
$DeployDir = "$PSScriptRoot\..\Deploy\ksPlug_BP_GuestBridge"
$Dll = "$PSScriptRoot\ksPlug_BP_GuestBridge\bin\Release_KKS\net46\ksPlug_BP_GuestBridge.dll"

if (-not (Test-Path $DeployDir)) {
    New-Item -ItemType Directory -Force -Path $DeployDir | Out-Null
}

Write-Host "Building Release_KKS..." -ForegroundColor Cyan
dotnet build $Project --configuration Release_KKS
if ($LASTEXITCODE -ne 0) {
    Write-Error "Release_KKS Build failed!"
    exit 1
}

if (-not (Test-Path $Dll)) {
    Write-Error "ksPlug_BP_GuestBridge.dll not found at $Dll!"
    exit 1
}
Copy-Item $Dll -Destination $DeployDir -Force
Write-Host "Deployed: ksPlug_BP_GuestBridge.dll -> $DeployDir" -ForegroundColor Green
