# Under My Desk

[![CI](https://github.com/hoferan/under-my-desk/actions/workflows/ci.yml/badge.svg)](https://github.com/hoferan/under-my-desk/actions/workflows/ci.yml)

A tracker for your walking pad.

Under My Desk is a Windows tray app that reads a walking pad over Bluetooth LE. It shows live data in a small overlay and stores each walk in a local SQLite database. The main window has Today, History (week and month, CSV export; click a day to see and delete its walks) and Settings views, and toasts announce each saved walk and the daily step goal. Clicking one of these toasts opens Today.

Distance and speed show in kilometres or miles, and energy in kcal, kJ or beers. On the first start the country set under Windows Settings > Time & language > Language & region picks kilometres or miles; the welcome screen and Settings change both. The database and the CSV export always use km and kcal.

The app follows the Windows light or dark app mode. Under Appearance in Settings you can keep it light or dark instead.

## Install

Download `UnderMyDesk.App-win-Setup.exe` from the latest release on [GitHub Releases](https://github.com/hoferan/under-my-desk/releases/latest) and run it. Setup installs for your Windows user only, without admin rights, into `%LOCALAPPDATA%\UnderMyDesk.App\`. It adds Under My Desk to the Start menu and to Installed apps, then starts it.

The builds are not code-signed, so SmartScreen may say "Windows protected your PC". Click More info, then Run anyway.

To uninstall, use Settings > Apps > Installed apps. Uninstalling removes the app and its autostart entry. Your walks and settings in `%LOCALAPPDATA%\UnderMyDesk\` stay, and a later install picks them up again.

To run Under My Desk without installing it, download `UnderMyDesk.App-win-Portable.zip` from the same release, unzip it into a folder of your choice and start `UnderMyDesk.exe` there. This copy updates itself in that folder and keeps its data in the same place as the installed app. Start with Windows points at the folder too, so switch it off in Settings before you delete the folder.

## Updates

The installed app, like the portable copy, looks for a new release on GitHub 30 seconds after it starts and then every 12 hours. It downloads a new version in the background and doesn't restart while you use it. When the download is done, a toast says so, and clicking it opens Settings > About. Until you restart, a bar at the top of the main window and a "Restart to update" item in the tray menu show that the update is waiting. What's new on that bar shows what the update brings. After the update, a bar in the main window offers the notes of the new version once, and Settings > About shows them at any time. Restart into the new version from any of these places, or quit Under My Desk from the tray and the update installs on the way out. If you sign out or shut down Windows instead, the update installs the next time the app starts, which adds a second or two before tracking begins. A walk in progress is saved before the restart and continues afterwards. The app keeps checking while an update waits, and a newer release replaces the waiting one.

Builds from source do not update themselves, and that includes the single-file exe below.

### Preview builds

Every change merged to `main` that touches the app gets a preview build, published as a pre-release on GitHub. Installs ignore previews unless you turn on Settings > About > Get preview builds. It is off by default, and previews may have bugs. With it on, the app installs a new build after every merge, before the change is released, and the version reads like `1.2.0-next.3`. Turning it on checks for an update right away. Turning it off takes effect at the next check.

Turning it off never downgrades. The app stays on its preview until a newer stable release comes out, then follows the stable releases again.

## Supported devices

Tested with a UREVO SpaceWalk E3S (model URTM028). Under My Desk speaks the protocol of UREVO pads on the FFF0 Bluetooth service, described in [docs/protocols/fff0.md](docs/protocols/fff0.md). Other UREVO pads that use the same protocol will likely work, but none of them have been tried. The picker may also list pads from other makers. If Under My Desk can't read a pad, Settings says so.

To add a pad model or a whole protocol, see [docs/adding-a-pad.md](docs/adding-a-pad.md).

## Requirements

- Windows 10 (19041 or later) or Windows 11
- Bluetooth LE
- .NET 8 SDK to build (`global.json` asks for 8.0.400 or a later 8.0 SDK)

## Build from source

```
dotnet build UnderMyDesk.sln
dotnet test
```

A build from source reports the version `0.0.0-dev`. The real versions come from the release workflows.

The solution tests cover Core and Data and run on any OS. The WPF smoke tests live in a separate project outside the solution and need Windows:

```
dotnet test tests/UnderMyDesk.App.SmokeTests
```

They create every window and view, plus the tray menu, in the light and the dark theme and lay them out. A XAML error that only shows up at runtime then fails a test before it can crash the app on start. The tests use temporary folders and never touch `%LOCALAPPDATA%\UnderMyDesk`.

### Single-file exe

```
dotnet publish src/UnderMyDesk.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

This produces a single `UnderMyDesk.exe`, about 80 MB, under `src/UnderMyDesk.App/bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/`, with `LICENSE` and the two notice files next to it. The SQLite native library is bundled in the exe. It runs from any folder and keeps its data in the same place as the installed app, but it never updates itself. For a portable copy that does, use `UnderMyDesk.App-win-Portable.zip` from a release.

### Installer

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

The notes are the `## Release notes` sections of the merged pull requests since the last stable release, in merge order. A pull request without notes stays out. If none has notes, there is nothing to release and the run stops. The version starts from the last stable release. Any pull request with notes and a `!` in its title gives the next major version, otherwise a `feat` gives the next minor one, and otherwise it is a patch. Within a cycle the version never goes down: if a reverted `feat` would lower it, the version stays at the highest one a preview already used. [ADR 1](docs/adr/0001-previews-and-releases.md) has the reasons.

To fix notes, edit the description of the pull request and run Release again. The run reads the descriptions when it starts.

If a run fails before the release is published, run it again. It works out the same version and deletes and rebuilds a leftover draft. If a tag for the version sits on another commit, the run says which one to delete. If the clean-up job fails after the release is out, use "Re-run failed jobs" on that run. Running the whole workflow again would stop before building, since the new release is now the base.

A preview can come out while a run is building, from a merge that came in just before. If that preview has a higher version, for example `1.2.0-next.6` while the run builds `1.1.1`, the run stops before tagging. Run Release again. By default it releases that preview. A preview run checks the other way. If it finds a stable release above the one it counted from, such as `1.1.1` while it builds `1.2.0-next.6`, it deletes its draft and tag and stops before publishing. The release's Back to previews step, or the next merge, builds a new preview. The two checks leave a window of only a few seconds.

If you cancel a run before its release is published, users get nothing: the release stays a draft until the run's last step makes it public. The run may already have pushed the version's tag. The next run on the same commit reuses it. Until that release is out, preview runs find the tag and drop their builds. If you cancel the clean-up job, re-run that job on its own.

## Experimental features

Features that aren't finished land on `main` behind a flag. Settings > Experimental lists them, with a switch for each and one to turn them all on. The group is hidden when there is nothing to list. A flag in development shows only in previews and builds from source. An experimental one shows in every build. All of them are off until you turn them on, and each has a link to share feedback. [CONTRIBUTING.md](CONTRIBUTING.md#feature-flags) explains how to add one.

## First run

On the first start a welcome screen sets up the app in two steps. It shows only once, whether you finish it or skip it.

The first step lists the walking pads nearby. Close the pad's phone app first, because some pads, like the UREVO this app was tested with, accept only one Bluetooth connection at a time. Choose your pad and click Next. The app remembers its address and from then on connects only when that pad advertises, since connecting can wake a sleeping pad.

The second step sets your daily step goal, whether the app starts with Windows, whether it shows the overlay, the units and the appearance. The appearance changes as soon as you pick it. Start walking saves everything and opens the main window.

Skip for now, or closing the welcome screen, keeps the default settings and starts without a pad. The main window then opens on Settings > Pads, where you can add one when it's nearby.

With a pad at home and another at the office, add the second one under Settings > Pads and give each a name, such as "Home office" and "Office". The app connects to whichever of your pads is awake, and each walk records the pad it was on.

On later starts the app opens in the tray only. Turn on Settings > Open the window at start to see the main window as well. It opens where you left it, maximised or not.

Closing the main window keeps the app running in the tray, and the first time a toast says so. Quit it from the tray menu.

The app allows one instance. Starting it again brings the running one to the front.

## Data

Everything lives in `%LOCALAPPDATA%\UnderMyDesk\`:

- `undermydesk.db`: walks and samples. A belt that runs for less than a minute without counting a step isn't kept as a walk.
- `settings.json`: your pads (address, advertised name, model, firmware, your name for each), daily goal, overlay position. If the file can't be read, the app starts with defaults and keeps the old file as `settings.json.bad`.
- `undermydesk.log`: log file; start the exe with `--log-frames` to log every frame from the pad

The installer keeps the app itself in a separate folder, `%LOCALAPPDATA%\UnderMyDesk.App\`, so uninstalling never touches this data.

To move your walks to another PC, or to keep a copy, use Back up under Settings > Data. It writes one zip file, named `UnderMyDesk-backup-<date>.zip` unless you change it, with a copy of the database and `settings.json`. On the other PC, Restore asks before it replaces anything. It then saves the walk in progress, puts the backup's walks and settings in place and restarts the app. The replaced files stay in the data folder with `.before-restore` added to their names. A backup made by a newer version of the app can only be restored after updating.

## Protocols

The FFF0 protocol is described in [docs/protocols/fff0.md](docs/protocols/fff0.md). [docs/adding-a-pad.md](docs/adding-a-pad.md) explains how to support another model or protocol and how to capture what a pad sends.

## Contributing

Bug reports, logs from pads that don't work yet, and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how, and [SECURITY.md](SECURITY.md) how to report a vulnerability privately.

## License

Under My Desk is released under the [MIT License](LICENSE). It ships with open source components under their own licenses, listed with their full texts in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). That file also sits next to `UnderMyDesk.exe`, and Settings > About > Licenses opens it. The .NET runtime's own third-party notices are in [DOTNET-THIRD-PARTY-NOTICES.txt](DOTNET-THIRD-PARTY-NOTICES.txt), which ships next to the exe as well.

## Disclaimer

Under My Desk is not affiliated with or endorsed by UREVO or any other walking pad maker. Product names are trademarks of their owners. Under My Desk only reads the data the pad sends over Bluetooth, so that the pad can work with a PC.
