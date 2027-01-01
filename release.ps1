# Local rehearsal: .\release.ps1 -Version 2.0.1 -LocalOnly -ReleaseNotes docs/release-2.0.1.md
# Packaging needs dotnet and vpk. Only -Publish uses an authenticated GitHub CLI.
[CmdletBinding(DefaultParameterSetName='Local')]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$')][string]$Version,
    [Parameter(ParameterSetName='Local')][switch]$LocalOnly,
    [Parameter(ParameterSetName='Publish',Mandatory)][switch]$Publish,
    [string]$ReleaseNotes
)
$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/BelvedereHenrique/Poe2BuildSync'
$candidate = Join-Path $PSScriptRoot "bin\candidates\$Version\$(Get-Date -Format yyyyMMdd-HHmmss-fff)"
$appDir = Join-Path $candidate 'app'
$releases = Join-Path $candidate 'packages'
$notes = @()
if ($ReleaseNotes) {
    $notes = @('--releaseNotes', (Get-Item -LiteralPath $ReleaseNotes -ErrorAction Stop).FullName)
}
if ($Publish) {
    if (!$ReleaseNotes) { throw 'Specify -ReleaseNotes for publication.' }
    $commit = git -C $PSScriptRoot rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the source commit.' }
    $changes = git -C $PSScriptRoot status --porcelain --untracked-files=no
    if ($LASTEXITCODE -ne 0 -or $changes) { throw 'Commit tracked changes before publishing.' }
    gh auth status --hostname github.com
    if ($LASTEXITCODE -ne 0) { throw 'GitHub authentication failed.' }
}

dotnet publish "$PSScriptRoot\Poe2BuildSync.csproj" -c Release -r win-x64 --self-contained -p:Version=$Version -o $appDir
if ($LASTEXITCODE -ne 0) { throw 'Windows x64 publish failed.' }
foreach ($file in 'Poe2BuildSync.exe','Poe2BuildSync.dll','e_sqlite3.dll','Tesseract.dll','x64\leptonica-1.82.0.dll','x64\tesseract50.dll','Loot\ocr\eng.traineddata','Loot\ocr\LICENSE.txt','Loot\ocr\leptonica-license.txt','THIRD-PARTY-NOTICES.md') {
    if (!(Test-Path -LiteralPath (Join-Path $appDir $file) -PathType Leaf)) { throw "Missing application file: $file" }
}
if (Get-ChildItem -LiteralPath $appDir -Recurse -File -Force | Where-Object { $_.Name -match '\.(pdb|pfx|p12|db|log)$|^\.env($|\.)' }) {
    throw 'Unexpected developer or local data file in the application folder.'
}
if ($Publish) {
    vpk download github --repoUrl $repo --outputDir $releases
    if ($LASTEXITCODE -ne 0) { throw 'Could not retrieve the previous release for delta updates.' }
}
vpk pack --runtime win-x64 --packId Poe2BuildSync --packVersion $Version --packDir $appDir --mainExe Poe2BuildSync.exe --outputDir $releases --packTitle 'Waymark' --packAuthors 'Waymark' --icon "$PSScriptRoot\app.ico" @notes
if ($LASTEXITCODE -ne 0) { throw 'Packaging failed.' }
$assets = foreach ($name in "Poe2BuildSync-$Version-full.nupkg",'Poe2BuildSync-win-Setup.exe','Poe2BuildSync-win-Portable.zip','RELEASES','releases.win.json') {
    (Get-Item -LiteralPath (Join-Path $releases $name)).FullName
}
$delta = Join-Path $releases "Poe2BuildSync-$Version-delta.nupkg"
if (Test-Path -LiteralPath $delta) { $assets += $delta }
$checksums = Join-Path $candidate 'SHA256SUMS.txt'
Get-FileHash -LiteralPath $assets -Algorithm SHA256 | ForEach-Object {
    "$($_.Hash)  $(Split-Path $_.Path -Leaf)"
} | Set-Content -LiteralPath $checksums -Encoding ascii
Write-Host "Local packages: $releases"
if (!$Publish) { return }

gh release create "v$Version" --repo $repo --target $commit --title "Waymark $Version" --notes-file $ReleaseNotes @assets $checksums
if ($LASTEXITCODE -ne 0) { throw 'GitHub upload failed.' }
Write-Host "Released v$Version. Installer: $repo/releases/latest"
