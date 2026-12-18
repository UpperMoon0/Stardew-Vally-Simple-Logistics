param([string]$GamePath = 'D:\SteamLibrary\steamapps\common\Stardew Valley')
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
$version = (Get-Content src/manifest.json -Raw | ConvertFrom-Json).Version
if ($version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Invalid version' }
foreach ($file in "changelog/$version.md", "curseforge.md") {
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
