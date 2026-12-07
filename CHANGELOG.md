# Changelog

What changed in each release of Under My Desk, newest first.

## Unreleased

## 1.1.0 (2026-12-07)

- When an update is ready, the bar at the top of the window has a **What's new** button, so you can see what it brings before you restart. After an update, the window offers the notes once.
- Settings > About links to What's new for the version you run and to the release notes of all versions.

## 1.0.0 (2026-12-07)

The first release of Under My Desk, a Windows tray app that records your walks on a walking pad over Bluetooth LE.

### What it does

- Connects to your pad when it wakes up and saves each walk to a database on your PC. Nothing goes to the cloud.
- Shows steps, speed and your daily goal in a small overlay that stays on top. Hover over it for the walk's time, distance and energy.
- Today shows your progress towards the step goal, the live speed and today's walks. History shows weeks and months, and clicking a day lists its walks, which you can delete.
- Exports all walks to CSV, and backs up or restores your walks and settings in one file.
- Shows kilometres or miles, and kcal, kJ or beers. Numbers, times and the first day of the week follow your Windows region.
- Follows the Windows light or dark mode. Keyboard focus is visible, and controls have names for screen readers.
- Updates itself from GitHub Releases. When an update is ready, a bar in the app and the tray menu offer to restart into it.

### Supported pads

Tested with a UREVO SpaceWalk E3S (URTM028). Other UREVO pads that use the same Bluetooth protocol will likely work but haven't been tried. If yours doesn't, open a pad support issue with a log, as [docs/adding-a-pad.md](https://github.com/hoferan/under-my-desk/blob/main/docs/adding-a-pad.md) describes.
