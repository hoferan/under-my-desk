# Security policy

## Supported versions

Only the latest release gets fixes. The installed app updates itself, so most users run it.

## Reporting a vulnerability

Please don't open a public issue. Report it privately through GitHub instead: on the [Security tab](https://github.com/hoferan/under-my-desk/security) of this repository, click "Report a vulnerability". Only the maintainer sees the report.

Say what an attacker could do, which version you tested, and how to reproduce it. You'll usually hear back within a week. Once a fix is out, the maintainer publishes the advisory and credits you if you want.

## Scope

Under My Desk runs on your PC without admin rights. It reads a walking pad over Bluetooth LE, keeps its data in `%LOCALAPPDATA%\UnderMyDesk`, and talks to the internet only to check GitHub Releases for updates. Reports about these areas are welcome, for example:

- data from a pad, or from a backup file you restore, that crashes the app or makes it run code
- the update check or the update download being tampered with
- files written outside the app's own folders

The builds are not code-signed. That is known and not a vulnerability on its own.
