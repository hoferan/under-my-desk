# Release decisions as pure functions: no network, no git. The scripts and workflows
# fetch the data and call these.
Set-StrictMode -Version Latest

$script:TitlePattern = '^(?<type>feat|fix|perf|refactor|docs|test|ci|build|chore|style|revert)(\([a-z0-9-]+\))?(?<bang>!)?: \S'
$script:DependencyNote = 'Updated the libraries the app uses.'

function Test-PrTitle {
    param([AllowEmptyString()][string]$Title)
    if ($Title -cmatch $script:TitlePattern) { return $null }
    return "The title must look like 'type: summary' or 'type(scope)!: summary', with a lowercase type of " +
        'feat, fix, perf, refactor, docs, test, ci, build, chore, style or revert.'
}

function Get-NotesFromBody {
    param([AllowNull()][AllowEmptyString()][string]$Body)
    if ([string]::IsNullOrEmpty($Body)) { return '' }
    $text = $Body -replace "`r`n", "`n"
    # Comments go first so a "## " inside one cannot end the section.
    $text = [regex]::Replace($text, '(?s)<!--.*?-->', '')
    $heading = [regex]::Match($text, '(?im)^##[ \t]+release notes[ \t]*$')
    if (-not $heading.Success) { return '' }
    $rest = $text.Substring($heading.Index + $heading.Length)
    $next = [regex]::Match($rest, '(?m)^## ')
    if ($next.Success) { $rest = $rest.Substring(0, $next.Index) }
    # A removed comment leaves empty lines behind; keep one blank line between paragraphs.
    $rest = [regex]::Replace($rest, "\n{3,}", "`n`n")
    return $rest.Trim()
}

function ConvertTo-ReleasePr {
    param([Parameter(Mandatory)][object]$Pr)
    $type = ''
    $breaking = $false
    $match = [regex]::Match($Pr.Title, $script:TitlePattern)
    if ($match.Success) {
        $type = $match.Groups['type'].Value
        $breaking = $match.Groups['bang'].Success
    }
    $notes = Get-NotesFromBody -Body $Pr.Body
    $isDependency = $false
    if ($Pr.Author -eq 'dependabot[bot]' -and $Pr.Title.StartsWith('fix(deps)')) {
        $notes = $script:DependencyNote
        $isDependency = $true
    }
    [pscustomobject]@{
        Number           = [int]$Pr.Number
        Title            = $Pr.Title
        Type             = $type
        Breaking         = $breaking
        Notes            = $notes
        IsDependencyNote = $isDependency
    }
}

function Select-MergedPr {
    param([string]$Sha, [object[]]$Pulls)
    $found = @($Pulls | Where-Object { $_.merge_commit_sha -eq $Sha -and $_.merged_at }) | Select-Object -First 1
    return $found
}

function Get-VersionParts {
    # Returns the core as three numbers and the pre-release as a string array.
    param([string]$Version)
    $clean = ($Version -split '\+')[0]
    $dash = $clean.IndexOf('-')
    $core = if ($dash -ge 0) { $clean.Substring(0, $dash) } else { $clean }
    $pre = if ($dash -ge 0) { $clean.Substring($dash + 1).Split('.') } else { @() }
    $numbers = $core.Split('.')
    if ($numbers.Count -ne 3 -or ($numbers | Where-Object { $_ -notmatch '^\d+$' }) -or ($pre | Where-Object { $_.Length -eq 0 })) {
        throw "Not a semantic version: '$Version'"
    }
    [pscustomobject]@{ Core = @($numbers | ForEach-Object { [bigint]$_ }); Pre = @($pre) }
}

function Compare-SemVer {
    # Same ordering as WhatsNewNotice.Compare in UnderMyDesk.Core.
    param([Parameter(Mandatory)][string]$A, [Parameter(Mandatory)][string]$B)
    $left = Get-VersionParts $A
    $right = Get-VersionParts $B
    for ($i = 0; $i -lt 3; $i++) {
        $order = $left.Core[$i].CompareTo($right.Core[$i])
        if ($order -ne 0) { return [math]::Sign($order) }
    }
    if ($left.Pre.Count -eq 0 -or $right.Pre.Count -eq 0) {
        return [int]($left.Pre.Count -eq 0) - [int]($right.Pre.Count -eq 0)
    }
    $shared = [math]::Min($left.Pre.Count, $right.Pre.Count)
    for ($i = 0; $i -lt $shared; $i++) {
        $x = $left.Pre[$i]
        $y = $right.Pre[$i]
        $numX = $x -match '^\d+$'
        $numY = $y -match '^\d+$'
        if ($numX -and $numY) { $order = ([bigint]$x).CompareTo([bigint]$y) }
        elseif ($numX -ne $numY) { $order = if ($numX) { -1 } else { 1 } }
        else { $order = [string]::CompareOrdinal($x, $y) }
        if ($order -ne 0) { return [math]::Sign($order) }
    }
    return [math]::Sign($left.Pre.Count.CompareTo($right.Pre.Count))
}

