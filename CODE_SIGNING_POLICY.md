# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/),
certificate by [SignPath Foundation](https://signpath.org/).

This covers `OysterToolkitSetup.exe`, the setup app on the
[website](https://oystertoolkit.com/) and on the
[Releases page](https://github.com/2wanderingcrows/oyster-toolkit/releases).
It is built from this repository by GitHub Actions
([`.github/workflows/build.yml`](.github/workflows/build.yml)) on GitHub-hosted
runners. Only that build is signed, and only from the `main` branch.

It also covers each tool's app (`OysterToolkit.exe`, `SoundMixer.exe` and the
others) and the standalone updater (`OysterUpdater.exe`). The same workflow
builds them from the source in [`tools/`](tools) with the C# compiler that
ships with Windows (each tool's `Build.ps1`, run by
[`scripts/build-tools.ps1`](scripts/build-tools.ps1)), and the setup app and
`install.ps1` carry those signed files.

## Team roles

- Committers and reviewers: [2wanderingcrows](https://github.com/2wanderingcrows) (Max).
  Changes are proposed as pull requests, many of them written with Claude (an AI
  assistant), and Max reviews and merges every one. Nobody else can commit.
- Approvers: [2wanderingcrows](https://github.com/2wanderingcrows) (Max)
  approves each signing request.

All team members use multi-factor authentication for GitHub and SignPath.

## Privacy policy

The setup app does not send any information anywhere. It installs what you
pick on your own PC.

The toolkit's tray app checks for updates: every few hours it downloads a short
version list (`manifest.ini`) from the project website, and when there is an
update, the installer (`install.ps1`) from the same website. It sends nothing
about you or your PC beyond what any web request includes (your IP address and
the app's name and version), and the project collects no analytics. You can
turn automatic updates off in the tray app under **Updates and about**; it then
only goes online when you press **Check for updates**. Leanback Mode may install
AntiMicroX with Windows' own `winget`, which downloads it from its publisher.
No other part of the toolkit goes online.
