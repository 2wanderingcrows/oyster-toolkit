STARTUP MINIMIZER
=================

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

Sign in to a calm desktop instead of a pile of windows. Pick which of your
startup apps open minimized, and which wait a minute so your PC is ready to use
straight away. Then it gets out of the way: it only runs for a few minutes after
you sign in.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It does its work each time you sign in. A fresh install changes nothing until
you pick some apps.


USE
---
Open the Oyster Toolkit tray app's settings and go to the Startup
Minimizer page. It lists the apps that open when you sign in (the same ones
Task Manager shows under Startup apps). For each one, pick:

- As usual: Startup Minimizer leaves it alone.
- Minimized: it opens as normal, then goes straight to the taskbar.
- Later: it opens a minute after you sign in (you can change how long).
- Later, minimized: both.

Apps that start for everyone on the PC (installed for all users) can be
minimized, but can't be moved to later, because that needs admin rights.

Some apps start by themselves and aren't in the startup list, like Phone Link,
or apps with their own "open at startup" setting. Open the app, then use
"Add an app" under "Also minimize" to pick its window.

Changes apply the next time you sign in.

You can also edit %LOCALAPPDATA%\StartupMinimizer\settings.ini yourself:

    App=Discord                   minimize Discord's first window
    App=msedge|^Google Keep       minimize an Edge web app, by window title
                                  (the part after | is a regular expression)
    Later=run|Discord             open the "Discord" startup entry later
    Later=startup|Notes.lnk       open this Startup folder shortcut later
    LaterSeconds=60               how long "later" is, in seconds
    WatchMinutes=3                how long to keep watching for windows
    MinimizeDelayMs=800           wait after a window appears, so it finishes opening

The app name is the process name from Task Manager > Details, without .exe.


REMOVE
------
Double-click Uninstall.cmd. Apps it was opening later go back into your normal
startup list, then it removes itself and its settings. Turning it off in the
toolkit tray app does the same, without removing it.


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- For a few minutes after you sign in, it looks at the titles and process names
  of new windows, and minimizes the ones you picked. Then it quits.
- It keeps an eye on each app for the whole watch time. Apps like Discord and
  Claude often show a splash or updater window first and their real window a bit
  later, or pop back up once they finish loading. Each of those windows is
  minimized too. Once you open the app yourself (you click it and it comes to
  the front), it's left alone.
- "Later" works by switching the app off in Windows' own startup list, the same
  switch as in Task Manager, and opening it itself after the delay. That's why
  those apps show as off in Task Manager. Nothing is deleted, and turning
  Startup Minimizer off or removing it switches them back on.
- It never connects to the internet.
- StartupMinimizer.exe is built from StartupMinimizer.cs (readable source code)
  by GitHub Actions with the C# compiler that comes with Windows, so everyone
  gets the same file. No admin rights needed.
- It lives in %LOCALAPPDATA%\StartupMinimizer and keeps a small log there
  (log.txt) with one line per app it minimized or opened.


IF IT DOESN'T WORK
------------------
- An app isn't minimized: open the log (paste
  %LOCALAPPDATA%\StartupMinimizer\log.txt into File Explorer's address bar).
  If the app isn't mentioned, its window may have opened after the watch time;
  raise "Keep watching for".
- An app that has a tray icon (qBittorrent, for example) usually has its own
  "start minimized to the tray" setting. Use that instead if you want it to
  start with no window at all.
- An app set to open later doesn't open: check it's still in Task Manager's
  startup list, then sign out and in again.
- If the installer fails, Smart App Control or antivirus may have blocked the
  newly built program.

Upgrading from the first version (a script with a "Minimize Startup Apps"
shortcut)? The installer retires it and keeps your apps list.
