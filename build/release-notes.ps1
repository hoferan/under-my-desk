<#
.SYNOPSIS
Writes the release notes of one version from CHANGELOG.md to a file.

.DESCRIPTION
Finds the section headed "## <Version>" and writes its body, without the heading and the blank lines around it, to
OutFile. The section ends at the next "## " heading. Fails when the section is missing or holds nothing, so no
release goes out without notes. The app finds sections by the same rules, in Changelog.Section in UnderMyDesk.Core.

.PARAMETER Version
SemVer version such as 1.2.0, or Unreleased.

.PARAMETER OutFile
The file to write, as UTF-8. Its folder is created when missing.

.PARAMETER Changelog
Defaults to CHANGELOG.md in the repository root.
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutFile,
    [string]$Changelog = (Join-Path (Split-Path -Parent $PSScriptRoot) 'CHANGELOG.md')
)

$ErrorActionPreference = 'Stop'

$lines = @((Get-Content -LiteralPath $Changelog -Raw -Encoding utf8) -replace "`r`n", "`n" -split "`n" |
    ForEach-Object { $_.TrimEnd() })

$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    # -eq ignores case, like the app does for "Unreleased".
    if ($lines[$i] -match '^##\s+(\S+)' -and $Matches[1] -eq $Version) {
        $start = $i
        break
    }
}
if ($start -lt 0) {
    throw "CHANGELOG.md has no section for $Version. Rename '## Unreleased' to '## $Version (yyyy-MM-dd)' and add an empty '## Unreleased' above it."
}

$end = $start + 1
while ($end -lt $lines.Count -and $lines[$end] -notmatch '^#{1,2}\s') { $end++ }
$body = if ($end -gt $start + 1) { ($lines[($start + 1)..($end - 1)] -join "`n").Trim([char[]]"`r`n `t") } else { '' }
if (-not $body) {
    throw "The section for $Version in CHANGELOG.md is empty. Add what changed for people who use the app."
}

$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutFile)
$folder = Split-Path -Parent $path
if ($folder) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
[IO.File]::WriteAllText($path, $body + "`n", [Text.UTF8Encoding]::new($false))
Write-Host "Wrote the notes for $Version to $path"
