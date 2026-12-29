# Window Tabs: Max's rules

Read the root `CLAUDE.md` first. These rules are for Window Tabs only. Checks
that enforce a rule are named in brackets (self-tests that CI runs).

- Never lose a window. Hidden tabs come back on exit, crash, uninstall and
  tray Stop (`--exit`, `--rescue`).
- Grouping by dragging needs Shift held by default (HoldShift on). A plain drag
  just moves the window.
- Compact tabs are the default.
- Switching tabs never flashes a blank, white or black window, in any app,
  snapped or maximized. [FlashTest]
- Closing a tab never leaves a gap or empty moment. [CloseNoGap]
- The tab row sits directly above its own window and is never topmost over
  other apps. A clicked tab lights up at once. [RowCovered]
- Dragging a maximized or snapped window onto a group works like any other
  drag. [FullDrag drag tests]
- Tabs tuck away after a short delay (0.7 s by default), adjustable in
  settings.
- Tabs and their edges are pixel sharp and smoothly anti-aliased; text is
  crisp.
- One taskbar button per group. Its badge shows the other apps' icons: one
  icon for two tabs, a stacked deck for three or more (no number).
- Taskbar previews show every tab, in the group window's shape, never blank
  or icon-only.
- Pointing at the previews never flashes, not even the first time, and each one
  always shows its own app, small and big. So the previews are real, cloaked
  stand-in windows (never pictures handed over when Windows asks), and the
  screen is never copied while the pointer is on the taskbar. [PeekTest]
- Closing a tab from its taskbar preview never shows extra or empty previews, in
  any app. Windows can't take a tab out of previews that are already open, so
  they're put away at the click. The next tab then comes to the front, whatever
  app was there. [PreviewCloseTest] Known gap: after an app that takes over 0.1 s
  to close, the next tab can be there twice the first time they open again. Taking
  either window off the taskbar cures it but makes the button blink.
- The group's taskbar menu has a titled section per app with that app's own
  jump list, sharing Windows' 10 slots.
- If Window Tabs stops unexpectedly, the toolkit starts it again.
