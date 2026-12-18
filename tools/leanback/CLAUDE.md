# Leanback: Max's rules

Read the root `CLAUDE.md` first. These rules are for Leanback only. Checks
that enforce a rule are named in brackets (CI runs them).

- Works with any Bluetooth or RF controller, not only the 8BitDo it was
  modeled on.
- Call the modes "Leanback mode" and "desktop mode", never "TV mode".
- Never leaves Windows' saved scaling stuck at Leanback's scale: the sign-in
  and lock screens stay at desktop scale.
- Never switches modes under a full-screen game and never minimizes a game.
  The switch waits until the game is gone.
- The controller mouse works right after a switch, with no mouse click
  needed.
- The switch itself is hidden; the in-between redraw isn't seen.
- Leanback steps aside for game launchers, emulators and full-screen game
  apps (Playnite, Steam Big Picture, Kodi and others).
- Defaults: Select is Alt+Tab, and "Controller off" is in the Home menu.
- The quick menu is the tonal dial (look B): colored icons with labels, the
  chosen wedge filled with its color, a hub with the time. It follows the
  toolkit theme and is edited in the toolkit's "Your menu" settings.
  [--render-menu renders in CI, dark and light]
- Leanback owns switching sound to the TV; Sound Mixer doesn't duplicate it.
- Its settings page fits a narrow window without breaking words.
  [toolkit narrow-window Fit check]
