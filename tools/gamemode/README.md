GAME MODE
=========

> Part of [Windows Unlocked Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

Frees up your PC in one press. Pick a mode, like Gaming, and the apps in it are
paused or slowed down, so your game or stream gets the memory and CPU they were
using. Press again and everything is back exactly as it was: same windows, same
tabs, nothing reloaded.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts by itself each time you sign in, and does nothing until you turn a
mode on.


USE
---
Press Ctrl+Alt+G to turn the Gaming mode on, and again to turn it off. A small
note at the top of the screen says what was paused and how much memory it
freed.

Each app in a mode gets one of three treatments:

- Freeze: the app is paused completely and its memory is moved out of RAM.
  This frees the most. While it's frozen it can't do anything, so a call in it
  hangs up and a download in it waits.
- Calm: the app keeps running, but in Windows' Efficiency mode, at the lowest
  priority, with its memory trimmed. Calls, music and downloads keep going.
- Close: the app is closed, and opened again when you turn the mode off.

Call apps (Discord, Zoom, Teams, Slack, 3CX) and game launchers (Steam, Epic,
EA, Battle.net) start as Calm, because freezing them hangs up calls or can stop
the game you're playing. You can change any app.

Game Mode comes with four modes to start from:

- Gaming: browsers and sync apps are frozen; chat, calls and launchers are calmed.
- Streaming: sync and pop-up apps are frozen; your browser, chat and OBS keep running.
- Focus: chat apps and game launchers are frozen while you work.
- Battery saver: browsers and chat are calmed, sync and launchers are frozen.

Apps that aren't on your PC are simply skipped.

On the Game Mode page of the Windows Unlocked Toolkit tray app you can:

- Turn any mode on or off, and see what each app is doing right now.
- Add apps to a mode (from the apps that are open) and pick Freeze, Calm or
  Close for each one.
- Make your own modes, or add back a recommended one.
- Save any mode to the desktop as a shortcut that turns it on and off.
- Link a game, so its mode turns on when the game starts and off when it closes.
- Change the shortcut, and which mode it turns on.

The Game Mode tile in the tray menu turns your shortcut's mode on and off too.


SAFETY NETS
-----------
- Windows itself, sound, antivirus, anti-cheat software and the toolkit are
  never touched, whatever a mode says.
- The app you're using when you turn a mode on is left alone.
- Switch to a frozen app (click it on the taskbar, or Alt+Tab to it) and it
  wakes up straight away.
- If Game Mode crashes or is ended, a small guard wakes everything it paused.
  If the PC restarts or you sign out with a mode on, Game Mode wakes what's left
  the next time it starts.
- Apps that run as administrator can't be paused from your account, and are
  skipped.


SETTINGS FILES
--------------
They're in %LOCALAPPDATA%\GameMode. The tray app edits them, but you can too.
Changes apply within a second.

settings.ini:

    Hotkey=Ctrl+Alt+G     the shortcut
    HotkeyMode=Gaming     which mode it turns on
    WakeOnSwitch=true     wake a frozen app when you switch to it
    Indicator=true        the note at the top of the screen

modes.ini, one section per mode:

    [Gaming]
    Color=#22C55E
    Game=eldenring,cs2        optional: turn on while one of these runs
    App=msedge|Freeze
    App=Discord|Calm

The app name is the process name from Task Manager > Details, without .exe.

From a command line or a shortcut of your own:

    GameMode.exe --toggle "Gaming"    turn a mode on or off
    GameMode.exe --on "Focus"         turn a mode on
    GameMode.exe --off                turn it off


PRIVACY
-------
Game Mode looks at which apps are running and which window is in front, only
on your PC. It never goes online and doesn't record anything except a short
log.txt of what it paused and woke.


REMOVE
------
Double-click Uninstall.cmd. It wakes anything that's paused, stops Game Mode,
removes the desktop shortcuts it made, and deletes it and its settings.
Turning it off in the toolkit tray app stops it (and wakes everything) without
removing it.


TROUBLESHOOTING
---------------
- An app shows "Not responding": it's frozen. Click it and it wakes up, or
  turn the mode off. If you'd rather it kept running, set it to Calm.
- The shortcut does nothing: another app may already use Ctrl+Alt+G. The
  Game Mode page says so; pick another shortcut there.
- An app was skipped: it runs as administrator, or it was the app in front
  when you turned the mode on. The Game Mode page shows why next to each app.
- Something else: %LOCALAPPDATA%\GameMode\log.txt says what happened.