function Get-NextStableVersion {
    param([string]$Base, [object[]]$Prs, [string[]]$PreviewVersions)
    $core = (Get-VersionParts $Base).Core
    $withNotes = @($Prs | Where-Object { $_.Notes })
    if (@($withNotes | Where-Object { $_.Breaking }).Count -gt 0) {
        $next = "$($core[0] + 1).0.0"
    }
    elseif (@($withNotes | Where-Object { $_.Type -eq 'feat' }).Count -gt 0) {
        $next = "$($core[0]).$($core[1] + 1).0"
    }
    else {
        $next = "$($core[0]).$($core[1]).$($core[2] + 1)"
    }
    return Get-CycleVersion -Version $next -PreviewVersions $PreviewVersions
}

function Select-CyclePreviews {
    # The versions of the X.Y.Z-next.N tags above the stable release $Base. Pass drafts too: a hidden preview
    # still counts toward the version.
    param([string[]]$Tags, [Parameter(Mandatory)][string]$Base)
    return @($Tags |
        Where-Object { $_ -match '^v\d+\.\d+\.\d+-next\.\d+$' } |
        ForEach-Object { $_.Substring(1) } |
        Where-Object { (Compare-SemVer -A $_ -B $Base) -gt 0 })
}

function Get-CycleVersion {
    # The version, or the core of a preview above it, so the version never goes down within a cycle.
    param([Parameter(Mandatory)][string]$Version, [string[]]$PreviewVersions)
    $result = $Version
    foreach ($preview in $PreviewVersions) {
        $previewCore = ($preview -split '[-+]')[0]
        if ((Compare-SemVer -A $previewCore -B $result) -gt 0) {
            $result = $previewCore
        }
    }
    return $result
}

function Get-NewerStable {
    # The highest stable version above $Base, or $null. Pass drafts and bare tags too: a stable run pushes its tag
    # before it uploads the release.
    param([string[]]$Tags, [Parameter(Mandatory)][string]$Base)
    $result = $null
    foreach ($tag in $Tags) {
        if ($tag -notmatch '^v\d+\.\d+\.\d+$') { continue }
        $version = $tag.Substring(1)
        if ((Compare-SemVer -A $version -B ($result ?? $Base)) -gt 0) { $result = $version }
    }
    return $result
}

function Get-StableNotes {
    param([object[]]$Prs)
    $parts = @($Prs | Where-Object { $_.Notes -and -not $_.IsDependencyNote } | ForEach-Object { $_.Notes })
    if (@($Prs | Where-Object { $_.IsDependencyNote }).Count -gt 0) { $parts += $script:DependencyNote }
    return $parts -join "`n`n"
}

function Get-PreviewNotes {
    param([object[]]$Prs, [string]$BaseTag)
    $notes = Get-StableNotes -Prs $Prs
    $list = @($Prs | ForEach-Object { "- $($_.Title) (#$($_.Number))" }) -join "`n"
    $changes = "### All changes since $BaseTag`n`n$list"
    if ($notes) { return "$notes`n`n$changes" }
    return $changes
}

function Select-PreviewsToHide {
    param([string[]]$PublishedPreviews, [int]$Keep = 5)
    $sorted = [System.Collections.Generic.List[string]]::new()
    if ($PublishedPreviews) { $sorted.AddRange([string[]]$PublishedPreviews) }
    $sorted.Sort([Comparison[string]] { param($x, $y) Compare-SemVer -A $x -B $y })
    $excess = $sorted.Count - $Keep
    if ($excess -le 0) { return @() }
    return @($sorted | Select-Object -First $excess)
}

function Select-PreviewsToDelete {
    param([string[]]$Previews, [string]$Stable)
    return @($Previews | Where-Object { (Compare-SemVer -A $_ -B $Stable) -lt 0 })
}

Export-ModuleMember -Function Test-PrTitle, Get-NotesFromBody, ConvertTo-ReleasePr, Select-MergedPr,
Get-NextStableVersion, Select-CyclePreviews, Get-CycleVersion, Get-NewerStable, Get-StableNotes, Get-PreviewNotes,
Compare-SemVer, Select-PreviewsToHide, Select-PreviewsToDelete
