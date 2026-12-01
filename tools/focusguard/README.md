FOCUS GUARD
===========

> Part of [Windows Unlocked Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

Stops windows from jumping in front of you while you type. When an app grabs
the focus by itself, like an installer finishing, a chat app or an update
prompt, and you were typing a moment ago, Focus Guard puts you straight back
where you were. The other window waits just behind yours, and its taskbar
button flashes so you can go to it when you're ready.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts by itself each time you sign in.


USE
---
There's nothing to do: keep typing. Focus Guard only steps in when a window
comes to the front that you didn't ask for. Anything you do yourself always
goes through:

- clicking a window, the taskbar or a notification
- Alt+Tab, the Windows key, Start and search
- pressing Enter (to open something, or send a message)
- shortcuts with Ctrl, Alt or the Windows key, and function keys
- new windows and dialogs from the app you're typing in

On the Focus Guard page of the Windows Unlocked Toolkit tray app you can:

- Change how long after your last keystroke counts as typing (2 seconds to
  start with).
- Turn the flashing taskbar button on or off.
- See the windows it held back recently, and pick "Always allow" for any app
  that should be able to come to the front, or "Never in front" for an app
  that should wait even when you aren't typing.

You can also edit %LOCALAPPDATA%\FocusGuard\settings.ini yourself:

    TypingSeconds=2      how long after your last keystroke counts as typing
    Flash=true           flash the taskbar button of a window that was held back
    Allow=KeePassXC      this app may always come to the front
    Never=Teams          this app never comes to the front by itself

The app name is the process name from Task Manager > Details, without .exe.
Changes apply within a second.


REMOVE
------
Double-click Uninstall.cmd. It stops Focus Guard and removes it and its
settings. Turning it off in the toolkit tray app stops it without removing it.


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- It notices when a key is pressed or the mouse is clicked, and whether the
  key was a shortcut. It never records which keys you press or what you type.
- It watches which window is in front, and the name of the app it belongs to.
- When it holds a window back, it writes the app's name and the time to
  recent.txt (the last 50), so the tray app can show them. Window titles
  aren't saved.
- It never connects to the internet.
- It's built on your PC from FocusGuard.cs (readable source code) using the
  C# compiler that already comes with Windows. No admin rights needed.
- It lives in %LOCALAPPDATA%\FocusGuard and keeps a small log there (log.txt).


IF IT DOESN'T WORK
------------------
- A window you wanted didn't come up: its taskbar button is flashing; click
  it. If it happens a lot with one app, pick "Always allow" for it on the
  Focus Guard page.
- A window still jumps in front: check the log (paste
  %LOCALAPPDATA%\FocusGuard\log.txt into File Explorer's address bar). If an
  app keeps grabbing the focus back over and over, Focus Guard lets it through
  for 30 seconds rather than fight it. Windows from apps running as
  administrator can't always be held back.
- If the installer fails, Smart App Control or antivirus may have blocked the
  newly built program.
