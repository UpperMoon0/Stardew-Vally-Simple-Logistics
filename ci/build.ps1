param([string]$GamePath = $env:STARDEW_GAME_PATH)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GamePath)) {
    $GamePath = Get-ItemPropertyValue -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 413150' -Name InstallLocation -ErrorAction SilentlyContinue
}
if ([string]::IsNullOrWhiteSpace($GamePath)) {
    throw 'Specify -GamePath or set STARDEW_GAME_PATH to the Stardew Valley installation with SMAPI.'
}
foreach ($assembly in 'Stardew Valley.dll', 'StardewModdingAPI.dll', 'StardewValley.GameData.dll', 'smapi-internal\0Harmony.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $GamePath $assembly) -PathType Leaf)) {
        throw "Missing $assembly under $GamePath. Check the Stardew Valley and SMAPI installation."
    }
}
Set-Location "$PSScriptRoot/.."
$version = (Get-Content src/manifest.json -Raw | ConvertFrom-Json).Version
if ($version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Invalid version' }
foreach ($file in "changelog/$version.md", "CURSEFORGE.md") {
    if ([string]::IsNullOrWhiteSpace((Get-Content $file -Raw -Encoding UTF8))) { throw "Empty $file" }
}
foreach ($project in 'src','integration') {
    dotnet build $project -c Release "-p:GamePath=$GamePath" -p:EnableModDeploy=false
    if ($LASTEXITCODE) { throw "Failed to build $project" }
}
dotnet run --project tests -c Release
if ($LASTEXITCODE) { throw 'Regression checks failed' }
New-Item -ItemType Directory -Force release-output | Out-Null
Copy-Item "src/bin/Release/net6.0/NsTut.Automation $version.zip" "release-output/Simple-Logistics-$version.zip" -Force
