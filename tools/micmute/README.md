MIC MUTE
========

> Part of [Windows Unlocked Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

One shortcut mutes your microphone in every app at once: Teams, Zoom, Discord,
games, the browser. A small pill on screen tells you you're muted, and the tray
icon turns red, so you never have to wonder.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts automatically each time you sign in.


USE
---
Press Ctrl+Alt+M anywhere to mute. Press it again to unmute. You'll hear a soft
click, and a "Microphone off" pill stays at the top of your main screen while
you're muted. Clicks go straight through the pill.

You can also click the microphone icon in the tray, or the Mic Mute tile in the
toolkit's tray menu.

In the toolkit tray app's settings (Mic Mute page) you can:

- Pick another shortcut. Use Ctrl or Alt with a key, or a function key.
- Switch to hold to talk: you stay muted except while you hold the shortcut.
- Move the pill to the bottom, or turn it off.
- Turn off the click sound or the tray icon.
- Start muted each time you sign in.

Using Leanback Mode? Map a controller button to the shortcut to mute from the
couch.

Or edit %LOCALAPPDATA%\MicMute\settings.ini yourself (changes apply within a
second):

    Hotkey=Ctrl+Alt+M       the shortcut
    Mode=Toggle             Toggle, or HoldToTalk
    Indicator=true          the on-screen pill
    IndicatorPlace=Top      Top or Bottom
    Sound=true              the click
    ShowTrayIcon=true       the microphone icon in the tray
    StartMuted=false        muted when you sign in


REMOVE
------
Double-click Uninstall.cmd. It unmutes your microphone, stops Mic Mute, removes
it from startup and deletes its folder. You can also turn it off for a while in
the toolkit tray app.


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- It uses Windows' own microphone switch (the same one as Settings > System >
  Sound > Input), so every app hears silence, even if the app's own mute button
  still shows the mic as on.
- It mutes every microphone you have, and one you plug in while muted.
- If you unmute in Windows Settings, it notices and follows.
- It never records, listens to or sends any sound, and never connects to the
  internet.
- In hold-to-talk mode it checks whether the shortcut's keys are held down. It
  doesn't look at any other key.
- It's built on your PC from MicMute.cs (readable source code) using the C#
  compiler that already comes with Windows. No admin rights needed.
- It lives in %LOCALAPPDATA%\MicMute and keeps a small log there (log.txt).


IF IT DOESN'T WORK
------------------
- The shortcut does nothing: another app may already use it. The log says so
  (paste %LOCALAPPDATA%\MicMute\log.txt into File Explorer's address bar). Pick
  another shortcut in the toolkit.
- An app still hears you: check it uses a microphone Windows knows about (not a
  virtual one made by the app itself).
- If the installer says it "didn't stay running", Smart App Control or
  antivirus may have blocked the newly built program.
