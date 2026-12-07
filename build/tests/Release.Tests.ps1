# Tests for build/Release.psm1. Plain script because only Pester 3.4 is installed here.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Import-Module (Join-Path (Join-Path $PSScriptRoot '..') 'Release.psm1') -Force

$script:passed = 0
$script:failed = 0

function Format-Value($Value) {
    if ($null -eq $Value) { return '<null>' }
    if ($Value -is [array]) { return '[' + (($Value | ForEach-Object { Format-Value $_ }) -join ', ') + ']' }
    if ($Value -is [string]) { return "'" + ($Value -replace "`r", '\r' -replace "`n", '\n') + "'" }
    return [string]$Value
}

function Assert-Equal($Actual, $Expected, $Name) {
    $a = Format-Value $Actual
    $e = Format-Value $Expected
    if ($a -ceq $e) {
        $script:passed++
    }
    else {
        $script:failed++
        Write-Host "FAIL: $Name`n  expected: $e`n  actual:   $a"
    }
}

function New-ReleasePr($Type, $Number, $Notes, [bool]$Breaking = $false) {
    [pscustomobject]@{
        Number = $Number; Title = "${Type}: t"; Type = $Type; Breaking = $Breaking
        Notes = $Notes; IsDependencyNote = $false
    }
}

# Test-PrTitle
foreach ($t in 'feat: add x', 'fix(deps): bump', 'feat(app)!: drop y', 'revert: feat: add x') {
    Assert-Equal (Test-PrTitle -Title $t) $null "valid title '$t'"
}
foreach ($t in 'Feat: x', 'feature: x', 'fix:x', 'fix(App): x', '') {
    $msg = Test-PrTitle -Title $t
    Assert-Equal ($msg -is [string] -and $msg -match 'feat' -and $msg -match 'revert') $true "invalid title '$t'"
}

# Get-NotesFromBody
Assert-Equal (Get-NotesFromBody -Body $null) '' 'null body'
Assert-Equal (Get-NotesFromBody -Body "## What and why`r`n`r`nx`r`n`r`n## Release notes`r`n`r`n<!-- who -->`r`n") '' 'only a comment'
Assert-Equal (Get-NotesFromBody -Body "## release notes  `r`n`r`nThe overlay remembers its place.`r`n`r`n## Other`r`nx") 'The overlay remembers its place.' 'case and trailing spaces'
Assert-Equal (Get-NotesFromBody -Body "## Release notes`r`n`r`n### Fixed`r`n- a`r`n") "### Fixed`n- a" 'keeps headings and lists'
Assert-Equal (Get-NotesFromBody -Body "## Release notes`n`nFirst.`n`n<!-- one`ntwo -->`n`nSecond.`n") "First.`n`nSecond." 'multi-line comment between paragraphs'
Assert-Equal (Get-NotesFromBody -Body "## What`nx") '' 'no notes section'

# Select-MergedPr
$pulls = @(
    [pscustomobject]@{ number = 1; merged_at = $null; merge_commit_sha = 'zzz' },
    [pscustomobject]@{ number = 2; merged_at = '2026-01-01T00:00:00Z'; merge_commit_sha = 'abc' }
)
Assert-Equal (Select-MergedPr -Sha 'abc' -Pulls $pulls).number 2 'merged pull found'
Assert-Equal (Select-MergedPr -Sha 'nope' -Pulls $pulls) $null 'no match'
Assert-Equal (Select-MergedPr -Sha 'zzz' -Pulls $pulls) $null 'open pull ignored'

# ConvertTo-ReleasePr
$pr = ConvertTo-ReleasePr -Pr ([pscustomobject]@{
        Number = 9; Title = 'feat(app)!: drop y'; Body = "## Release notes`nGone."; Author = 'someone'; MergeCommitSha = 'abc' })
Assert-Equal $pr.Type 'feat' 'type'
Assert-Equal $pr.Breaking $true 'breaking'
Assert-Equal $pr.Notes 'Gone.' 'notes from body'
Assert-Equal $pr.IsDependencyNote $false 'not a dependency note'
$dep = ConvertTo-ReleasePr -Pr ([pscustomobject]@{
        Number = 10; Title = 'fix(deps): bump x'; Body = ''; Author = 'dependabot[bot]'; MergeCommitSha = 'def' })
Assert-Equal $dep.Notes 'Updated the libraries the app uses.' 'dependabot note'
Assert-Equal $dep.IsDependencyNote $true 'dependabot flag'
$human = ConvertTo-ReleasePr -Pr ([pscustomobject]@{
        Number = 11; Title = 'fix(deps): bump x'; Body = ''; Author = 'someone'; MergeCommitSha = 'ghi' })
Assert-Equal $human.Notes '' 'human deps PR has no automatic note'

# Get-NextStableVersion
function Get-Next($prs, $previews = @()) { Get-NextStableVersion -Base '1.1.0' -Prs $prs -PreviewVersions $previews }
Assert-Equal (Get-Next @()) '1.1.1' 'no PRs'
Assert-Equal (Get-Next @(New-ReleasePr 'fix' 1 '')) '1.1.1' 'no notes'
Assert-Equal (Get-Next @(New-ReleasePr 'fix' 1 'A.')) '1.1.1' 'fix with notes'
Assert-Equal (Get-Next @((New-ReleasePr 'feat' 1 ''), (New-ReleasePr 'fix' 2 'A.'))) '1.1.1' 'feat without notes'
Assert-Equal (Get-Next @(New-ReleasePr 'feat' 1 'A.')) '1.2.0' 'feat with notes'
Assert-Equal (Get-Next @(New-ReleasePr 'fix' 1 'A.' $true)) '2.0.0' 'breaking with notes'
Assert-Equal (Get-Next @(New-ReleasePr 'fix' 1 'A.') @('1.1.1-next.2', '1.2.0-next.3')) '1.2.0' 'never goes down'
Assert-Equal (Get-Next @(New-ReleasePr 'fix' 1 'A.') @('1.0.5-next.1')) '1.1.1' 'previews below base ignored'

