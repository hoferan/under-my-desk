<!--
Title: a Conventional Commit, such as "feat: weekly summary" or "fix(tray): menu opens on the wrong screen".
Types: feat, fix, perf, refactor, docs, test, ci, build, chore, style, revert. Add ! after the type or scope for a
breaking change. The title becomes the commit on main, and feat or ! in it raises the next version.
-->

## What and why

<!-- What does this change, and why? Link the issue it closes, for example "Closes #12". -->

## Release notes

<!--
For the people who walk on a pad. They read these notes in the app before it updates, and on the GitHub release.
Say what changes for them, in their words.

The app shows "### " subheadings, paragraphs, "- " bullets (one level), **bold**, `code` and https:// links.

Leave this section empty when people won't notice the change, such as a refactoring, tests or CI. A PR without
notes stays out of the release notes and does not raise the version.

For a feature under Settings > Experimental, name the feature, for example
"Weekly summary (experimental): the week now starts on Monday."
-->

## How it was tested

<!-- Which tests you added or ran, and what you checked by hand (light and dark mode, 760 px window, the real pad). -->

- [ ] `dotnet build UnderMyDesk.sln -c Release -warnaserror`
- [ ] `dotnet test UnderMyDesk.sln -c Release --no-build`
- [ ] `dotnet test tests/UnderMyDesk.App.SmokeTests -c Release`
