<#
.SYNOPSIS
Renders the picture at the top of the README into docs/images.

.DESCRIPTION
Runs the Screenshots tests of the smoke test project, which are skipped in every other run. They lay out Today and
the overlay with made-up walks, in the light and the dark theme, and save each as a PNG. The main window opens
off-screen. The overlay shows near the top left of the screen for a second or so. Run it before a release, or after
changing Today or the overlay, and commit the images.

The script sits in tools/ rather than build/, because a change under build/ publishes a preview build.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$images = Join-Path $root 'docs/images'

$env:UNDERMYDESK_SCREENSHOTS = $images
try {
    # Any version other than 0.0.0-dev keeps "[DEV]" out of the title bar.
    dotnet test (Join-Path $root 'tests/UnderMyDesk.App.SmokeTests') -c Release -p:Version=1.0.0 `
        --filter 'FullyQualifiedName~UnderMyDesk.App.SmokeTests.Screenshots'
    if ($LASTEXITCODE -ne 0) { throw "The screenshot tests failed." }
}
finally {
    Remove-Item Env:UNDERMYDESK_SCREENSHOTS
}

Get-ChildItem $images -Filter *.png | Sort-Object Name |
    Format-Table Name, @{ Name = 'KB'; Expression = { [math]::Round($_.Length / 1KB) } } -AutoSize
