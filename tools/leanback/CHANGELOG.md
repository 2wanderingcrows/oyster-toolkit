# Leanback Mode changelog

## 1.33
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.

## 1.32
- The quick menu (hold Home) has a new look: colored icons with a name under each, the chosen spot fills with its color, and the middle shows the time, the chosen item, the A and B buttons, and the volume. It follows the toolkit's light or dark look.
- The quick menu can be changed in the toolkit app: what each spot does, its icon and its color, and how many spots there are (2 to 8). Spots can also open an app or press keys.
- Press Y while the quick menu is open to jump to its settings.
- Long app names and window titles in the quick menu wrap instead of being cut off.

## 1.31
- "Support on Ko-fi" is now the very top item of the tray right-click menu, with a line under it.

## 1.30
- When a submenu in the tray menu opens to the left, its arrow is on the left too and points left, like Windows' own menus.

## 1.29
- The Leanback screen submenu in the tray menu opens to the left when there isn't room to the right on the same screen, so it never spills onto a second monitor.

## 1.28
- Its menus follow the toolkit's Tint setting: None takes the accent wash away, More makes it richer.

## 1.27
- Turning the controller on (or off) while a game fills the screen no longer minimizes the game. Leanback Mode waits, the controller stays with the game, and the switch happens as soon as you leave or close the game.
- After you leave or close a game, the controller works as a mouse again by itself. A minimized or closing game no longer keeps the controller mouse paused until you click with a real mouse.
- The switch between desktop and Leanback mode stays behind the soft blur until every app has finished redrawing at its new size, so the reveal shows the finished layout. It looks for changes at a finer level and waits for several quiet moments in a row, while a playing video doesn't hold it up.
- The quick menu (hold Home) has Controller off: it switches an Xbox-style controller off and goes back to desktop mode. It takes Mute's place in the default menu; X still mutes while the menu is open, and Mute can be added back.
- The Select button jumps back to the last window (Alt+Tab) in the default controller layout.
- Settings the toolkit app keeps in Leanback Mode's settings file are no longer lost when Leanback Mode adds a new option to it.

## 1.26
- Leanback Mode now shows its controller icon in the Start menu, Windows search and Task Manager, instead of a blank program icon.

## 1.25
- Right-click menu text is crisper and lighter: rows with an icon now use Windows' own ClearType text instead of plain grey smoothing.
- The tray icon's right-click menu wears the same background as the other tools' menus and panels: the toolkit's accent colour washed in from the top, in the toolkit's light or dark mode.

## 1.24
- New controller icon in the tray: rounder grips, a d-pad and four buttons, in two shades of blue.

## 1.23
- Tells the other tools when it's switching between desktop and Leanback mode, so AutoZoom can hold off while Windows resizes every app.

## 1.22
- Tooltips in the right-click menus (such as the Ko-fi one) now look like the other tooltips: Windows 11 colours and rounded corners, just above the item, after half a second. They were the old yellow box.

## 1.21
- The Ko-fi button says "Support on Ko-fi" again, and "If you're feeling generous :)" appears when you point at it. The text can no longer be clipped at the edge.

## 1.20
- The Ko-fi button now says "If you're feeling generous :)", and wraps onto a second line instead of being cut off when space is tight.

## 1.19
- The right-click menu's text uses Segoe UI, the font Windows uses for menus drawn this way, so letters sit cleanly on the pixel grid instead of looking a little chunky.

## 1.18
- The tray icon's right-click menu: menu text is as crisp as in Windows' own menus. It was drawn while the menu faded in, when Windows smooths text less sharply, and stayed that way; now the menu redraws its text once it is fully shown.

## 1.17
- The tray icon's right-click menu (Leanback Mode installed on its own) now looks like the ones Windows itself shows from the taskbar: the same solid surface, rounded corners, border and shadow, 32-pixel rows with the Segoe UI Variable font and Fluent icons, a soft rounded highlight and full-width separators. It follows the taskbar's light or dark mode, as Windows' own menus do.
- It opens with a left or right click, centred over the icon just above the taskbar, and check marks sit in a column at the left, as in Windows' menus.

