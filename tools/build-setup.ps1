# Publishes self-contained Rota (no .NET install needed) and builds the installer.
# Output: artifacts\Rota-Setup-<version>.exe
param([string]$Version = "0.2.3", [string]$Iscc = "")
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$pub = Join-Path $root "artifacts\publish"
if (Test-Path $pub) { Remove-Item -Recurse -Force $pub }
dotnet publish "$root\src\Rota\Rota.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:SatelliteResourceLanguages=en%3Btr -p:Version=$Version -o $pub
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
if (-not $Iscc) {
    $Iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc) { throw "Inno Setup 6 not found (winget install JRSoftware.InnoSetup)" }
& $Iscc "/DAppVersion=$Version" "/DSourceDir=$pub" "$root\installer\Rota.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC failed" }
Get-ChildItem "$root\artifacts\Rota-Setup-$Version.exe"

