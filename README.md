# Under My Desk

[![CI](https://github.com/hoferan/under-my-desk/actions/workflows/ci.yml/badge.svg)](https://github.com/hoferan/under-my-desk/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/hoferan/under-my-desk)](https://github.com/hoferan/under-my-desk/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/hoferan/under-my-desk/total)](https://github.com/hoferan/under-my-desk/releases)
[![License: MIT](https://img.shields.io/github/license/hoferan/under-my-desk)](LICENSE)

A tracker for your walking pad.

<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/today-dark.png">
    <img src="docs/images/today-light.png" width="600" alt="The Today page during a walk. A ring shows 7,850 of 10,000 steps and the pad reports 3.5 km/h. A strip of the day marks three walks and a flag at the goal, with about 23 minutes of walking to go. Tiles below show 1:24:00, 4.76 km, 7,850 steps and 236 kcal for the day, and a table lists the three walks.">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/overlay-dark.png">
    <img src="docs/images/overlay-light.png" width="183" alt="The overlay, opened: 7,850 steps today at 3.5 km/h, 2,150 to go, and this walk's 22 minutes, 1.25 km and 63 kcal, with the pad's name and buttons to pin, hide and open the app.">
  </picture>
</p>

Under My Desk is a Windows tray app that reads a walking pad over Bluetooth LE. It shows live data in a small overlay and stores each walk in a local SQLite database. The main window has Today, History (week and month, CSV export; click a day to see and delete its walks) and Settings views, and toasts announce each saved walk and the daily step goal. Clicking one of these toasts opens Today.

Distance and speed show in kilometres or miles, and energy in kcal, kJ or beers. On the first start the country set under Windows Settings > Time & language > Language & region picks kilometres or miles; the welcome screen and Settings change both. The database and the CSV export always use km and kcal.

The app follows the Windows light or dark app mode. Under Appearance in Settings you can keep it light or dark instead.

## What it looks like

History shows your steps for each day of a week or a month, against your goal. Settings holds the goal, the overlay, the units, the appearance and your pads. The welcome screen finds your pad on the first start.

<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/history-dark.png">
    <img src="docs/images/history-light.png" width="400" alt="History for a week from Monday to Sunday: a bar for each day's steps against a dashed goal line at 10,000, three days over the goal and Saturday without a walk. Tiles below show 49,950 steps, 26.5 km and 7 h 48 min for the week, and 8,325 steps per walking day.">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-dark.png">
    <img src="docs/images/settings-light.png" width="400" alt="Settings: the daily step goal of 10,000, switches for Start with Windows, Open the window at start and Show overlay, the appearance set to System, and the units, kilometres and kcal.">
  </picture>
</p>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/welcome-dark.png">
  <img src="docs/images/welcome-light.png" width="280" alt="The welcome screen, step 1 of 2: a list of the walking pads nearby, with the UREVO SpaceWalk E3S selected, and the buttons Scan again, Skip for now and Next.">
</picture>

## Install

Download `UnderMyDesk.App-win-Setup.exe` from the latest release on [GitHub Releases](https://github.com/hoferan/under-my-desk/releases/latest) and run it. Setup installs for your Windows user only, without admin rights, into `%LOCALAPPDATA%\UnderMyDesk.App\`. It adds Under My Desk to the Start menu and to Installed apps, then starts it.

The builds are not code-signed, so SmartScreen may say "Windows protected your PC". Click More info, then Run anyway.

To uninstall, use Settings > Apps > Installed apps. Uninstalling removes the app and its autostart entry. Your walks and settings in `%LOCALAPPDATA%\UnderMyDesk\` stay, and a later install picks them up again.

To run Under My Desk without installing it, download `UnderMyDesk.App-win-Portable.zip` from the same release, unzip it into a folder of your choice and start `UnderMyDesk.exe` there. This copy updates itself in that folder and keeps its data in the same place as the installed app. Start with Windows points at the folder too, so switch it off in Settings before you delete the folder.

### Requirements

- Windows 10 (19041 or later) or Windows 11
- Bluetooth LE

## First run

On the first start a welcome screen sets up the app in two steps. It shows only once, whether you finish it or skip it.

The first step lists the walking pads nearby. Close the pad's phone app first, because some pads, like the UREVO this app was tested with, accept only one Bluetooth connection at a time. Choose your pad and click Next. The app remembers its address and from then on connects only when that pad advertises, since connecting can wake a sleeping pad.

The second step sets your daily step goal, whether the app starts with Windows, whether it shows the overlay, the units and the appearance. The appearance changes as soon as you pick it. Start walking saves everything and opens the main window.

Skip for now, or closing the welcome screen, keeps the default settings and starts without a pad. The main window then opens on Settings > Pads, where you can add one when it's nearby.

With a pad at home and another at the office, add the second one under Settings > Pads and give each a name, such as "Home office" and "Office". The app connects to whichever of your pads is awake, and each walk records the pad it was on.

On later starts the app opens in the tray only. Turn on Settings > Open the window at start to see the main window as well. It opens where you left it, maximised or not.

Closing the main window keeps the app running in the tray, and the first time a toast says so. Quit it from the tray menu.

The app allows one instance. Starting it again brings the running one to the front.

## Updates

The installed app, like the portable copy, looks for a new release on GitHub 30 seconds after it starts and then every 12 hours. It downloads a new version in the background and doesn't restart while you use it. When the download is done, a toast says so, and clicking it opens Settings > About. Until you restart, a bar at the top of the main window and a "Restart to update" item in the tray menu show that the update is waiting. What's new on that bar shows what the update brings. After the update, a bar in the main window offers the notes of the new version once, and Settings > About shows them at any time. Restart into the new version from any of these places, or quit Under My Desk from the tray and the update installs on the way out. If you sign out or shut down Windows instead, the update installs the next time the app starts, which adds a second or two before tracking begins. A walk in progress is saved before the restart and continues afterwards. The app keeps checking while an update waits, and a newer release replaces the waiting one.

Builds from source do not update themselves.

### Preview builds

Every change merged to `main` that touches the app gets a preview build, published as a pre-release on GitHub. Installs ignore previews unless you turn on Settings > About > Get preview builds. It is off by default, and previews may have bugs. With it on, the app installs a new build after every merge, before the change is released, and the version reads like `1.2.0-next.3`. Turning it on checks for an update right away. Turning it off takes effect at the next check.

Turning it off never downgrades. The app stays on its preview until a newer stable release comes out, then follows the stable releases again.

### Experimental features

Features that aren't finished can be tried under Settings > Experimental, with a switch for each and one to turn them all on. The group is hidden when there is nothing to try. All of them are off until you turn them on, and each has a link to share feedback.

## Supported devices

Tested with a UREVO SpaceWalk E3S (model URTM028). Under My Desk speaks the protocol of UREVO pads on the FFF0 Bluetooth service, described in [docs/protocols/fff0.md](docs/protocols/fff0.md). Other UREVO pads that use the same protocol will likely work, but none of them have been tried. The picker may also list pads from other makers. If Under My Desk can't read a pad, Settings says so.

To add a pad model or a whole protocol, see [docs/adding-a-pad.md](docs/adding-a-pad.md). It also explains how to capture what a pad sends.

## Data

Everything lives in `%LOCALAPPDATA%\UnderMyDesk\`:

- `undermydesk.db`: walks and samples. A belt that runs for less than a minute without counting a step isn't kept as a walk.
- `settings.json`: your pads (address, advertised name, model, firmware, your name for each), daily goal, overlay position. If the file can't be read, the app starts with defaults and keeps the old file as `settings.json.bad`.
- `undermydesk.log`: log file; start the exe with `--log-frames` to log every frame from the pad

The installer keeps the app itself in a separate folder, `%LOCALAPPDATA%\UnderMyDesk.App\`, so uninstalling never touches this data.

To move your walks to another PC, or to keep a copy, use Back up under Settings > Data. It writes one zip file, named `UnderMyDesk-backup-<date>.zip` unless you change it, with a copy of the database and `settings.json`. On the other PC, Restore asks before it replaces anything. It then saves the walk in progress, puts the backup's walks and settings in place and restarts the app. The replaced files stay in the data folder with `.before-restore` added to their names. A backup made by a newer version of the app can only be restored after updating.

## Contributing

Bug reports, logs from pads that don't work yet, and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to send them and how to build and test the app. [docs/releasing.md](docs/releasing.md) covers the installer, previews and releases. [SECURITY.md](SECURITY.md) explains how to report a vulnerability privately.

## License

Under My Desk is released under the [MIT License](LICENSE). It ships with open source components under their own licenses, listed with their full texts in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). That file also sits next to `UnderMyDesk.exe`, and Settings > About > Licenses opens it. The .NET runtime's own third-party notices are in [DOTNET-THIRD-PARTY-NOTICES.txt](DOTNET-THIRD-PARTY-NOTICES.txt), which ships next to the exe as well.

## Disclaimer

Under My Desk is not affiliated with or endorsed by UREVO or any other walking pad maker. Product names are trademarks of their owners. Under My Desk only reads the data the pad sends over Bluetooth, so that the pad can work with a PC.
