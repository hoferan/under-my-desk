# Works out the next version and the release notes from the pull requests merged since
# the last stable release. Fetches the data with git and gh; the decisions live in Release.psm1.
param(
    [Parameter(Mandatory)][ValidateSet('preview', 'stable')][string]$Mode,
    [Parameter(Mandatory)][string]$Commit,
    [Parameter(Mandatory)][string]$Repo,
    [Parameter(Mandatory)][string]$OutDir
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Import-Module (Join-Path $PSScriptRoot 'Release.psm1') -Force

function Get-Releases {
    $json = gh release list --repo $Repo --limit 100 --json tagName,isDraft,isPrerelease
    return @($json | ConvertFrom-Json)
}

function Get-CommitPrs {
    param([string]$Sha)
    # GitHub answers 404 or 422 for a commit it does not know, such as a local one. That
    # means "no PR". Any other failure is real and stops the script.
    $previous = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
    try {
        $output = gh api "repos/$Repo/commits/$Sha/pulls" 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally {
        $PSNativeCommandUseErrorActionPreference = $previous
    }
    $text = ($output | ForEach-Object { "$_" }) -join "`n"
    if ($exitCode -eq 0) { return @($text | ConvertFrom-Json) }
    if ($text -match 'HTTP (404|422)') { return @() }
    throw "gh api commits/$Sha/pulls failed: $text"
}

function Write-Utf8Lf {
    param([string]$Path, [string]$Text)
    [System.IO.File]::WriteAllText($Path, ($Text -replace "`r`n", "`n"), [System.Text.UTF8Encoding]::new($false))
}

# Base: the highest stable release.
$releases = Get-Releases
$stable = @($releases | Where-Object { -not $_.isDraft -and -not $_.isPrerelease -and $_.tagName -match '^v\d+\.\d+\.\d+$' })
if ($stable.Count -eq 0) { throw "No stable release found in $Repo." }
$base = ($stable | ForEach-Object { $_.tagName.Substring(1) } | Sort-Object -Property @{ Expression = { [version]$_ } } -Descending | Select-Object -First 1)
$baseTag = "v$base"

# Previews of this cycle, drafts included, so the version never goes back.
$previewVersions = @($releases |
    Where-Object { $_.tagName -match '^v\d+\.\d+\.\d+-next\.\d+$' } |
    ForEach-Object { $_.tagName.Substring(1) } |
    Where-Object { (Compare-SemVer -A $_ -B $base) -gt 0 })

# Walk the commits since the base and find the pull request behind each one.
$shas = @(git rev-list --reverse "$baseTag..$Commit")
$prs = [System.Collections.Generic.List[object]]::new()
$withoutPr = [System.Collections.Generic.List[string]]::new()
foreach ($sha in $shas) {
    $pull = Select-MergedPr -Sha $sha -Pulls @(Get-CommitPrs -Sha $sha)
    if (-not $pull) {
        $withoutPr.Add($sha)
        continue
    }
    $detail = gh api "repos/$Repo/pulls/$($pull.number)" | ConvertFrom-Json
    $prs.Add((ConvertTo-ReleasePr -Pr ([pscustomobject]@{
                    Number = $detail.number
                    Title  = $detail.title
                    Body   = $detail.body
                    Author = $detail.user.login
                })))
}
$prList = $prs.ToArray()
$count = $shas.Count

$next = Get-NextStableVersion -Base $base -Prs $prList -PreviewVersions $previewVersions
$stableNotes = Get-StableNotes -Prs $prList
if ($Mode -eq 'preview') {
    $version = "$next-next.$count"
    $notes = Get-PreviewNotes -Prs $prList -BaseTag $baseTag
}
else {
    $version = $next
    $notes = $stableNotes
}

# Summary for the job page.
$summary = "# Release $version`n`n$notes`n`n## PRs without notes`n`n"
$noNotes = @($prList | Where-Object { -not $_.Notes })
if ($noNotes.Count -gt 0) { $summary += (($noNotes | ForEach-Object { "- $($_.Title) (#$($_.Number))" }) -join "`n") + "`n" }
else { $summary += "None.`n" }
if ($withoutPr.Count -gt 0) {
    $summary += "`n## Commits without a merged PR`n`n" + (($withoutPr | ForEach-Object { "- $_" }) -join "`n") + "`n"
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$outPath = (Resolve-Path -LiteralPath $OutDir).Path
Write-Utf8Lf -Path (Join-Path $outPath 'release-notes.md') -Text $notes
Write-Utf8Lf -Path (Join-Path $outPath 'release-summary.md') -Text $summary

$outputs = @(
    "version=$version"
    "tag=v$version"
    "base=$baseTag"
    "has_notes=$(([bool]$stableNotes).ToString().ToLowerInvariant())"
    "count=$count"
)
$outputs | ForEach-Object { Write-Host $_ }
if ($env:GITHUB_OUTPUT) {
    [System.IO.File]::AppendAllText($env:GITHUB_OUTPUT, (($outputs -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false))
}
