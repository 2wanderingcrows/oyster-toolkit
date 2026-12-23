# Oyster Toolkit: rules for Claude sessions

This repo is the single home for Windows tools Max built with Claude. It is
public. Any Claude session that creates or changes one of these tools, in any
project or chat, should land the change here so everything stays in sync.

## Max's standing rules: read these first

These are rules Max has stated, some more than once. They hold in every tool
unless a tool's own rules say otherwise. Each tool also has its own
`tools/<id>/CLAUDE.md` with the rules for that tool: read it before changing
the tool. Where a check enforces a rule, it is named in brackets: `build.py`
checks run on every build, the rest are self-tests that CI runs. When Max
states a new rule, add it here or to the tool's file in the same PR, and add a
check if a cheap one is possible.

### Working with Max

- Stability comes first. A new feature must not destabilize what already
  works. Never re-run a flaky test and hope: find and fix the root cause, and
  say plainly when something is blocking releases.
- When he states an expected behavior, it is literal and it applies to every
  app and every source. "Resume means resume": it does exactly that and
  nothing else, with no fallback that does something different.
- If you can do something yourself (run a command, test on his PC, delete the
  test files you made), do it instead of asking him to.
- Approvals go on a clickable card, never "type go". Merges get a merge card.
- He is usage-conscious: keep tests lean and batch small tweaks.
- Before the PR, check every new or changed UI in light AND dark mode.
- A new feature that could trip people up gets an entry on the toolkit's Help
  page.

### Look

- When unsure how something should look or behave, copy Windows 11's own
  (spacing, fonts, menus, tooltips, delays, corner radii, every detail).
- Text is crisp everywhere, menus and tooltips included: ClearType, pixel
  snapped, per-monitor DPI aware, no leftover transforms or opacity.
- Text always meets contrast in light and dark mode. Use the theme's text
  colors, never hard-coded ones, and never the accent as a text color.
  [Legibility self-test in the toolkit and Sound Mixer; menu ContrastProblems]
- Text is never cut off, at any side, with or without "...". No fixed widths
  on labels; wrap between words. [build.py check_no_ellipses; Fit.CutAtSides,
  TextFit and the narrow-window Fit check]
- Never the hand/pointer cursor. Keep the arrow and show a subtle hover shade.
  [build.py check_no_hand_cursor]
- A click never leaves a focus ring, border or shade on a button.
  [build.py check_focus_ring; FocusRing.SelfTest]
- Menus: solid Windows 11 menus wearing the toolkit's accent wash, in the
  app's light or dark mode, ClearType text, never clipped off screen. A side
  menu that opens to the left shows its arrow on the left, pointing left, and
  stays on the parent menu's monitor. [FlipSelfTest]
- Tooltips: Windows 11 style, a little above the control, after a short
  Windows-like delay. Short, never repeating the control's name, and none on
  self-explanatory buttons.
- Same-kind elements (expanded boxes, menus, cards, buttons) share width,
  insets, corner radius and proportions everywhere.
- Symmetry where it makes sense: related controls on one line, balanced
  margins, no layout shift between states.
- Settings: big section headings, live previews where they help, and no
  sales-pitch intros, status banners or notes that repeat what the tool shows.
  Keep setting descriptions, warnings and recovery tips.

### Behavior

- Animations are smooth and soft. Never flicker, flash or repaint the whole
  window. Scrolling is eased on every scroll view.
- Every element of a view appears at the same time; nothing pops in later.
- Toggles survive rapid use: a quick off/on or double-click never leaves a
  tool stuck or half-started. Wait for the old state to finish first.
- Every toggle gives a soft click sound, with a setting to turn it off.
- Never change the user's system settings (volume, mic, DPI, Defender) behind
  their back. If something else changes them, show it and offer a lock.
- Never change Microsoft Defender, add exclusions, or try to avoid detection.
  The toolkit only reads Defender's status. [build.py check_defender_read_only]
- Users get the apps GitHub built and (once SignPath approves) signed, never
  copies compiled on their own PC: a PC-built exe is new and unsigned every
  time, which is what Defender's machine-learning guesses flagged (Trojan
  Bearfoos.A!ml, Dec 2026). The website's installer must carry every app.
  [build.py check_prebuilt_apps; `--binaries` fails if one is missing]
- New installs and new features are calm and opt-in. A first install starts
  every tool switched off.

### Copy

