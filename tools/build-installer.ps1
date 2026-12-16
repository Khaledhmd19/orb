$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'
Get-Process Orb, Orb.Settings -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$publish\*" } | Stop-Process -Force
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
$common = '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:SatelliteResourceLanguages=en', '-o', $publish
dotnet publish (Join-Path $root 'src\Orb\Orb.csproj') @common
if ($LASTEXITCODE) { throw 'publish Orb failed' }
dotnet publish (Join-Path $root 'src\Orb.Settings\Orb.Settings.csproj') @common
if ($LASTEXITCODE) { throw 'publish Settings failed' }
Get-ChildItem $publish -Filter *.pdb | Remove-Item -Force
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found' }
foreach ($attempt in 1..3) {
    & $iscc (Join-Path $root 'installer\Orb.iss')
    if (-not $LASTEXITCODE) { break }
    Start-Sleep 3
}
if ($LASTEXITCODE) { throw 'ISCC failed' }
