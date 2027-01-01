# Local rehearsal: .\release.ps1 -Version 1.9.0-rc.1 -LocalOnly
# Publish: .\release.ps1 -Version 1.0.1
# Publishes the app, packs it with Velopack and uploads it as a GitHub Release.
# Needs: dotnet, vpk (dotnet tool install -g vpk) and gh (logged in via `gh auth login`).
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$')][string]$Version,
    [switch]$LocalOnly,
    [string]$ReleaseNotes
)
$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/BelvedereHenrique/Poe2BuildSync'
$publish = Join-Path $PSScriptRoot 'publish'
$releases = Join-Path $PSScriptRoot 'releases'
$notes = @()
if ($ReleaseNotes) {
    $notes = @('--releaseNotes', (Get-Item -LiteralPath $ReleaseNotes -ErrorAction Stop).FullName)
}
if ($LocalOnly) {
    # Isolate test packages from both existing installs and the next public release.
    $candidate = Join-Path $PSScriptRoot "bin\candidates\$Version\$(Get-Date -Format yyyyMMdd-HHmmss)"
    $publish = Join-Path $candidate 'app'
    $releases = Join-Path $candidate 'packages'
} else {
    $token = (gh auth token)
    if ($LASTEXITCODE -ne 0 -or !$token) { throw 'GitHub authentication failed.' }
}

dotnet publish "$PSScriptRoot\Poe2BuildSync.csproj" -c Release -r win-x64 --self-contained -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath (Join-Path $publish 'e_sqlite3.dll'))) { throw 'Windows x64 publish or SQLite check failed.' }
foreach ($file in 'Poe2BuildSync.exe','Poe2BuildSync.dll','Tesseract.dll','x64\leptonica-1.82.0.dll','x64\tesseract50.dll','Loot\ocr\eng.traineddata','THIRD-PARTY-NOTICES.md') {
    if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) { throw "Missing application file: $file" }
}
if (!$LocalOnly) {
    # Fetch earlier releases so Velopack can build small delta updates.
    try { vpk download github --repoUrl $repo --token $token --outputDir $releases } catch { Write-Host 'No previous release to download.' }
}
vpk pack --runtime win-x64 --packId Poe2BuildSync --packVersion $Version --packDir $publish --mainExe Poe2BuildSync.exe --outputDir $releases --packTitle 'Waymark' --icon "$PSScriptRoot\app.ico" @notes
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed.' }
if ($LocalOnly) {
    Write-Host "Local packages: $releases"
    return
}
vpk upload github --repoUrl $repo --token $token --outputDir $releases --publish --releaseName "v$Version" --tag "v$Version"
if ($LASTEXITCODE -ne 0) { throw 'GitHub upload failed.' }
Write-Host "Released v$Version. Installer: $repo/releases/latest"