- American spelling everywhere ("color", not "colour"). [build.py
  check_american_spelling; add `spelling-ok` on a line that must match
  another app's British text]
- Plain, short, human. No emoji and no AI-slop tone in READMEs, the site or
  the apps. [build.py check_no_emoji] Warnings stay brief and don't scare
  people.
- The product is "Oyster Toolkit". Nothing new may say "Windows Unlocked" or
  "wut"; the only old names left are migration fallbacks.
  [build.py check_old_names]
- "Leanback mode" and "desktop mode", never "TV mode".

### Website and README

- The page stays short: one-sentence problem, short bullets, extras behind
  collapsibles. Keep each tool's README bullets in step with
  `site/showcase.json`.
- Media Tab Jump never gets its own card on the site or README: it is part of
  Sound Mixer.
- Pictures are real dark-mode renders. Tagline: "Open up Windows with Oyster
  Toolkit".
- No sideways scrolling on phones (check 360, 390 and 430 px wide).

## Keeping tools in sync

- The copy in `tools/<id>/` is the source of truth. If you change a tool
  somewhere else (a scratch folder, an installed copy, another chat), copy the
  final files back here in the same session.
- Open a pull request for every change. Don't push to `main` directly.
- Bump `version` in the tool's `tool.json` on every user-visible change, and
  add a section for the new version at the top of the tool's `CHANGELOG.md` (plain bullets, what changed for the user). The release notes on GitHub are built from it.
  [build.py check_changelog_version]
- `Program.Version` in `tools/toolkit/OysterToolkit.cs` is stamped from `tool.json` by `build.py` when the installer is packed, so a stale constant can no longer break the restart notice. Keep it roughly current anyway.
- Never edit anything in `dist/`. It is generated by `python scripts/build.py`
  and published to GitHub Pages by `.github/workflows/build.yml` on each push
  to `main`.
- Run `python scripts/build.py` before opening the PR to check the tool still
  packs into the installer.

## Adding a tool

Create `tools/<id>/` (lowercase id, no spaces) with:

- `tool.json`:
  ```json
  {
    "id": "<id, same as the folder name>",
    "name": "Display Name",
    "version": "1.0",
    "summary": "One sentence, plain ASCII, shown in the installer menu and on the website.",
    "install": "Install.ps1",
    "uninstall": "Uninstall.ps1",
    "detect": "%LOCALAPPDATA%\\<App>\\<App>.exe",
    "admin": false,
    "order": 100
  }
  ```
  Optional `"startup": [...]` lists the names of the tool's startup entries as the tray app
  parks them in `%LOCALAPPDATA%\OysterToolkit\turned-off` (`<RunName>.run.txt` for a Run
  key value, the `.lnk` name for a Startup-folder shortcut). A first install of the toolkit
  parks those before running the tool's installer, so every tool starts switched off.
  `admin: true` makes the combined installer ask Windows for administrator
  rights before running that tool's installer (automatic updates skip such
  tools). Lower `order` sorts first. `detect` is a file that exists when the
  tool is installed; updates use it to find copies installed before versions
  were recorded in `installed.ini`. Optional `"replaces": { "<old id>": "<old detect path>" }`
  is for folding a retired tool into this one: a PC with the old tool gets this
  one on its next update. This tool's `Install.ps1` must move the old tool's
  settings over and remove it (see Sound Mixer, which took over Mic Mute).
- `Install.ps1` and `Uninstall.ps1`. They run under Windows PowerShell 5.1
  (`powershell.exe`, not `pwsh`), from inside the tool's folder, with no
  arguments. Find sibling files with `Split-Path -Parent $MyInvocation.MyCommand.Path`.
  Exit with a non-zero code on failure. Keep them ASCII. [build.py check_install_scripts]
  They must be safe to re-run silently, because automatic updates re-run them
  in a hidden window: never prompt (no `Read-Host`, no `pause`), keep the
  user's settings, and if the tool was turned off in the tray app (its startup
  entry is in `%LOCALAPPDATA%\OysterToolkit\turned-off`), keep it off.
  When `OYSTER_QUIET=1` is set (setup app and updates), don't open windows.
- `Install.cmd` and `Uninstall.cmd` wrappers so the folder works on its own.
- `CLAUDE.md` with the tool's own standing rules (see the other tools for the
  layout). It is for Claude sessions and is not packed into the installer.
  [build.py check_tool_rules_files]
- `README.md` written for a non-technical user: what it does, install, use,
  remove, privacy (what it watches, whether it goes online), troubleshooting.
- Source code: C# 5 built with the compiler built into Windows (.NET
  Framework 4.x `csc` or `Add-Type`), so nothing extra has to be installed
  and no binaries are committed.
- `Build.ps1 -Out <exe> [-Strict]`, which compiles the tool's one `.cs` into
  `<CsName>.exe`. GitHub Actions runs it for every tool
  (`scripts/build-tools.ps1`), signs the results once SignPath is set up, and
  the installer carries them. `Install.ps1` copies `<CsName>.exe` from its own
  folder when it is there and calls `Build.ps1` only when it isn't (a folder
  copied from the repo). Never compile in `Install.ps1` itself.
  [build.py check_prebuilt_apps]

Then add the tool to the table in the top-level `README.md`.

Everything in the folder except `tool.json` and `CLAUDE.md` is embedded in the combined
installer, so don't put large or private files there (logs, personal settings,
test media).

## Privacy

This repo is public. Don't commit personal paths, usernames, logs, account
names, or settings that only make sense on Max's PC. Use `%LOCALAPPDATA%`,
`$env:USERPROFILE`, and similar instead of `C:\Users\<name>`.

## Icons

All icons come from one set ("Tonal": flat glyphs on a 24-unit grid, each tool in three
shades of its own colour, no tile). Shapes and colours live in `scripts/icons.py`, which
writes `site/assets/icons/*.svg`, `site/assets/logo.svg` and the `OysterGlyphs` C# class
into each source that draws icons. Edit the script, run `python scripts/icons.py`, and
never hand-edit the generated block; `build.py` fails if they're out of date. A new tool
gets a glyph there too.

## Setup app and automatic updates

- `setup/` holds the setup app (`OysterToolkitSetup.exe`, WPF, C# 5).
  `scripts/build-setup.ps1` compiles it on Windows around `dist/install.ps1`
  and `dist/manifest.ini`; CI publishes it to the website and, when a tool's
  version changes on `main`, to a GitHub Release.
- The website is https://oystertoolkit.com (GitHub Pages custom domain, set in the repo's
  Pages settings, not by a CNAME file, because Pages deploys from the workflow). Apps keep the
  github.io address built in: GitHub redirects it, and it still works if the domain ever lapses.
  Don't change the apps' built-in address. The `site-check` job fetches both after each deploy.
- Installed tray apps read `manifest.ini` from the website and update any tool
  whose `version` differs from the one on the PC. So bumping `version` is what
  ships a change to everyone: bump it only once the change is ready.
