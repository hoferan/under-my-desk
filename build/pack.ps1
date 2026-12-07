<#
.SYNOPSIS
Builds the Under My Desk installer with Velopack.

.DESCRIPTION
Publishes the app self-contained for win-x64 into artifacts/publish and packs it into artifacts/releases:
UnderMyDesk.App-win-Setup.exe, the full and delta packages and the release feed. The files are not single-file
publishes, because Velopack computes deltas per file.

.PARAMETER Version
SemVer version such as 1.2.0 or 1.2.0-next.3. Required: Directory.Build.props only holds the 0.0.0-dev of source builds.

.PARAMETER ReleaseNotes
A Markdown file with the notes of this version. They go into the package, and into the app itself for its What's new
view. The app shows the package's notes before it restarts into an update.

.PARAMETER KeepReleases
Keeps artifacts/releases. The release workflow downloads the previous release there first, so vpk can build a
delta package. Without it the folder is emptied, since vpk refuses to pack a version that is not newer than the
ones it finds there.
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$ReleaseNotes,
    [switch]$KeepReleases
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'src/UnderMyDesk.App'
$publish = Join-Path $root 'artifacts/publish'
$releases = Join-Path $root 'artifacts/releases'

$props = Join-Path $root 'Directory.Build.props'
$authors = (Select-Xml -Path $props -XPath '//Authors').Node.InnerText

# vpk must match the Velopack package the app references.
$vpkVersion = (Select-Xml -Path (Join-Path $app 'UnderMyDesk.App.csproj') `
    -XPath "//PackageReference[@Include='Velopack']").Node.Version
$installed = dotnet tool list --global | Select-String -Pattern '^vpk\s+(\S+)'
if (-not $installed) {
    dotnet tool install --global vpk --version $vpkVersion
} elseif ($installed.Matches[0].Groups[1].Value -ne $vpkVersion) {
    dotnet tool update --global vpk --version $vpkVersion
}
if ($LASTEXITCODE) { throw "installing vpk $vpkVersion failed" }

Write-Host "Publishing Under My Desk $Version"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
$notesFile = if ($ReleaseNotes) { (Resolve-Path -LiteralPath $ReleaseNotes).Path }
# Build an array: splatting a plain string passes it to dotnet one character at a time.
$embed = @()
if ($notesFile) { $embed = @("-p:ReleaseNotesFile=$notesFile") }
dotnet publish $app -c Release -r win-x64 --self-contained -p:Version=$Version @embed -o $publish
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Write-Host "Packing UnderMyDesk.App $Version"
$notes = if ($notesFile) { '--releaseNotes', $notesFile } else { @() }
if (-not $KeepReleases -and (Test-Path $releases)) { Remove-Item $releases -Recurse -Force }
# The pack id is also the install folder under %LocalAppData%. It must differ from the data folder "UnderMyDesk",
# because uninstalling deletes the install folder.
vpk pack `
    --packId UnderMyDesk.App `
    --runtime win-x64 `
    --packVersion $Version `
    --packTitle 'Under My Desk' `
    --packAuthors $authors `
    --packDir $publish `
    --mainExe UnderMyDesk.exe `
    --icon (Join-Path $app 'Assets/UnderMyDesk.ico') `
    --splashImage (Join-Path $PSScriptRoot 'splash.png') `
    --splashProgressColor '#FFFFFF' `
    --shortcuts StartMenuRoot `
    --outputDir $releases `
    $notes
if ($LASTEXITCODE) { throw 'vpk pack failed' }

Get-ChildItem $releases | Format-Table Name, Length
