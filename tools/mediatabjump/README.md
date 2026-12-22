MEDIA TAB JUMP
==============

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's one-file installer, which lets you pick this tool
> from a menu. The steps below are for installing it on its own from this folder.

Makes your keyboard's media keys go to what's actually playing, pauses
playback when your headphones disconnect, and can make sure only one thing
plays at a time.

Up to version 7.8 it also jumped to the playing browser tab when you clicked
the media card in Windows' own volume flyout. It doesn't anymore: Windows' card
works exactly the way Windows made it. Clicking Sound Mixer's media card takes
you to the playing tab instead.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

That's it. It starts automatically each time you sign in.


MEDIA KEYS AND HEADPHONES
-------------------------
Windows sends your keyboard's play/pause, next and previous keys to whichever
app it thinks is "current", which is often a paused tab or a chat app instead
of the music you're listening to. With "Media keys follow what's playing" on,
they go to what's playing now, or to what played last if nothing is.

It also pauses playback when your headphones or headset disconnect, so a video
doesn't carry on out loud through your speakers. And if you like, "One thing at
a time" pauses whatever was playing when something else starts.

All three are in the tray app (the Media Tab Jump section of the Sound Mixer
page, or the Media Tab Jump page without Sound Mixer), or in settings.ini:

    MediaKeys=true          media keys go to what's playing (on for new installs)
    PauseOnHeadphones=true  pause when the sound output disconnects
    PauseOthers=false       when something starts, pause anything else playing

These use the same media controls Windows shows in the volume flyout, so they
work with browsers, Spotify, media players and anything else listed there. They
need Windows 10 (1809) or later; on an older PC the installer builds Media Tab
Jump without them.


REMOVE
------
Double-click Uninstall.cmd. It stops the helper, removes it from startup, and
deletes its folder. You can also turn it off temporarily in
Task Manager > Startup apps ("MediaTabJump").


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- With "Media keys follow what's playing" on, it watches the keyboard for the
  four media keys only (play/pause, next, previous, stop) and sends them to
  the right player itself. Every other key goes straight through and isn't
  looked at or recorded. With it off, the keyboard isn't watched at all.
- It never connects to the internet.
- MediaTabJump.exe is built from MediaTabJump.cs (readable source code) by
  GitHub Actions with the C# compiler that comes with Windows, so everyone gets
  the same file. No admin rights needed.
- It lives in %LOCALAPPDATA%\MediaTabJump and keeps a small log there
  (log.txt, capped at about 1 MB). Installing a new version starts a fresh
  log.


IF IT DOESN'T WORK
------------------
Open %LOCALAPPDATA%\MediaTabJump\log.txt (paste that into File Explorer's
address bar). It records what the helper did. Sharing the last part of it is the
quickest way to get it fixed.

If the installer says it "didn't stay running", Smart App Control or antivirus
may have blocked the newly built program.
