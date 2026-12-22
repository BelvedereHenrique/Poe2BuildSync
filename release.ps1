# Usage: .\release.ps1 -Version 1.0.1
# Publishes the app, packs it with Velopack and uploads it as a GitHub Release.
# Needs: dotnet, vpk (dotnet tool install -g vpk) and gh (logged in via `gh auth login`).
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/BelvedereHenrique/Poe2BuildSync'
$publish = Join-Path $PSScriptRoot 'publish'
$releases = Join-Path $PSScriptRoot 'releases'
$token = (gh auth token)

dotnet publish "$PSScriptRoot\Poe2BuildSync.csproj" -c Release -r win-x64 --self-contained -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath (Join-Path $publish 'e_sqlite3.dll'))) { throw 'Windows x64 publish or SQLite check failed.' }
# Fetch earlier releases so Velopack can build small delta updates (fails harmlessly on the first release).
try { vpk download github --repoUrl $repo --token $token --outputDir $releases } catch { Write-Host 'No previous release to download.' }
vpk pack --runtime win-x64 --packId Poe2BuildSync --packVersion $Version --packDir $publish --mainExe Poe2BuildSync.exe --outputDir $releases --packTitle 'PoE2 Build Sync' --icon "$PSScriptRoot\app.ico"
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed.' }
vpk upload github --repoUrl $repo --token $token --outputDir $releases --publish --releaseName "v$Version" --tag "v$Version"
Write-Host "Released v$Version. Installer: $repo/releases/latest"
