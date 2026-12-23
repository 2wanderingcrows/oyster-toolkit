FOCUS GUARD
===========

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

A site and app blocker that keeps your attention on your work:

- **Focus modes.** Work, Study and Deep focus come ready to use, and you can
  make your own. Pick one and it blocks that mode's sites and apps until you
  switch, with no timer needed. A blocked site is swapped for a calm page, and
  a blocked app is sent to the taskbar whenever it opens.
- **Ready-made block lists.** Social media, News, Video and streaming,
  Gaming, Shopping, Gambling and Adult content. Tick the ones each mode
  blocks, change any of them, or make lists of your own.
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


FOCUS MODES AND BLOCK LISTS
---------------------------
Everything is on the Focus Guard page of the Oyster Toolkit tray app.

- Pick a mode in the banner at the top (each mode has its own colors), or
  click the Focus Guard tile in the tray panel. A click turns your chosen
  mode on and the next one turns it off; under "Panel tile" you can pick
  that mode, or have each click move on to the next mode instead (Off, Work,
  Study, Deep focus, Off). Right-click the tile to pick any mode directly.
- When a site opens again (you switch modes, a break starts, or the session
  ends), a tab showing the block page goes back to the page you wanted by
  itself.
- Under "Focus modes", pick a mode to change it: tick the block lists it uses
  and add apps. Edit a list to find a site, add one, or take one off. Make a
  copy of a list, put a list back as it came, or make a new list or mode.
- Each Oyster Toolkit profile remembers the mode you were in, so switching to
  your Work profile can turn on Work mode too.
- Blocking a site blocks its other addresses too: youtube.com also covers
  m.youtube.com. Add a path, like reddit.com/r/all, to block just that part.
- Sites are blocked in every browser (Chrome, Edge, Firefox, Brave, Opera,
  Vivaldi, Arc and the rest), in normal, private and incognito windows, and
  in sites installed as apps. See "How blocking works" below.

Where the lists come from: Social media, News, Video and streaming, Gaming
and Shopping were picked by hand for Oyster Toolkit (MIT licence, like the
rest of it). Gambling and Adult content start with a hand-picked set, and
when a mode uses them the tray app downloads the full open lists they're
based on and refreshes them weekly:

- Adult content: Sinfonietta/hostfiles and Clefspeare13/pornhosts
- Gambling: Sinfonietta/hostfiles and bigdargon/hostsVN

All MIT licensed, fetched from the copies in StevenBlack/hosts on GitHub.
Switch off "Get the full adult content and gambling lists" to skip that.
The lists that come with Focus Guard are in the presets folder next to it.


TIMER AND POMODORO
------------------
Under "Timer", choose Pomodoro or One stretch, and how long, then click
Start in the banner. The timer blocks with the mode you're in (or your first
mode when focus mode is off), and the big clock shows how long is left. You
can also start, pause, skip or end it from the tile's right-click menu.
During a Pomodoro break, blocked sites and apps open again, unless you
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

Under "Typing guard" you can switch it off, change how long after your last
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
    Mode=work            the focus mode you're in (off, or one from modes.ini)
    Sound=true           a chime when a focus period or break starts
    EveryBrowser=true    block in every browser and private window, through
                         Windows' proxy setup script (false: address bar only)

The app name is the process name from Task Manager > Details, without .exe.
Changes apply within a second.

Modes are in modes.ini ([work], Name=, Lists=, Apps=). Your own lists, and
your changes to the ready-made ones (+site and -site lines), are in the lists
folder. A line starting with ! keeps a site open even when a list blocks the
site above it, like !aws.amazon.com.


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
- While a mode or a timer is blocking sites, it reads the address bar of the browser
  windows on screen (through Windows' accessibility interface, the same one
  screen readers use) to see whether one shows a blocked site. It doesn't keep
  addresses or send them anywhere.
- To swap a blocked site, it types the address of its own page
  (blocked.html, in its folder) into that browser's address bar. If the site
  is open in a window behind the one you're using (a video playing when a mode
  starts, say), that window comes forward for a moment to be swapped, and then
  the app you were in gets the focus back.
- How blocking works in every browser: while sites are blocked, Focus Guard
  sets Windows' proxy setup script (Settings > Network & internet > Proxy >
  Use setup script) to a small script it serves on this PC only. Browsers ask
  that script where each site goes: blocked sites go to Focus Guard, which
  refuses them, and everything else goes straight to the internet as usual,
  never through Focus Guard. The script lists blocked sites only as short
  fingerprints. When blocking stops, or Focus Guard closes, your proxy
  settings go back as they were. If you already use a proxy or a setup script
  of your own, Focus Guard leaves it alone and only checks the address bar.
  EveryBrowser=false in settings.ini turns this part off.
- When it holds a window back, it writes the app's name and the time to
  recent.txt (the last 50). When it blocks something, it writes the site or
  app and the time to blocks.txt (the last 200). Window titles and addresses
  aren't saved.
- Focus Guard never connects to the internet. If a mode uses the Adult
  content or Gambling list, the Oyster Toolkit tray app downloads the full
  open list for it from GitHub once a week (you can turn that off). Nothing
  about you or your browsing is sent.
- FocusGuard.exe is built from FocusGuard.cs (readable source code) by GitHub
  Actions with the C# compiler that comes with Windows, so everyone gets the
  same file. No admin rights needed.
- It lives in %LOCALAPPDATA%\FocusGuard and keeps a small log there (log.txt).


IF IT DOESN'T WORK
------------------
- A blocked site still opens: check its list is ticked for the mode you're
  in, and that a mode is on or a timer is running (not paused or on a break). If you're typing in the address bar,
  Focus Guard waits until you've gone to the page. A browser set to use its
  own proxy or VPN (Opera's built-in VPN, for example) skips Windows' proxy
  settings, so there only the address bar check blocks sites.
- A site loads slowly or not at all after Focus Guard was ended in Task
  Manager: start Focus Guard again (it tidies up), or run Uninstall.cmd.
- A window you wanted didn't come up: its taskbar button is flashing; click
  it. If it happens a lot with one app, pick "Always allow" for it.
- A window still jumps in front: check the log (paste
  %LOCALAPPDATA%\FocusGuard\log.txt into File Explorer's address bar). If an
  app keeps grabbing the focus back over and over, Focus Guard lets it through
  for 30 seconds rather than fight it. Windows from apps running as
  administrator can't always be held back.
- If the installer fails, Smart App Control or antivirus may have blocked the
  newly built program.
