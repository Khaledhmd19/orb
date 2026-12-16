#requires -Version 7
param([string]$KeyPath = (Join-Path $env:USERPROFILE '.app-signing\update-signing-key.pem'))

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$utf8 = [Text.UTF8Encoding]::new($false)

$releases = [Collections.Generic.List[object]]::new()
foreach ($line in [IO.File]::ReadAllLines((Join-Path $root 'CHANGELOG.md'))) {
    if ($line -match '^## (\d+\.\d+\.\d+)(?: - (\d{4}-\d{2}-\d{2}))?\s*$') {
        $releases.Add([ordered]@{ version = $Matches[1]; date = $Matches[2]; notes = [Collections.Generic.List[string]]::new() })
    }
    elseif ($releases.Count -and $line -match '^- (.+?)\s*$') { $releases[-1].notes.Add($Matches[1]) }
}
if (-not $releases.Count -or -not $releases[0].notes.Count) { throw 'CHANGELOG.md needs a newest version with at least one note' }
$version = $releases[0].version
if (-not (Test-Path $KeyPath)) { throw "Signing key not found: $KeyPath" }

function Set-Version([string]$file, [string]$pattern) {
    $path = Join-Path $root $file
    $bytes = [IO.File]::ReadAllBytes($path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $text = [IO.File]::ReadAllText($path)
    if ($text -notmatch $pattern) { throw "No version found in $file" }
    $next = [regex]::Replace($text, $pattern, "`${1}$version`${2}")
    if ($next -ne $text) { [IO.File]::WriteAllText($path, $next, [Text.UTF8Encoding]::new($bom)) }
}
Set-Version 'src\Orb\Orb.csproj' '(<Version>)[\d.]+(</Version>)'
Set-Version 'src\Orb.Settings\Orb.Settings.csproj' '(<Version>)[\d.]+(</Version>)'
Set-Version 'installer\Orb.iss' '(#define AppVersion ")[\d.]+(")'

& (Join-Path $PSScriptRoot 'build-installer.ps1')

$name = "Orb-Setup-$version.exe"
$setup = Join-Path $root "artifacts\$name"
$output = Join-Path $root "artifacts\release\v$version"
New-Item -ItemType Directory -Force $output | Out-Null
Copy-Item $setup $output -Force

$payload = [ordered]@{
    app = 'orb'
    version = $version
    file = $name
    size = (Get-Item $setup).Length
    sha256 = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    releases = @($releases | Select-Object -First 30)
} | ConvertTo-Json -Depth 6 -Compress
$bytes = $utf8.GetBytes($payload)
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem([IO.File]::ReadAllText($KeyPath))
$signature = $key.SignData($bytes, [Security.Cryptography.HashAlgorithmName]::SHA256)
$public = [Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
if (-not [IO.File]::ReadAllText((Join-Path $root 'src\Orb.Core\UpdateFeed.cs')).Contains($public)) { throw 'The signing key does not match the public key in UpdateFeed.cs' }
$envelope = [ordered]@{ payload = [Convert]::ToBase64String($bytes); signature = [Convert]::ToBase64String($signature) } | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $output 'update.json'), $envelope, $utf8)
[IO.File]::WriteAllText((Join-Path $output 'notes.md'), (($releases[0].notes | ForEach-Object { "- $_" }) -join "`n") + "`n", $utf8)

Write-Host "Release v$version is ready in $output"
Write-Host "Create a GitHub release with the tag v$version, paste notes.md, and attach $name and update.json."
