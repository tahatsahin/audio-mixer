# Contributing to AudioMix

## Start with an issue

Search [open and closed issues](https://github.com/tahatsahin/audio-mixer/issues?q=is%3Aissue)
before starting work. Use the [bug report or feature request form](https://github.com/tahatsahin/audio-mixer/issues/new/choose)
when a new issue is needed. Discuss the expected behavior and acceptance
criteria there before starting a substantial change. GitHub Issues tracks
individual work. The [roadmap](ROADMAP.md) describes product goals.

Use the [security policy](SECURITY.md) for vulnerabilities. Review screenshots
and logs for personal information, paths, identifiers, and credentials before
attaching them to any public issue or pull request.

## Branches and commits

Start from the current `main`. Use a short, descriptive branch name such as
`fix/42-tray-reopen`, `feature/57-profile-picker`, or
`docs/65-installation-guide`. Include the issue number when there is one.
Use a fork if you do not have write access. Keep commits focused and use
imperative subjects such as `Fix tray reopen after device reconnect`.
Use the commit body to explain decisions or compatibility details that the
diff alone cannot explain.

## Development

- Follow [AGENTS.md](AGENTS.md) and the [architecture guide](docs/architecture.md). Keep Windows audio access in the infrastructure project and keep mixing logic independently testable.
- Use the Windows and .NET 10 setup in the [build guide](docs/BUILD.md). Run the Release build and all automated tests before opening a pull request.
- Include a regression test for behavior changes where applicable. For Windows audio and tray changes, report the hardware, Windows version, steps, and results using the [manual test checklist](docs/TESTING.md).
- Keep pull requests focused and summarize the change, how you verified it, and any remaining limitations.

Run the Release build and all automated tests from the repository root.

```powershell
dotnet build AudioMix.slnx -c Release
dotnet test AudioMix.slnx -c Release --no-build
```

## Pull requests and review

1. Open a PR targeting `main` and fill in the PR template. Use a draft while
   the work or its verification is incomplete.
2. Replace `Closes #ID` with the issue number if the PR fully resolves it.
   GitHub closes the linked issue when the PR merges into the default
   branch. Use `Related to #ID` when remaining work should stay open.
   [GitHub issue linking](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/linking-a-pull-request-to-an-issue)
3. Check **Windows Release build and tests** in the PR's **Checks** tab.
   Resolve failures and update the branch when GitHub requires it. Hosted
   CI covers the automated suite. Report manual audio, tray, or installer
   verification separately where applicable. [CI and troubleshooting](docs/BUILD.md#github-actions-ci)
4. Reviewers check scope against the issue, correctness, preservation of
   user data and audio behavior, and whether the evidence covers the
   change. Address feedback in the PR and update its test results if the
   implementation changes. Merge through GitHub after required checks
   and any required reviews pass.

## Releases

Development packaging runs on pushes to `main` and can also be started
manually. Its artifacts are for testing. Public releases use an approved
version tag and the release workflow, which builds, tests, and validates
the packages before publishing. Maintainers review the changelog and
perform the relevant Windows acceptance checks before pushing a version
tag. [Release instructions](docs/RELEASING.md) · [Acceptance checklist](docs/RELEASE_CHECKLIST.md)

AudioMix is distributed under the [MIT License](LICENSE).
