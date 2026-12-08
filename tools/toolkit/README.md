# Toolkit tray app

> Part of [Oyster Toolkit](../../README.md). Pick **Toolkit tray app**
> in the toolkit's one-file installer, or install it on its own from this folder.

One icon in the system tray for the whole toolkit.

- **Click the icon** for quick switches: a Leanback card with a Lean back (or Desktop) button,
  and a round toggle for each installed tool: Leanback Mode, the controller mouse, Media Tab Jump, AutoZoom, Focus Guard, Sound Mixer, Window Tabs, a Microphone toggle that mutes and unmutes your
  microphone in every app (through Sound Mixer) and Game Mode. Each one glows in its own colour when it's on; the microphone is green while it works and red, with a slash, while it's muted.
  Drag a toggle to move it; the panel remembers the order. **Right-click a toggle** for its menu, as in
  Windows' Quick Settings: Go to settings, Turn off, Restart, Remove from panel, Check for updates, plus
  shortcuts for that tool (Sound Mixer's output and Mute all sound, the microphone's level lock and
  history, Back to desktop and the controller mouse, Ungroup all windows, Add the app you were using to
  AutoZoom, Pause AutoZoom or Focus Guard for a while, Game Mode's modes). Tools you haven't installed,
  and ones you removed from the panel, fold into one "more" circle: click it for the list, with an
  Install (or Add) button for each. At the bottom are
  **Turn off all** and **Pause 1 hour**. Once you've saved profiles, they're at the top: click one to
  switch to it. Quit is in the right-click menu.
- **Open settings** for a page per tool:
  - **Leanback Mode:** when to use Leanback mode, which screen gets bigger (with
    more than one), how big everything gets, pointer size,
    the switch shortcut, staying in Leanback mode when the controller falls asleep,
    pointer and scroll speed, what each controller button does (pick an action or
    record your own key combo, or open an app), holding LT for volume and window switching (with
    its own set of buttons), and which controllers count.
  - **Media Tab Jump:** the hover glow's colour, brightness and size, with a live preview,
    (with more than one screen) whether the tab comes to the screen you're on, media keys
    that follow what's playing, pausing when headphones disconnect, and one thing at a time.
  - **AutoZoom:** which apps it zooms, and how many steps each one gets when maximized and when not,
    on every screen or on one screen in particular.
  - **Startup Minimizer:** each app that opens when you sign in, set to open as usual, minimized,
    later, or later and minimized; other apps to minimize; and how long "later" is.
  - **Focus Guard:** how long counts as typing, the flashing taskbar button, the windows it held
    back recently, and apps that may always come to the front or never do.
  - **Sound Mixer:** pin the speakers and headphones sound follows, the shortcuts for the app in
    front, and the tray icon and volume memory. The **Microphone** section opens when you click it:
    the shortcut that mutes every microphone, press to mute or hold to talk, the on-screen pill,
    the click sound, a microphone tray icon, starting muted and the microphone row in the mixer.
  - **Window Tabs:** saved groups (open one, keep its apps together, delete it), dragging to
    group (or only with Shift), how long before a window lights up, tabs on full-size windows,
    light or dark tabs, the shortcuts, and Ungroup all.
  - **Game Mode:** turn a mode on or off and see what each app is doing, pick Freeze, Calm or Close
    per app, add recommended modes (Gaming, Streaming, Focus, Battery saver), link a game, save a
    mode to the desktop, and change the shortcut.
  - **Privacy and security:** Windows' "Let apps use" switches in one list (location, camera,
    microphone access, notifications, contacts, calendar, radios, screenshots, files, documents,
    pictures and personalized ads), and Microsoft Defender: turn real-time protection (or everything)
    off for 15 minutes, an hour, four hours or until you restart, cloud protection and sample
    submission, and adding a folder, file or app as an exclusion. Location, Camera and Defender can
    also be circles in the tray panel (add them from its "more" list or from this page); right-click
    the Defender circle for the same options.
  - **Profiles:** save your current setup as a profile (Desk, Couch, Work or any name),
    switch between them, save changes back into one, export and import them.
  - **Appearance:** light or dark, an accent colour (one of thirteen, your Windows accent, or any colour by its hex code), how much the accent tints the background, a see-through window on Windows 11, and the tray icon's style.
  - **Updates and about:** check for updates, **Update automatically** (on by default),
    start with Windows, the website, source code and logs.

It shows settings for the tools you have installed. The others have an **Install**
button on their tile and at the top of their page, which adds just that tool.

## Profiles

A profile remembers which tools are on and the settings of Leanback Mode, Media
Tab Jump, AutoZoom, Focus Guard, Sound Mixer and Window Tabs. Set things up the way you like them at your
desk, save that as **Desk**; set them up for the couch, save **Couch**. Then
switch from the tray menu (click the icon, or right-click > **Profile**).

- Switching keeps your setup from just before, so **Undo** on the Profiles page
  puts it back.
- If you change a setting after switching, the profile shows **In use, changed**.
  **Save current setup here** updates it.
