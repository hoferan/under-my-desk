# 1. Previews on every merge, stable releases on a button

Status: Accepted (2026-12-07)

## Context

Releasing used to take four steps: move `## Unreleased` in `CHANGELOG.md` to a version heading, set `<Version>` in `Directory.Build.props`, merge that, and push a `vX.Y.Z` tag. The tag started the release workflow.

The maintainer wants every merged pull request to be deliverable, and a stable release to be one click that means "I tried this on my pad". CI can't test the Bluetooth hardware, so someone has to walk on a real pad before users get a build. The constraints:

- Only the built-in `GITHUB_TOKEN`. No personal access token, no other secret.
- No workflow commits to `main` or goes around the pull request rule.
- A stable release is never public without notes.
- An install that didn't opt in never gets a preview.

Velopack's `GithubSource` reads only the 10 newest GitHub releases (`releases?per_page=10&page=1`), never a second page. With `prerelease: false` it drops the pre-releases from those 10 and reports nothing when none are left. The number of published previews therefore has to stay small, or installs without previews stop seeing the latest stable release.

## Options considered

1. **A stable release on every merge.** Notes come from the pull requests. No clicks, but every merge asks every user to restart, and nothing reaches users that someone has tried on a real pad. Rejected.
2. **A preview on every merge, a stable release on a button.** One click per stable release. Costs: two kinds of release in the workflows, and a preview switch in the app. Chosen.
3. **Manual releases as before.** Edit the changelog and the version, merge, push a tag, or use a release pull request. Rejected: these are the steps we wanted to remove.

Within option 2, keeping `CHANGELOG.md` would need a bot commit to `main` after each release, which the constraints rule out. The notes come from the pull request descriptions instead.

## Decision

We take option 2.

**Previews.** `preview.yml` runs when a merge to `main` changes what ships. It builds `X.Y.Z-next.N` and publishes it as a GitHub pre-release. `N` is the number of commits since the last stable tag, so it only grows within a cycle. At most 5 previews stay published; older ones go back to drafts, with their tags and assets. Installs follow previews only when "Get preview builds" is on, which it is not by default. A preview run that finds a stable release or tag above the one it counted from deletes its draft and tag and stops before publishing. Together with the matching check in `release.yml`, one of the two runs always sees the other, except within the few seconds between the release run's check and its tag.

**Stable releases.** `release.yml` runs only from a button in the Actions tab (`workflow_dispatch`). It releases the commit of the newest published preview, or the one passed in the optional `commit` input. It builds and tests that commit, packs a delta against the previous stable release, publishes the release as latest and deletes the previews of the cycle. If the app changed on `main` since that commit, it starts a fresh preview. A leftover draft from a failed run is deleted and rebuilt on the next run. A tag whose release is already published stops the run. So does a preview with a higher version that comes out while the run builds; the run stops before it tags anything. Running the whole workflow again after publishing stops before building, so a failed clean-up job is re-run on its own.

**Pull request rules.**

- The title is a Conventional Commit, `type(scope)!: subject`, checked by `pr-rules.yml`. The types are feat, fix, perf, refactor, docs, test, ci, build, chore, style and revert.
- The `## Release notes` section of the description is the notes. A pull request with notes goes into the release notes. One without notes does not, and does not raise the version.
- The version is the bump from the titles of the pull requests that have notes. Any `!` gives the next major version, else any `feat` the next minor, else a patch.
- Dependabot pull requests titled `fix(deps)` count as having the note "Updated the libraries the app uses.", shown once per release.

**The version never goes down within a cycle.** It is the higher of the bump and the highest core version among the previews already published or drafted since the last stable release. A reverted `feat` would otherwise lower the bump from `1.2.0` to `1.1.1`. `vpk pack` would then refuse a version below the newest preview, and installs on `1.2.0-next.3` would have nothing newer to update to. The cost is a minor version for a release that holds only fixes, in this rare case.

**Experimental features** sit behind flags in `UnderMyDesk.Core`. A flag is `InDevelopment` (listed only in previews and source builds) or `Experimental` (listed in every build). Both are off until the user turns them on in Settings > Experimental.

## Consequences

- There is no `CHANGELOG.md` and no `build/release-notes.ps1`. GitHub Releases is the history. Notes are embedded in each build at pack time.
- `Directory.Build.props` holds `0.0.0-dev` for builds from source. `build/pack.ps1` needs `-Version`.
- Forgetting the notes is caught when the maintainer presses Release. The run summary lists the pull requests without notes, and fixing the description fixes the release, because the run reads the descriptions when it starts.
- `vpk download` runs without a token on purpose. A token makes GitHub list drafts, and Velopack reads only the 10 newest releases, so drafts would crowd out the stable release it looks for. The cap of 5 published previews keeps that window clear.
- Turning previews off never downgrades. The install stays on its preview until a newer stable release comes out.
- The workflows push only `v*` tags, so the tag ruleset must let GitHub Actions create them and delete preview tags. GitHub doesn't accept GitHub Actions as a bypass actor on a personal repository, so the "release tags" ruleset leaves out `v*-next.*` and no longer has the creation rule. Anyone with write access can create a `v*` tag. Once a stable tag exists, nobody but an admin can move or delete it.
