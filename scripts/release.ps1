<#
.SYNOPSIS
Builds the mod and packages it as dist/<mod id>-<version>.zip, holding one Echo folder to extract into the
game's Mods folder. With -Publish it also creates the GitHub release for that version. TorpediaML's update popup
downloads only a release file with that name.

The build needs the game's assemblies in refs/, so this runs on a machine with the game installed and cannot
run on a hosted build server.
#>
param([switch]$Publish)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

function Invoke-Checked([string]$what, [scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

$manifest = Get-Content mod/mod.toml -Raw
if ($manifest -notmatch '(?m)^id\s*=\s*"([a-z0-9-]+)"') {
    throw 'mod/mod.toml has no id = "..." line.'
}
$id = $Matches[1]
if ($manifest -notmatch '(?m)^version\s*=\s*"(\d+\.\d+\.\d+)"') {
    throw 'mod/mod.toml has no version = "MAJOR.MINOR.PATCH" line.'
}
$version = $Matches[1]
if ((Get-Content src/TorpediaEcho/TorpediaEcho.csproj -Raw) -notmatch "<Version>$([regex]::Escape($version))</Version>") {
    throw "TorpediaEcho.csproj does not carry version $version from mod/mod.toml."
}

if ($Publish) {
    if (git status --porcelain) { throw 'The working tree has uncommitted changes. Commit or stash them first.' }
    git fetch --quiet origin
    if ($LASTEXITCODE -ne 0) { throw 'git fetch failed.' }
    if ((git rev-parse HEAD) -ne (git rev-parse '@{upstream}')) { throw 'HEAD is not the same commit as its upstream branch. Push or pull first.' }
    $tag = git ls-remote --tags origin "refs/tags/$version"
    if ($LASTEXITCODE -ne 0) { throw "git ls-remote failed." }
    if ($tag -and ($tag -split "\s")[0] -ne (git rev-parse HEAD)) { throw "Tag $version on origin points at another commit." }
}

# The build copies the mod's assembly into mod/Code; start empty so nothing stale is packaged.
if (Test-Path mod/Code) { Remove-Item mod/Code -Recurse -Force }
Invoke-Checked 'Build' { dotnet build -c Release }
# Unit tests only: the in-game tests rebuild the mod in Debug, which would replace the assembly in mod/Code.
Invoke-Checked 'Tests' { dotnet test --project tests/TorpediaEcho.Tests -c Release --no-build }

$stage = 'dist/Echo'
$zip = "dist/$id-$version.zip"
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
New-Item -ItemType Directory $stage | Out-Null
Copy-Item mod/* $stage -Recurse
Copy-Item LICENSE, README.md $stage
Compress-Archive -Path $stage -DestinationPath $zip
Write-Host "Packaged $zip"

if ($Publish) {
    Invoke-Checked 'Release' { gh release create $version $zip --title "Torpedia Echo $version" --generate-notes }
}
