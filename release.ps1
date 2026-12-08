<#
  Builds the Valley Launcher installer (with the Valley Finder mod inside) and publishes it to the public
  releases page, so installed copies offer the update by themselves.

    .\release.ps1 -Version 1.0.1                       # build and upload
    .\release.ps1 -Version 1.0.1 -Notes "Fixed X"      # with your own release notes
    .\release.ps1 -Version 1.0.1 -NoUpload             # build only (result in .\Releases)

  Needs: the .NET SDK, Stardew Valley with SMAPI installed (the mod is compiled against it),
         and the GitHub CLI logged in (gh auth login).
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Notes = '',
    [switch]$NoUpload,
    [string]$GamePath = '',
    # for testing the updater on this PC without touching the real install
    [switch]$Test,
    [string]$OutDir = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$releasesRepo = 'ItsGazzaUK/valley-launcher-releases'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must look like 1.2.3' }
if ($Test) { $NoUpload = $true }

$out = if ($OutDir) { $OutDir } else { Join-Path $root 'Releases' }
$pub = Join-Path $out 'publish'
$packId = if ($Test) { 'ValleyLauncherTest' } else { 'ValleyLauncher' }

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host 'Installing the vpk packaging tool...'
    dotnet tool install -g vpk | Out-Null
    $env:PATH += ";$env:USERPROFILE\.dotnet\tools"
}

# only ever empty a folder this script made
if (Test-Path $pub) { Remove-Item $pub -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
Get-ChildItem $out -File | Remove-Item -Force

Write-Host "Building the mod ($Version)..."
$modOut = Join-Path $pub 'bundled\GazzaValleyFinder'
$modBuild = Join-Path $root 'Mod\bin\package'
$modArgs = @((Join-Path $root 'Mod'), '-c', 'Release', "-p:Version=$Version", '-p:DebugType=none', '--no-incremental', '-o', $modBuild, '-v', 'q', '-nologo')
if ($GamePath) { $modArgs += "-p:GamePath=$GamePath" }
dotnet build @modArgs
if ($LASTEXITCODE -ne 0) { throw 'mod build failed' }

Write-Host 'Building the app...'
# a fresh compile, so nothing from an earlier build (such as local folder paths) is carried over
$old = Join-Path $root 'Launcher\obj\Release'
if (Test-Path $old) { Remove-Item $old -Recurse -Force }
$appArgs = @((Join-Path $root 'Launcher'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none', "-p:Version=$Version", '-o', $pub, '-v', 'q', '-nologo')
if ($Test) { $appArgs += '-p:SelfTest=true' }
dotnet publish @appArgs
if ($LASTEXITCODE -ne 0) { throw 'app build failed' }
Remove-Item (Join-Path $pub '*.pdb') -ErrorAction SilentlyContinue

# the mod travels inside the app, stamped with the same version number
New-Item -ItemType Directory -Force $modOut | Out-Null
Copy-Item (Join-Path $modBuild 'ValleyFinder.dll') $modOut -Force
$manifest = Get-Content (Join-Path $root 'Mod\manifest.json') -Raw
$manifest = $manifest -replace '("Version":\s*)"[^"]*"', ('$1"' + $Version + '"')
[IO.File]::WriteAllText((Join-Path $modOut 'manifest.json'), $manifest)

if (-not $NoUpload) {
    Write-Host 'Fetching the last release (so updates can be small)...'
    $ErrorActionPreference = 'Continue'   # the very first release has nothing to fetch
    vpk download github --repoUrl "https://github.com/$releasesRepo" --outputDir $out | Select-Object -Last 2
    $ErrorActionPreference = 'Stop'
}

Write-Host 'Building the installer...'
$packArgs = @('pack', '--packId', $packId, '--packVersion', $Version, '--packDir', $pub, '--mainExe', 'ValleyLauncher.exe',
    '--packTitle', 'Valley Launcher', '--packAuthors', 'ItsGazzaUK', '--icon', (Join-Path $root 'Launcher\icon.ico'), '--outputDir', $out)
if ($Test) { $packArgs += @('--shortcuts', 'None') }
vpk @packArgs
if ($LASTEXITCODE -ne 0) { throw 'vpk pack failed' }

# the mod on its own, for anyone who doesn't want the app
$modZip = Join-Path $out "GazzaValleyFinder-$Version.zip"
Compress-Archive -Path $modOut -DestinationPath $modZip -Force

if ($NoUpload) { Write-Host "Built (not uploaded). Files are in $out"; return }

# only this version's files go up
$files = Get-ChildItem $out -File | Where-Object {
    $_.Name -like "*-$Version-*" -or $_.FullName -eq $modZip -or $_.Name -in 'RELEASES', 'releases.win.json', 'assets.win.json',
        "$packId-win-Setup.exe", "$packId-win-Portable.zip"
}
if (-not $Notes) { $Notes = "Valley Launcher $Version. Download ValleyLauncher-win-Setup.exe and run it." }
Write-Host "Uploading $($files.Count) files to $releasesRepo ..."
gh release create "v$Version" @($files.FullName) --repo $releasesRepo --title "Valley Launcher $Version" --notes $Notes
if ($LASTEXITCODE -ne 0) { throw 'upload failed' }
Write-Host 'Done. Installed copies will offer the update next time they start.'
