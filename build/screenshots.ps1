<#
.SYNOPSIS
Renders the README screenshots into docs/images.

.DESCRIPTION
Runs the Screenshots tests of the smoke test project, which are skipped in every other run. They lay out Today, the
overlay, History, Settings and the welcome screen with made-up walks, in the light and the dark theme, and save each as
a PNG. The windows open off-screen for about half a minute. Run it before a release, or after changing a view, and
commit the images that changed.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$images = Join-Path $root 'docs/images'

$env:UNDERMYDESK_SCREENSHOTS = $images
try {
    dotnet test (Join-Path $root 'tests/UnderMyDesk.App.SmokeTests') -c Release `
        --filter 'FullyQualifiedName~UnderMyDesk.App.SmokeTests.Screenshots'
    if ($LASTEXITCODE -ne 0) { throw "The screenshot tests failed." }
}
finally {
    Remove-Item Env:UNDERMYDESK_SCREENSHOTS
}

Get-ChildItem $images -Filter *.png | Sort-Object Name |
    Format-Table Name, @{ Name = 'KB'; Expression = { [math]::Round($_.Length / 1KB) } } -AutoSize
