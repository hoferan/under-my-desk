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

The script publishes a self-contained build to `artifacts/publish/` (a folder of files rather than one exe, since Velopack builds its update deltas file by file) and packs it with [Velopack](https://velopack.io). It installs the `vpk` tool when it is missing, in the same version as the Velopack package the app uses. `artifacts/releases/` then holds `UnderMyDesk.App-win-Setup.exe`, the full update package, the portable `UnderMyDesk.App-win-Portable.zip` and the release feed. The version comes from `Directory.Build.props`; pass `-Version 1.2.0` to override it. Pass `-ReleaseNotes <file>` to put release notes into the package; `build/release-notes.ps1` writes them from `CHANGELOG.md`. Running that Setup.exe installs Under My Desk for your user.

While it installs, Setup shows `build/splash.png`. To redraw it, run `python tools/icon/make_splash.py`, which needs Pillow and the Segoe UI fonts.

## Releasing

Under My Desk uses semantic versioning. Changes that people will notice go into [CHANGELOG.md](CHANGELOG.md) under `## Unreleased` as they are made. To release:

1. In `CHANGELOG.md`, rename `## Unreleased` to `## X.Y.Z (YYYY-MM-DD)` and add a new, empty `## Unreleased` above it.
2. Set `<Version>` in `Directory.Build.props` to the new version and open a pull request with both files.
3. Once it is merged, tag the merge commit `vX.Y.Z` (for example `v1.2.0`) and push the tag.

The Prepare release workflow does steps 1 and 2. Start it from the Actions tab and enter the version. It stops when the version isn't higher than `<Version>` or when Unreleased is empty. Otherwise it opens the pull request "chore: release X.Y.Z" with the notes in its description and starts CI on it. The workflow needs "Allow GitHub Actions to create and approve pull requests" under Settings > Actions > General. To make the same change locally, run `./build/prepare-release.ps1 -Version X.Y.Z`.

The release workflow takes the version from the tag, builds and tests, packs the installer with a delta against the previous release and publishes the GitHub release "Under My Desk X.Y.Z". The version's section of the changelog becomes the text of the release. It also goes into the package, and the app shows it before restarting into the update. A tag with a suffix such as `v1.3.0-beta.1` becomes a pre-release, which installed apps ignore. It needs a section of its own, such as `## 1.3.0-beta.1 (2027-02-01)`.

The workflow stops before building when the tag and `<Version>` differ, or when the changelog has no notes for the version. To check the notes before you tag, run `./build/release-notes.ps1 -Version X.Y.Z -OutFile artifacts/release-notes.md`. If a run fails after the GitHub release for the tag exists, delete that release on GitHub before you re-run the workflow.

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
