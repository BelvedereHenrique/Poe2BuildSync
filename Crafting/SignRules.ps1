# Maintainer only. Uses a non-exportable signing key in the current Windows account.
param([switch]$Initialize, [string]$Manifest, [string]$Output)
$ErrorActionPreference = 'Stop'
$name = "Poe2BuildSync.BootRules.v1"
$publicPath = Join-Path $PSScriptRoot 'RulesPublic.txt'
if ($Initialize) {
    if (Test-Path -LiteralPath $publicPath) { throw 'Trust anchor already exists.' }
    if (![Security.Cryptography.CngKey]::Exists($name)) {
        $parameters = New-Object Security.Cryptography.CngKeyCreationParameters
        $parameters.ExportPolicy = [Security.Cryptography.CngExportPolicies]::None
        $created = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256,$name,$parameters)
        $created.Dispose()
    }
}
$key = [Security.Cryptography.CngKey]::Open($name)
try {
    $public = [Convert]::ToBase64String($key.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob))
    if ($Initialize) {
        [IO.File]::WriteAllText($publicPath,$public)
        return
    }
    if ($public -cne (Get-Content -Raw -LiteralPath $publicPath).Trim()) { throw 'Wrong publisher key.' }
    if (!$Manifest -or !$Output) { throw 'Specify -Manifest and -Output.' }
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Manifest).Path)
    $signer = [Security.Cryptography.ECDsaCng]::new($key)
    try {
        $hash = [Security.Cryptography.SHA256]::Create().ComputeHash($bytes)
        $bundle = @{
            Payload = [Convert]::ToBase64String($bytes)
            Hash = [BitConverter]::ToString($hash).Replace('-','')
            Signature = [Convert]::ToBase64String($signer.SignHash($hash))
        }
        [IO.File]::WriteAllText($Output,($bundle | ConvertTo-Json -Compress))
    } finally { $signer.Dispose() }
} finally { $key.Dispose() }
