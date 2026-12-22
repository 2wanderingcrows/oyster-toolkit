# Oyster Toolkit tray app: Max's rules

Read the root `CLAUDE.md` first. These rules are for the tray app and its
settings window. Checks that enforce a rule are named in brackets (self-tests
that CI runs).

## Tray panel

- One tray icon for the whole toolkit, with a settings window that has a page
  per tool.
- The panel is a Control Center of squircle tiles (say "tiles", not
  "circles"), drag to reorder, with an "N more" tile for the rest.
- Tile order: Leanback, Focus Guard, Window Tabs, Game Mode, Mic, AutoZoom,
  Defender, Location, Camera. Everywhere else tools go: Sound Mixer, Window
  Tabs, Focus Guard, Leanback, Game Mode, AutoZoom, Startup Minimizer.
- Sound Mixer has no tile and no On/Off switch; it is always on.
- The Leanback tile shows a monitor and "Desktop mode" or a controller and
  "Leanback"; clicking it switches modes.
- Tile labels wrap to two lines and are never clipped. [Fit.CutAtSides]
- The panel stays anchored to the taskbar when its size changes.
  [CheckPanelPlace]
- The panel and menus close when the display changes or Leanback switches,
  like Windows' own flyouts.
- Tooltips: none on Turn off all and Pause; tile tooltips don't repeat the
  tool's name.
- Privacy tiles (Defender, Location, Camera) start hidden and are opt-in.
- Defender is status only: the tile and page read its state and open Windows
  Security. [build.py check_defender_read_only; Defender.CheckSettling]
- Ko-fi: only the small cup beside the gear, plus one support card after 30
  days that never returns once dismissed.

## Settings window

- Opens with no white flash. [CheckOpenFlash]
- Scrolls smoothly.
- Each tool page has a small On/Off switch beside its title.
- Glass look while Sound Mixer's glass is on; the Tint setting drives every
  accent wash.
- Section headings are big (a step below the page title).
- Live previews of the tool where they help (Window Tabs tab look, Focus Guard
  block page, mute pill, Leanback dial).
- A Help page, grouped by tool. New features that could confuse people get an
  entry.
- Every page passes the contrast check in light and dark, with blue and amber
  accents. Add a self-test picture for any new page or state.
  [Legibility, SaveMenu]

## Tools

- A first install starts every tool switched off. Updates keep each tool's
  on/off state.
- Quick off/on of any tool never leaves it stuck "Starting".
- A tool that is on but has stopped is started again (KeepToolsRunning).
- Media Tab Jump has no tile and no card on All tools; its settings live on
  the Sound Mixer page.
