# Packing and releasing

This page is for the maintainer: it covers the installer, the preview builds, the releases and the picture in the README. To build and test the app, see [Build from source](../CONTRIBUTING.md#build-from-source).

## Installer

```
./build/pack.ps1
```

The script publishes a self-contained build to `artifacts/publish/` (a folder of files rather than one exe, since Velopack builds its update deltas file by file) and packs it with [Velopack](https://velopack.io). It installs the `vpk` tool when it is missing, in the same version as the Velopack package the app uses. `artifacts/releases/` then holds `UnderMyDesk.App-win-Setup.exe`, the full update package, the portable `UnderMyDesk.App-win-Portable.zip` and the release feed. `-Version` is required, for example `./build/pack.ps1 -Version 1.2.0`, since `Directory.Build.props` only holds `0.0.0-dev`. Pass `-ReleaseNotes <file>` with a Markdown file to put release notes into the package and the app. Running that Setup.exe installs Under My Desk for your user.

While it installs, Setup shows `build/splash.png`. To redraw it, run `python tools/icon/make_splash.py`, which needs Pillow and the Segoe UI fonts.

## Releasing

Under My Desk uses semantic versioning. Nobody edits a version or a changelog by hand: the version and the notes come from the pull requests that were merged.

Each merge to `main` that changes the app builds a preview, such as `1.2.0-next.3`, and publishes it as a GitHub pre-release. The five newest stay published. Older ones go back to drafts, which only the maintainer can see. Installs that turned on Get preview builds pick the new one up.

Once a preview has been tried on a real pad, open Actions > Release > Run workflow on GitHub. By default it releases the commit of the newest published preview. To release an earlier one, paste its commit into the `commit` field. The run:

1. works out the version and the notes, and lists both in the run summary, together with the pull requests that have no notes
2. builds, tests and packs that commit, with a delta against the previous stable release
3. publishes "Under My Desk X.Y.Z" as the latest release, with the notes as its text, and deletes the previews it replaces
4. starts a new preview when the app changed on `main` since the commit it released

The notes are the `## Release notes` sections of the merged pull requests since the last stable release, in merge order. A pull request without notes stays out. If none has notes, there is nothing to release and the run stops. The version starts from the last stable release. Any pull request with notes and a `!` in its title gives the next major version, otherwise a `feat` gives the next minor one, and otherwise it is a patch. Within a cycle the version never goes down: if a reverted `feat` would lower it, the version stays at the highest one a preview already used. [ADR 1](adr/0001-previews-and-releases.md) has the reasons.

To fix notes, edit the description of the pull request and run Release again. The run reads the descriptions when it starts.

If a run fails before the release is published, run it again. It works out the same version and deletes and rebuilds a leftover draft. If a tag for the version sits on another commit, the run says which one to delete. If the clean-up job fails after the release is out, use "Re-run failed jobs" on that run. Running the whole workflow again would stop before building, since the new release is now the base.

A preview can come out while a run is building, from a merge that came in just before. If that preview has a higher version, for example `1.2.0-next.6` while the run builds `1.1.1`, the run stops before tagging. Run Release again. By default it releases that preview. A preview run checks the other way. If it finds a stable release above the one it counted from, such as `1.1.1` while it builds `1.2.0-next.6`, it deletes its draft and tag and stops before publishing. The release's Back to previews step, or the next merge, builds a new preview. The two checks leave a window of only a few seconds.

If you cancel a run before its release is published, users get nothing: the release stays a draft until the run's last step makes it public. The run may already have pushed the version's tag. The next run on the same commit reuses it. Until that release is out, preview runs find the tag and drop their builds. If you cancel the clean-up job, re-run that job on its own.

## Screenshots

The top of the README shows Today and the overlay, from images under `docs/images/` in a light and a dark version each. Before a release, or after a change to Today or the overlay, render them again and commit them:

```
./tools/screenshots.ps1
```

The script runs the `Screenshots` tests of the smoke test project, which every other test run skips. They lay out Today and the overlay with made-up walks and a made-up pad address, and save each one at 1.5 times its size, so the images stay sharp on scaled screens. A test fails when an image reaches 200 KB. Today shows the date of the run, so every run changes both Today images. If the sample walks change, update the alt texts in the README, since they quote the numbers.