- Controller buttons, Startup Minimizer and Appearance are the same in every
  profile.
- Profiles are text files in `%LOCALAPPDATA%\OysterToolkit\profiles`.
  **Export** saves a copy anywhere; **Import** adds one, for example from another PC.
- To switch from a shortcut or a scheduled task, run
  `OysterToolkit.exe --profile Couch` (it's in
  `%LOCALAPPDATA%\OysterToolkit\App`).

## Install

Double-click `Install.cmd`. It builds the app on your PC and starts it with the
settings window open. It then starts each time you sign in, and it's in the
Start menu as **Oyster Toolkit** (that opens the settings window).

On Windows 11 its icon stays on the taskbar next to the clock: Windows sometimes
tucks new tray icons under the **^** arrow (for example after an update), and the
toolkit puts its icon back each time. Turn that off with **Keep icon next to the
clock** under **Updates and about**. On Windows 10, drag the icon from under the
**^** onto the taskbar once.

## Remove

Double-click `Uninstall.cmd`. The tools themselves stay installed and keep
running on their own. Any tool you turned off from the app is turned back on
at sign-in, and Leanback Mode shows its own tray icon again.

## What it does (and doesn't do)

- The tools keep running as their own small apps, so a problem in one can't
  take down the others. The tray app only reads their status files and changes
  their settings files:
  - Leanback Mode: `%LOCALAPPDATA%\LeanbackMode\settings.ini` (it reads `status.ini` to show the current mode)
  - Controller mouse: the AntiMicroX layout `%LOCALAPPDATA%\antimicrox\profiles\controller-mouse.amgp`.
    Your original is kept once as `controller-mouse.amgp.before-toolkit`.
  - Media Tab Jump: `%LOCALAPPDATA%\MediaTabJump\settings.ini` and `glow-off.txt`
  - AutoZoom: `%LOCALAPPDATA%\AutoZoom\settings.ini`
- Turning a tool off stops it and moves its sign-in entry to
  `%LOCALAPPDATA%\OysterToolkit\turned-off`, so it stays off after a
  restart. Turning it on puts the entry back.
- While it runs, Leanback Mode hides its own tray icon so there's just one.
- **Automatic updates.** A couple of minutes after it starts, and then every few
  hours, it downloads `manifest.ini` from the toolkit's website: a short list of
  each tool's newest version. If a tool you have is newer there, it waits until
  you've been away from the PC for 10 minutes, downloads `install.ps1` from the
  same website and runs it hidden. That reinstalls only the tools that changed,
  keeps their settings, leaves tools you turned off turned off, and keeps
  controller buttons you changed. Updating the tray app itself restarts it.
  The last run is logged in `update-log.txt` next to `log.txt`.
- Turn off **Update automatically** and it never installs anything by itself.
  It still downloads the same short `manifest.ini` every few hours so it can
  tell you when something is new, and you update when you press **Update now**.
- **Update dot.** A small orange or red dot on the tray icon means something
  needs you: an update is waiting (automatic updates off), an update didn't
  finish, or the tray app needs a restart after updating. Click the icon to see
  what it is and fix it from the panel; the dot goes away once it's handled.
  With automatic updates on, ordinary updates install quietly with no dot.
  The website and GitHub buttons just open your browser.
- **Privacy switches** are Windows' own (Settings > Privacy & security), stored for your account
  under `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore`,
  so Windows Settings and the toolkit always show the same thing. If an administrator turned one
  off for the whole PC, the page says so and leaves it alone.
- **Microsoft Defender.** Reading its status needs nothing special. Changing it shows Windows'
  administrator prompt each time, then runs Defender's own PowerShell commands in a hidden window.
  Turning protection off first saves a one-time task in Task Scheduler (`\OysterToolkit\Turn
  Defender back on`, runs as SYSTEM) that puts every setting back the way it was at the time you
  picked, or when Windows next starts, even if the toolkit is closed; it deletes itself when done.
  With **Tamper Protection** on (Windows' default), Windows ignores other apps' attempts to turn off
  real-time or cloud protection. The toolkit doesn't try to get around that: a click shows a
  short note with an **Open Tamper Protection** button. Switch Tamper Protection off there once,
  and from then on a click on the Defender circle turns real-time protection off and on directly.
- It's built on your PC from `OysterToolkit.cs` and the `.xaml`
  layout files (readable source) with the C# compiler that comes with Windows.
  No admin rights needed, except for the Defender changes above.
- It lives in `%LOCALAPPDATA%\OysterToolkit\App`, with its settings
  and a small log (`log.txt`) one folder up.

## If it doesn't work

- **No icon:** check the tray overflow (**^**). If it isn't running, open
  **Oyster Toolkit** from the Start menu.
- **A tool says "Not installed":** press its **Install** button (or use the
  toolkit's one-file installer). Updates only update tools you already have, so
  new tools wait for you to install them.
- **Something else:** open **Updates and about > Open logs folder** and look at
  `log.txt`, or [open an issue](https://github.com/2wanderingcrows/oyster-toolkit/issues)
  with the last few lines.
