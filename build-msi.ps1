# Збирає самодостатній AutoBrightness.exe і MSI-інсталятор.
# Версія задається в Directory.Build.props.
# Результат: installer\bin\x64\Release\AutoBrightness-<версія>-x64.msi
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet publish AutoBrightness.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o publish-sc
if ($LASTEXITCODE) { throw "dotnet publish failed" }

dotnet build installer\AutoBrightness.Installer.wixproj -c Release
if ($LASTEXITCODE) { throw "MSI build failed" }

Get-Item installer\bin\x64\Release\*.msi
