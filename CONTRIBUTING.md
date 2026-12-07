# Contributing

Thanks for taking the time. Under My Desk is a small project kept by one maintainer, [@hoferan](https://github.com/hoferan), who reviews and merges every change.

## Issues

- For a bug, use the bug report form. Say which pad you use and add the lines from `undermydesk.log` around the problem. Settings > Open data folder opens the log.
- For a pad that doesn't work yet, use the pad support form and attach a log made with `--log-frames`. [docs/adding-a-pad.md](docs/adding-a-pad.md) explains how.
- For an idea, use the feature request form. Describe what you're trying to do as well as the feature you have in mind.
- Report security problems privately, as [SECURITY.md](SECURITY.md) describes, and not in an issue.

## Pull requests

For anything bigger than a small fix, open an issue first, so we can agree on the approach before you put in the work.

1. Fork the repository and create a branch from `main`.
2. Build and test as described under [Build from source](README.md#build-from-source). Before you push, run:

   ```powershell
   dotnet build UnderMyDesk.sln -c Release -warnaserror
   dotnet test UnderMyDesk.sln -c Release --no-build
   dotnet test tests/UnderMyDesk.App.SmokeTests -c Release
   ```

   The smoke tests are not in the solution. They open real WPF windows and the overlay on your screen for about a minute.
3. Add tests for what you change. Logic goes into `UnderMyDesk.Core` with unit tests where it can. The views get smoke tests.
4. If people who use the app will notice your change, add a line under `## Unreleased` in [CHANGELOG.md](CHANGELOG.md). See [The changelog](#the-changelog).
5. Write commit messages in the [Conventional Commits](https://www.conventionalcommits.org/) form, for example `fix(app): keep the overlay inside the screen`.
6. Open the pull request against `main` and fill in the template. CI runs the same build and tests on Windows.

The maintainer squashes each pull request into one commit when merging it.

### Style

- Follow the style of the code around your change. The build treats warnings as errors.
- Text in the app is short, plain English. Units come after the value ("1.28 km"). Look at the existing views for the tone.
- The app follows the Windows light and dark mode. Check new views in both, and at the smallest window width of 760 px.

### The changelog

Write for someone who walks on a pad: what they can do now, or what works again. The app shows these notes in What's new, so keep to the Markdown it understands:

- `### ` subheadings, paragraphs and `- ` bullets, one level deep
- `**bold**`, `` `code` `` and links to `https://` addresses

Anything else shows as plain text.

### Adding a pad

Most pad support needs no changes in the app project. [docs/adding-a-pad.md](docs/adding-a-pad.md) walks through a new model on a known protocol and a whole new protocol.

## License

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE) of this project.

## Code of conduct

This project follows the [code of conduct](CODE_OF_CONDUCT.md).