# Select-CyclePreviews
$tags = @('v1.1.0', 'v1.1.1-next.5', 'v1.2.0-next.6', 'v1.0.5-next.1', 'v1.1.0-next.9', 'v1.2.0-rc.1', 'nightly')
Assert-Equal @(Select-CyclePreviews -Tags $tags -Base '1.1.0') @('1.1.1-next.5', '1.2.0-next.6') 'previews above the base'
Assert-Equal @(Select-CyclePreviews -Tags @('v1.1.0') -Base '1.1.0').Count 0 'no previews'
Assert-Equal @(Select-CyclePreviews -Tags @() -Base '1.1.0').Count 0 'no releases'

# Get-CycleVersion
Assert-Equal (Get-CycleVersion -Version '1.1.1' -PreviewVersions @('1.1.1-next.5', '1.2.0-next.6')) '1.2.0' 'a higher preview raises it'
Assert-Equal (Get-CycleVersion -Version '1.2.0' -PreviewVersions @('1.1.1-next.5', '1.2.0-next.6')) '1.2.0' 'same core keeps it'
Assert-Equal (Get-CycleVersion -Version '1.1.1' -PreviewVersions @()) '1.1.1' 'no previews keep it'

# Get-NewerStable
Assert-Equal (Get-NewerStable -Tags @('v1.0.9', 'v1.1.0', 'v1.1.2', 'v1.1.1', 'v1.2.0-next.6') -Base '1.1.0') '1.1.2' 'highest stable above the base'
Assert-Equal (Get-NewerStable -Tags @('v1.1.0', 'v1.0.9', 'v1.2.0-next.6', 'v1.2.0-rc.1', 'v1.2.0^{}', 'nightly') -Base '1.1.0') $null 'only stable tags count'
Assert-Equal (Get-NewerStable -Tags @() -Base '1.1.0') $null 'no tags'

# Get-StableNotes
$prs = @(
    (ConvertTo-ReleasePr -Pr ([pscustomobject]@{ Number = 1; Title = 'fix(deps): a'; Body = ''; Author = 'dependabot[bot]'; MergeCommitSha = 'a' })),
    (New-ReleasePr 'fix' 2 'A.'),
    (ConvertTo-ReleasePr -Pr ([pscustomobject]@{ Number = 3; Title = 'fix(deps): b'; Body = ''; Author = 'dependabot[bot]'; MergeCommitSha = 'b' }))
)
Assert-Equal (Get-StableNotes -Prs $prs) "A.`n`nUpdated the libraries the app uses." 'dependency note once, last'

# Get-PreviewNotes
$p7 = [pscustomobject]@{ Number = 7; Title = 'fix: a'; Type = 'fix'; Breaking = $false; Notes = 'A.'; IsDependencyNote = $false }
$p8 = [pscustomobject]@{ Number = 8; Title = 'ci: b'; Type = 'ci'; Breaking = $false; Notes = ''; IsDependencyNote = $false }
Assert-Equal (Get-PreviewNotes -Prs @($p7, $p8) -BaseTag 'v1.1.0') "A.`n`n### All changes since v1.1.0`n`n- fix: a (#7)`n- ci: b (#8)" 'preview notes'
Assert-Equal (Get-PreviewNotes -Prs @($p8) -BaseTag 'v1.1.0') "### All changes since v1.1.0`n`n- ci: b (#8)" 'preview without notes'

# Compare-SemVer
Assert-Equal (Compare-SemVer -A '1.2.0-next.10' -B '1.2.0-next.9') 1 'numeric identifiers'
Assert-Equal (Compare-SemVer -A '1.2.0' -B '1.2.0-next.9') 1 'release after pre-release'
Assert-Equal (Compare-SemVer -A '1.2.0-next.3' -B '1.1.1-next.5') 1 'core wins'
Assert-Equal (Compare-SemVer -A '1.2.0-next.9' -B '1.2.0-next.10') (-1) 'less'
Assert-Equal (Compare-SemVer -A '1.2.0' -B '1.2.0') 0 'equal'

# Select-PreviewsToHide
$seven = 1..7 | ForEach-Object { "1.2.0-next.$_" }
Assert-Equal @(Select-PreviewsToHide -PublishedPreviews $seven -Keep 5) @('1.2.0-next.1', '1.2.0-next.2') 'hide oldest two'
Assert-Equal @(Select-PreviewsToHide -PublishedPreviews @($seven | Select-Object -Last 3) -Keep 5).Count 0 'nothing to hide'
Assert-Equal @(Select-PreviewsToHide -PublishedPreviews @($seven | Sort-Object { Get-Random }) -Keep 5) @('1.2.0-next.1', '1.2.0-next.2') 'order of input does not matter'

# Select-PreviewsToDelete
Assert-Equal @(Select-PreviewsToDelete -Previews @('1.2.0-next.4', '1.1.1-next.2', '1.2.1-next.1') -Stable '1.2.0') @('1.2.0-next.4', '1.1.1-next.2') 'delete previews below stable'

Write-Host "$script:passed passed, $script:failed failed"
if ($script:failed -gt 0) { exit 1 }
