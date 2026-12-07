<#
.SYNOPSIS
Turns the Unreleased notes into a release: renames the changelog section and sets the version.

.DESCRIPTION
In CHANGELOG.md, renames "## Unreleased" to "## <Version> (<Date>)" and adds a new, empty "## Unreleased" above it.
In Directory.Build.props, sets <Version>. Both files keep their line endings and encoding.

Fails without changing anything when the version is not SemVer, is not higher than the current <Version>, already
has a section in the changelog, or when Unreleased is missing or holds nothing. The Prepare release workflow runs this
script; it also works locally.

.PARAMETER Version
SemVer version such as 1.2.0 or 1.3.0-beta.1.

.PARAMETER Date
The date in the heading, as yyyy-MM-dd. Defaults to today.

.PARAMETER Root
Defaults to the repository root.
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Date = (Get-Date -Format 'yyyy-MM-dd'),
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'

function Read-Text([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $text = [Text.UTF8Encoding]::new($false).GetString($bytes, ($bom ? 3 : 0), $bytes.Length - ($bom ? 3 : 0))
    [pscustomobject]@{ Text = $text; Bom = $bom; NewLine = ($text.Contains("`r`n") ? "`r`n" : "`n") }
}

function Write-Text([string]$Path, $File, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, [Text.UTF8Encoding]::new($File.Bom))
}

if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "$Version is not a version such as 1.2.0" }
if ($Date -notmatch '^\d{4}-\d{2}-\d{2}$') { throw "$Date is not a date such as 2027-01-31" }

$propsPath = Join-Path $Root 'Directory.Build.props'
$changelogPath = Join-Path $Root 'CHANGELOG.md'
$props = Read-Text $propsPath
$changelog = Read-Text $changelogPath

$current = [regex]::Match($props.Text, '<Version>([^<]+)</Version>')
if (-not $current.Success) { throw 'Directory.Build.props has no <Version>' }
if ([semver]$Version -le [semver]$current.Groups[1].Value) {
    throw "$Version is not higher than the current version $($current.Groups[1].Value)"
}

$lines = $changelog.Text -split "`r?`n"
$headings = @($lines | Select-String -Pattern '^##\s+(\S+)' | ForEach-Object { $_.Matches[0].Groups[1].Value })
if ($headings -contains $Version) { throw "CHANGELOG.md already has a section for $Version" }

$start = [array]::FindIndex($lines, [Predicate[string]] { param($l) $l -match '^##\s+Unreleased\s*$' })
if ($start -lt 0) { throw 'CHANGELOG.md has no "## Unreleased" section' }
$end = $start + 1
while ($end -lt $lines.Count -and $lines[$end] -notmatch '^#{1,2}\s') { $end++ }
if (-not (($lines | Select-Object -Skip ($start + 1) -First ($end - $start - 1)) -join '').Trim()) {
    throw 'The Unreleased section of CHANGELOG.md is empty. Add what changed for people who use the app first.'
}

$lines = @($lines | Select-Object -First $start) + '## Unreleased' + '' + "## $Version ($Date)" +
    @($lines | Select-Object -Skip ($start + 1))
Write-Text $changelogPath $changelog ($lines -join $changelog.NewLine)
Write-Text $propsPath $props ($props.Text.Remove($current.Groups[1].Index, $current.Groups[1].Length).Insert($current.Groups[1].Index, $Version))

Write-Host "Prepared $Version ($Date): CHANGELOG.md and Directory.Build.props"
