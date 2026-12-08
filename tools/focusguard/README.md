FOCUS GUARD
===========

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

Keeps your attention on your work, in three ways:

- **Focus sessions.** Pick the websites and apps that pull you away. While a
  session runs, a blocked site is swapped for a calm page with a countdown,
  and a blocked app is sent to the taskbar whenever it opens.
- **A Pomodoro timer.** Focus and break periods take turns (25 and 5 minutes
  to start with), with a small notice and a soft chime as each one starts.
- **Typing guard.** When an app grabs the focus by itself while you type, like
  an installer finishing, a chat app or an update prompt, Focus Guard puts you
  straight back where you were. The other window waits just behind yours, and
  its taskbar button flashes so you can go to it when you're ready.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts by itself each time you sign in.


FOCUS SESSIONS AND POMODORO
---------------------------
Everything is on the Focus Guard page of the Oyster Toolkit tray app:

1. Under "Blocked while you focus", add websites (type one, like reddit.com,
   or click a popular one) and apps (pick any app that has a window open).
2. Under "Focus sessions", choose Pomodoro or One stretch, and how long.
3. Click Start focus. The big timer shows how long is left.

You can also start, pause, skip or end a session from the Focus Guard tile's
right-click menu in the tray panel.

- Blocking a site blocks its other addresses too: youtube.com also covers
  m.youtube.com. Add a path, like reddit.com/r/all, to block just that part.
- Sites are blocked in Chrome, Edge, Firefox, Brave, Opera, Vivaldi and other
  browsers built on them, in normal and private windows, and in sites
  installed as apps.
- During a Pomodoro break, blocked sites and apps open again, unless you
  switch on "Keep blocking during breaks".

Locked sessions: switch on "Lock the session" for the days you really need it.
Start asks you to click again to confirm. Once it starts, the session can't be
stopped, paused or shortened, nothing can be unblocked, and Focus Guard can't
be turned off or removed until it ends. It carries on after a restart, and
changing the PC's clock doesn't end it early. To keep it safe, a lock never
lasts more than 12 hours. Someone determined to get around it can still do so
(for example by ending Focus Guard in Task Manager and deleting its files),
but it's made to be much more trouble than waiting.


TYPING GUARD
------------
There's nothing to do: keep typing. Focus Guard only steps in when a window
comes to the front that you didn't ask for. Anything you do yourself always
goes through:

- clicking a window, the taskbar or a notification
- Alt+Tab, the Windows key, Start and search
- pressing Enter (to open something, or send a message)
- shortcuts with Ctrl, Alt or the Windows key, and function keys
- new windows and dialogs from the app you're typing in

Under "While you type" you can switch it off, change how long after your last
keystroke counts as typing (2 seconds to start with), turn the flashing
taskbar button on or off, and pick "Always allow" or "Never in front" for any
app.


SETTINGS FILE
-------------
You can also edit %LOCALAPPDATA%\FocusGuard\settings.ini yourself:

    GuardTyping=true     hold back windows that jump in front while you type
    TypingSeconds=2      how long after your last keystroke counts as typing
    Flash=true           flash the taskbar button of a window that was held back
    Allow=KeePassXC      this app may always come to the front
    Never=Teams          this app never comes to the front by itself
    BlockSite=youtube.com   blocked during focus sessions
    BlockApp=Discord     blocked during focus sessions
    Sound=true           a chime when a focus period or break starts

The app name is the process name from Task Manager > Details, without .exe.
Changes apply within a second.


REMOVE
------
Double-click Uninstall.cmd. It stops Focus Guard and removes it and its
settings. Turning it off in the toolkit tray app stops it without removing it.
While a locked session runs, it can't be removed until the session ends.


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- It notices when a key is pressed or the mouse is clicked, and whether the
  key was a shortcut. It never records which keys you press or what you type.
- It watches which window is in front, and the name of the app it belongs to.
- While a session is blocking sites, it reads the address bar of the browser
  window in front (through Windows' accessibility interface, the same one
  screen readers use) to see whether it's a blocked site. It doesn't keep
  addresses or send them anywhere.
- To swap a blocked site, it types the address of its own page
  (blocked.html, in its folder) into that browser's address bar.
- When it holds a window back, it writes the app's name and the time to
  recent.txt (the last 50). When it blocks something, it writes the site or
  app and the time to blocks.txt (the last 200). Window titles and addresses
  aren't saved.
- It never connects to the internet.
- It's built on your PC from FocusGuard.cs (readable source code) using the
  C# compiler that already comes with Windows. No admin rights needed.
- It lives in %LOCALAPPDATA%\FocusGuard and keeps a small log there (log.txt).


IF IT DOESN'T WORK
------------------
- A blocked site still opens: check it's on the list and a session is
  running (not paused or on a break). If you're typing in the address bar,
  Focus Guard waits until you've gone to the page. Browsers not listed above
  aren't covered.
- A window you wanted didn't come up: its taskbar button is flashing; click
  it. If it happens a lot with one app, pick "Always allow" for it.
- A window still jumps in front: check the log (paste
  %LOCALAPPDATA%\FocusGuard\log.txt into File Explorer's address bar). If an
  app keeps grabbing the focus back over and over, Focus Guard lets it through
  for 30 seconds rather than fight it. Windows from apps running as
  administrator can't always be held back.
- If the installer fails, Smart App Control or antivirus may have blocked the
  newly built program.
