# Contributing

Thanks for taking the time. Under My Desk is a small project kept by one maintainer, [@hoferan](https://github.com/hoferan), who reviews and merges every change.

## Issues

- For a bug, use the bug report form. Say which pad you use and add the lines from `undermydesk.log` around the problem. Settings > Open data folder opens the log.
- For a pad that doesn't work yet, use the pad support form and attach a log made with `--log-frames`. [docs/adding-a-pad.md](docs/adding-a-pad.md) explains how.
- For an idea, use the feature request form. Describe what you're trying to do as well as the feature you have in mind.
- Report security problems privately, as [SECURITY.md](SECURITY.md) describes, and not in an issue.

## Build from source

You need Windows 10 (19041 or later) or Windows 11 and the .NET 8 SDK. `global.json` asks for 8.0.400 or a later 8.0 SDK.

```
dotnet build UnderMyDesk.sln
dotnet test
```

A build from source reports the version `0.0.0-dev`. The real versions come from the release workflows. Builds from source never update themselves.

The solution tests cover Core and Data and run on any OS. The WPF smoke tests live in a separate project outside the solution and need Windows:

```
dotnet test tests/UnderMyDesk.App.SmokeTests
```

They create every window and view, plus the tray menu, in the light and the dark theme and lay them out. A XAML error that only shows up at runtime then fails a test before it can crash the app on start. The tests use temporary folders and never touch `%LOCALAPPDATA%\UnderMyDesk`.

The same project renders the picture at the top of the README. [docs/releasing.md](docs/releasing.md#screenshots) explains when and how.

### Single-file exe

```
dotnet publish src/UnderMyDesk.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

This produces a single `UnderMyDesk.exe`, about 80 MB, under `src/UnderMyDesk.App/bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/`, with `LICENSE` and the two notice files next to it. The SQLite native library is bundled in the exe. It runs from any folder and keeps its data in the same place as the installed app, but it never updates itself. For a portable copy that does, use `UnderMyDesk.App-win-Portable.zip` from a release.

To build the installer, see [docs/releasing.md](docs/releasing.md#installer).

## Pull requests

For anything bigger than a small fix, open an issue first, so we can agree on the approach before you put in the work.

1. Fork the repository and create a branch from `main`.
2. Build and test as described under [Build from source](#build-from-source). Before you push, run:

   ```powershell
   dotnet build UnderMyDesk.sln -c Release -warnaserror
   dotnet test UnderMyDesk.sln -c Release --no-build
   dotnet test tests/UnderMyDesk.App.SmokeTests -c Release
   ```

   The smoke tests are not in the solution. They open real WPF windows and the overlay on your screen for about a minute.
3. Add tests for what you change. Logic goes into `UnderMyDesk.Core` with unit tests where it can. The views get smoke tests.
4. Open the pull request against `main` and fill in the template. Give it a Conventional Commits title, and write release notes when people will notice the change. See [Titles and release notes](#titles-and-release-notes). CI runs the same build and tests on Windows.

The maintainer squashes each pull request into one commit when merging it, with the pull request title as its message. Your commit messages on the branch can be anything.

### Style

- Follow the style of the code around your change. The build treats warnings as errors.
- Text in the app is short, plain English. Units come after the value ("1.28 km"). Look at the existing views for the tone.
- The app follows the Windows light and dark mode. Check new views in both, and at the smallest window width of 760 px.

### Titles and release notes

The title of the pull request is a [Conventional Commit](https://www.conventionalcommits.org/): `type(scope)!: subject`, for example `fix(app): keep the overlay inside the screen`. The type is one of `feat`, `fix`, `perf`, `refactor`, `docs`, `test`, `ci`, `build`, `chore`, `style` or `revert`. The scope is optional. A `!` before the colon marks a breaking change. A check on the pull request fails until the title fits.

The version of the next release comes from these titles. A `!` gives a major version, a `feat` a minor one, and anything else a patch. Only pull requests with release notes count.

The notes are the `## Release notes` section of the description. Write for someone who walks on a pad: what they can do now, or what works again. Leave the section empty when people won't notice the change, such as a refactoring, tests or CI. That pull request then stays out of the release notes and doesn't raise the version. The app shows the notes in What's new, so keep to the Markdown it understands:

- `### ` subheadings, paragraphs and `- ` bullets, one level deep
- `**bold**`, `` `code` `` and links to `https://` addresses

Anything else shows as plain text.

To drop a change that isn't released yet, revert it and empty the notes of the original pull request. Reverting something that is already released is a `fix:` with notes. If you forgot the notes, edit the description. The release reads the descriptions when it runs.

Merges to `main` produce preview builds, and the maintainer publishes a stable release by hand. [docs/releasing.md](docs/releasing.md#releasing) has the steps.

### Feature flags

Work that isn't ready for everyone lands on `main` behind a flag. To add one, append a `FeatureFlag` to the list in `FeatureFlags.All` in `UnderMyDesk.Core`, and have the feature ask `Features.IsOn(id)` (the service in `UnderMyDesk.App/Services`) before it runs. A flag has:

- an id in kebab-case, which Settings stores, so it never changes once a build has shipped with it
- a title and a one-line description, which Settings shows. If a switch only takes effect after a restart, say so in the description.
- a stage, `InDevelopment` or `Experimental`

An `InDevelopment` flag shows in Settings > Experimental only in preview builds and builds from source. An `Experimental` flag shows in every build. Both are off until the user turns them on, with the flag's own switch or the one for all features. A released feature loses its flag and the code just runs.

The stages are pull requests, and each says what to write as notes:

| Pull request | Release notes |
|---|---|
| Add the flag and work on the feature in `InDevelopment` | None |
| Move it to `Experimental` | `feat`, with notes such as "Try the weekly summary in Settings > Experimental" |
| Change or fix it while it is `Experimental` | Notes that name the feature, such as "Weekly summary (experimental): the week now starts on Monday." |
| Remove the flag | `feat`, with notes |

### Adding a pad

Most pad support needs no changes in the app project. [docs/adding-a-pad.md](docs/adding-a-pad.md) walks through a new model on a known protocol and a whole new protocol.

## License

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE) of this project.

## Code of conduct

This project follows the [code of conduct](CODE_OF_CONDUCT.md).