## 1.16
- New "Check for updates" in the tray icon's right-click menu. It opens the toolkit's Updates page, or, if you installed Leanback Mode on its own, the new Oyster Toolkit updates window.
- Installed on its own, Leanback Mode now updates itself automatically, like the rest of the toolkit. You can turn that off, check now, or update now in Oyster Toolkit updates (Start menu).

## 1.15
- The controller mouse now pauses for emulators (Yuzu, Ryujinx, Dolphin, RetroArch, PCSX2 and many more), for anything Playnite, LaunchBox, EmulationStation or Steam starts, and for anything running exclusive full screen. Before, a game opened from Playnite could get mouse clicks from the controller on top of its own controls.
- New "always pause for" list (`PauseForApps`): add any program name or window title. It starts with popular emulators.
- New "Pause controller mouse" in the tray menu, for a game Leanback doesn't recognise. Pick it again to turn the mouse back on. Closing Leanback Mode always turns it back on.
- Leanback Mode is in the Start menu now. Opening it from there also starts the controller mouse again if it was quit.
- When the controller mouse pauses, any button it was holding down (a mouse click, say) is let go, so nothing stays stuck.

## 1.14
- The Ko-fi tooltip now says "If you're feeling generous, anything is appreciated!"

## 1.13
- New tray icon: a game controller in blue while Leanback mode is on, grey while you're on the desktop.

## 1.12
- Added Support on Ko-fi to the tray menu.

## 1.11
- Part of Oyster Toolkit now, the new name for Windows Unlocked Toolkit. Your settings, and whether it's turned on or off, carry over.

## 1.10
- The tray menu fades in and out.
- The quick menu opens and closes instantly when Windows' Animation effects are turned off.

## 1.9
- Hold the Home button for a quick menu: switch modes, change the sound output, open the touch keyboard, task view, sleep, close the app in front, show the desktop, mute. The right stick changes the volume while it's open, and it shows the time and the controller's battery.
- With a separate Leanback screen, sound moves to the TV's speakers in Leanback mode and back to your usual output on the desk. Pick another output or leave sound alone in the toolkit app.
- Optional: HDR switches on for the Leanback screen in Leanback mode, and off again afterwards.
- New setting: open an app when Leanback mode starts, such as Steam Big Picture, Playnite or Kodi (not if it's already open).
- A quick tap of Home still does its job. An app the controller layout opened on Home now opens on a quick tap, so holding Home for the menu doesn't open it too.

## 1.8
- Leanback scaling is no longer saved in Windows, so after a crash, power cut or reset the sign-in screen comes up at normal size instead of zoomed in. Before, it could stay zoomed in until Leanback Mode started a few minutes after sign-in, which looked like Leanback mode turning on by itself and then switching off.
- Switching back to desktop size is written to disk right away, so a crash soon after can't undo it.
- Locking the PC in Leanback mode shows the lock screen at normal size. Unlocking goes back to Leanback mode.
- If the screen wakes up or reconnects in Leanback mode and Windows puts normal scaling back, Leanback scaling comes back on by itself (not while a game is in front).
- The log notes the screen's scaling when Leanback Mode starts.

## 1.7
- The controller mouse now works when the controller turns on after you sign in (AntiMicroX is restarted when it sees the controller).
- Desktop scaling is put back when you sign out or shut down while in Leanback mode.
- Games no longer start zoomed in under Leanback scaling. New setting `FixGameScaling` (on by default).

## 1.6
- Leanback steps aside for apps with their own controller controls, such as Playnite, Kodi and Steam Big Picture. The Home button turns the controller mouse back on.

## 1.5
- Any controller button can open an app, for example Start opening Playnite.

## 1.4
- Silent automatic updates.

## 1.3
- Hold LT for smooth volume and window switching, and record your own key combos.

Earlier versions: see the [releases page](https://github.com/2wanderingcrows/oyster-toolkit/releases).
