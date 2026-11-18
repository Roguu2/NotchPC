<#
.SYNOPSIS
    Builds NotchPC for use outside Visual Studio: a ready folder (and a zip) in .\publish.

.DESCRIPTION
    Framework-dependent by default (small; needs the .NET 10 Desktop Runtime and ASP.NET Core Runtime, which this
    PC has). With -SelfContained the runtime is included (no .NET needed on the target PC, ~5× larger).
    The sensors helper is published into publish\NotchPC\sensors, where the app looks for it.

    After moving NotchPC to a new folder: Windows notifications (package identity) point at the old folder,
    so register again in Settings → Notifications ("Remove registration", then "Register NotchPC").

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publish.ps1 -SelfContained
#>
param(
    [switch]$SelfContained,
    [string]$Output = "publish"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$outRoot = Join-Path $root $Output
$app = Join-Path $outRoot "NotchPC"
$sc = if ($SelfContained) { "true" } else { "false" }

if (Test-Path $app) { Remove-Item $app -Recurse -Force }

Write-Host "Publishing NotchPC (self-contained: $sc) ..."
dotnet publish (Join-Path $root "src\NotchPC.App\NotchPC.App.csproj") -c Release -r win-x64 --self-contained $sc -o $app -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (app) failed" }

Write-Host "Publishing the sensors helper ..."
dotnet publish (Join-Path $root "src\NotchPC.Sensors\NotchPC.Sensors.csproj") -c Release -r win-x64 --self-contained $sc -o (Join-Path $app "sensors") -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish (sensors) failed" }

# License notices of the bundled libraries (required when handing the program to anyone).
$licenses = Join-Path $app "licenses"
New-Item -ItemType Directory -Force $licenses | Out-Null
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.md") $app
$nuget = Join-Path $env:USERPROFILE ".nuget\packages"
foreach ($pkg in @("wpf-ui\4.3.0", "microsoft.web.webview2\1.0.2903.40", "hidsharp\2.6.4")) {
    Get-ChildItem (Join-Path $nuget $pkg) -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^(LICENSE|NOTICE|ThirdPartyNotices)' } |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $licenses (($pkg -split '\\')[0] + "-" + $_.Name)) }
}

# The app build copies a Release sensors folder too; the published one above is the one to keep.
$version = (Select-Xml -Path (Join-Path $root "Directory.Build.props") -XPath "//Version").Node.InnerText
$suffix = if ($SelfContained) { "-selfcontained" } else { "" }
$zip = Join-Path $outRoot "NotchPC-$version-win-x64$suffix.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $app -DestinationPath $zip

$size = [math]::Round(((Get-ChildItem $app -Recurse | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host ""
Write-Host "Done: $app ($size MB)"
Write-Host "Zip:  $zip"
Write-Host "Start: $app\NotchPC.exe"
