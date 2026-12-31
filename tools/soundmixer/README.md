SOUND MIXER
===========

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

A volume mixer in the tray. Click its icon to set the volume of each
app on its own, see which apps are playing, send an app to other speakers or
headphones, and switch where all sound plays in one click.

It also does a few things Windows doesn't:

- Shortcuts for the app in front: louder, quieter, mute.
- Scroll on the tray icon to change the volume, middle-click it to mute. When your
  sound is muted the icon turns gray with a round red badge, so you can't miss it.
- Apps get back the volume you gave them, every time they start playing.
- Pin your headphones or TV, and sound switches to them whenever they connect.
- Your microphone right below, and one shortcut (Ctrl+Alt+M) that mutes it in
  every app at once, with a small pill on screen while it's off. Or hold to
  talk.
- Lock your microphone's level, so an app (or Windows) that turns it down
  gets put back, and see which app changed it and when.

Mic Mute used to be a separate tool. It's part of Sound Mixer now: if you had
it, installing or updating Sound Mixer brings your shortcut and settings over
and removes the old one.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts automatically each time you sign in.

It's in the Start menu too: search for Sound Mixer to open the mixer.

Its tray icon is a slider above a speaker, with a green knob and a green
speaker, so you can tell it apart from Windows' own. The knob slides along
with your volume. On Windows 11 it stays on the taskbar next to the wifi and
sound button: Windows sometimes tucks new tray icons under the ^ arrow (for
example after an update), and Sound Mixer puts its icon back each time. Turn
that off with "Keep icon next to the clock" on the Sound page of the tray app.
On Windows 10, drag the icon from under the ^ arrow onto the taskbar once.

On Windows 10 you can make Sound Mixer your volume icon: turn on "Use it as the
Windows volume icon" in the toolkit tray app (Sound page). Its icon turns into
a speaker and Windows' own speaker is hidden. Windows only lets administrators
change that, so it asks for your OK when you switch it on or off, and the
taskbar restarts for a moment (open File Explorer windows close). Turning it
off, turning Sound Mixer off or quitting it brings Windows' icon back. Windows
11 keeps its speaker inside the wifi and sound button no matter what, so the
switch isn't offered there.

Installed with the toolkit tray app, Sound Mixer updates with the rest of the
toolkit. Installed on its own (Install just this on the website), it comes with
a small helper, Oyster Toolkit updates in the Start menu, that checks every few
hours and installs new versions while you're away from the PC. Open it to check
now, update now, or turn automatic updates off. "Check for updates" in the tray
icon's right-click menu opens the same place.


USE
---
Click the Sound Mixer icon in the tray. At the top is where sound plays right now
and its volume. Click the device name to see every output, and click one to
switch everything to it.

When something is playing, media cards sit above the mixer, in the style of
the media player on Android phones. The song or video's picture fills the card,
with the app's icon at the top left, the title and artist, a round play or pause
button, and previous and next. Where the player has them (Spotify, YouTube Music,
YouTube, Pandora, Deezer, TIDAL, SoundCloud), like and dislike buttons sit at the
top right and show whether you've already liked the song. The bar under the title shows how far along it
is; drag it to jump to another spot (when the player allows it, as Spotify and
YouTube do). The button at the top right shows where it's playing: click it to
send that app to other speakers or headphones, or to cast to a TV or speaker.

With more than one player, the others wait as slim cards on each side. Click
one, swipe the card sideways (drag it, or swipe with two fingers on a
touchpad), or scroll the mouse wheel over it to bring another to the middle.
The cards follow what's playing: start a song somewhere else and its card comes
to the middle. Click the card itself to go straight to the browser tab or window
that's playing. A soft glow lights up around it while your pointer is anywhere on
it, buttons included.

Below that is every app that's using sound. A green dot means it's playing
right now. For each app:

- Drag its slider, or scroll on it, to set its volume. The brighter part of
  the slider moves with the sound, so you can see which app is making noise.
- Click its icon to mute or unmute it.
- Click the round output button on the right (a headset, speakers or a screen:
  the kind of device the app plays on) to send it to another output, for
  example music to your headphones and a game to the speakers. A menu opens
  over the mixer; pick an output and it closes. Gray means it follows Windows'
  default; in color, you picked one for it.

With more than one microphone plugged in, click the microphone's name to pick
the one every app uses.

Reset, at the bottom right, does what Reset does in Windows' own volume mixer:
every app goes back to the default output at full volume, and Sound Mixer
forgets the volumes it remembered.

Shortcuts (work anywhere):

    Ctrl+Alt+PageUp     louder, for the app in front
    Ctrl+Alt+PageDown   quieter, for the app in front
    Ctrl+Alt+End        mute or unmute the app in front
    Ctrl+Alt+Insert     switch everything to the next output

A small panel near the bottom of the screen shows what changed.

Your microphone:

    Ctrl+Alt+M          mute or unmute every microphone, in every app

It uses the same switch as Windows Settings, so apps hear nothing even if their
own mute button still shows on. A microphone you plug in while muted is muted
too. While it's off, a small "Microphone off" pill sits at the top of your main
screen (clicks go straight through it). Click the microphone's icon in the
mixer to do the same.

Beside the microphone's name in the mixer is a small button with your
shortcut on it. Click it for the microphone's options: press to mute or hold
to talk (muted except while you hold the shortcut), the pill, a soft click
sound, and a microphone icon of its own in the tray (green when on, red when
off, click to switch). In Leanback Mode you can put the shortcut on a
controller button too.

Test it: click Test at the top of those options and say something. A bar moves
with your voice, and after a few seconds it says whether sound came through, or
what's in the way (muted, level at 0%, blocked by Windows, not responding).
Click the play button that appears to hear yourself.

Lock the level: click the padlock beside the microphone's settings button. From
then on, if an app or Windows changes your microphone's level (some call apps
quietly turn it down), Sound Mixer gently glides it back to where you set it.
You can still change it yourself: drag the slider in the mixer and that
becomes the level it keeps. Under the slider, the last few changes show when
the level changed, from what to what, the app that likely did it, and
whether the lock put it back. The toolkit's Sound page shows the same history,
lets you set the level to keep, and can turn the history off.

Web apps with a slider of their own: Chrome, Edge and Brave send every tab and
every installed web app (YouTube Music, say) through one audio stream, so
Windows can only give them one volume. While a web app is the only thing the
browser is playing, the browser's row shows that app's name and icon. To give it
a volume of its own, right-click the browser's row and choose "Give YouTube
Music its own slider". From then on it opens in a separate window of its own
(its Start menu, desktop and taskbar shortcuts are changed to open it there),
and it gets its own row, name and icon, while your other tabs stay under the
browser. That window keeps its own sign-in and settings, so sign in there once;
your browser's extensions aren't in it. Right-click its row and choose "Move
back into Google Chrome" to undo it.

To split every installed web app at once, turn on Split all installed web apps
under Advanced on Sound Mixer's page in the toolkit's settings. It's off unless
you turn it on. Each web app then opens in its own copy of its browser the next
time you start it, so you sign in to each one once, and each copy uses more
memory while it's open. Web apps you install later are split within a minute.
Turning the switch off moves them back into their browser (and signs them out
of the separate copies); ones you split yourself stay split.

You can keep opening a split web app the way you always did. If its old taskbar
button or Start menu entry opens it inside the browser (Edge installs some web
apps so that Windows owns those), Sound Mixer opens the app's own window and
closes that one. A window that was already open stays until you close it.

Hide an app you never adjust: right-click it in the mixer and choose Hide
from mixer. It keeps playing at the volume it has; it just isn't listed. To
bring it back, right-click any app and choose Show with its name, or press
Show beside it under Hidden apps on the toolkit's Sound page.

Hide an output or a microphone you never use (Steam's virtual speakers, or a
webcam's microphone, for example): right-click it in the outputs list or the
microphone list and choose Hide from list. An output leaves every list in Sound
Mixer; a microphone leaves the microphone list. To bring one back, right-click
the output's name at the top of the mixer (or the microphone's name), or any
device in that list, and choose Show with its name. The output and microphone
in use always show.

Give an output a name of your own ("Headset" instead of "Speakers"): right-click
it in the outputs list and choose Rename. Type the
name and press Enter (Esc keeps the old one). The line under it still says what
Windows calls it. To go back, right-click it and choose Use Windows' name.

When you switch outputs, apps keep playing at the volume they had: the sound
moves straight over, even if Windows had the app muted or at 0% on that output
from some earlier time.

On a scaled-up screen, such as Leanback Mode's 175%, the whole mixer shrinks a
little so every app's slider shows without scrolling. It never goes below 125%
of normal size, so it stays easy to read from the couch. When the scaling
changes, Sound Mixer takes a few seconds to restart itself at the new size.

On the tray icon: scroll to change the volume, middle-click to mute, right-click
for Windows' sound settings.

Pinned outputs: in the list of outputs, click the pin beside your headphones
(or TV). From then on, sound switches to them whenever they connect, and back
to the next pinned output when they go away. Pin more than one; the first one
you pinned wins.

Change all of this in the toolkit tray app (Sound page), or edit
%LOCALAPPDATA%\SoundMixer\settings.ini yourself (changes apply within a second):

    ShowTrayIcon=true             the icon in the tray
    ReplaceWindowsIcon=false      use it in place of Windows' volume icon (Windows 10)
    KeepIconInView=true           keep the icon next to the clock (Windows 11)
    ShowMic=true                  the microphone row
    RememberVolumes=true          apps get back their volume from last time
    ScrollOnTray=true             scroll on the tray icon for volume
    MiddleClickMutes=true         middle-click the tray icon to mute
    ScrollStep=2                  percent per scroll notch
    HotkeyStep=5                  percent per shortcut press
    AppVolumeUp=Ctrl+Alt+PageUp   leave a shortcut empty to turn it off
    AppVolumeDown=Ctrl+Alt+PageDown
    AppMute=Ctrl+Alt+End
    NextOutput=Ctrl+Alt+Insert
    OpenMixer=                    a shortcut that opens the mixer
    ShowOsd=true                  the small panel when a shortcut changes something
    VolumeSound=true              Windows' volume sound after you change the main volume
    SliderColors=Accent           Accent, Ocean, Sunset, Aurora, Forest, Graphite or #RRGGBB
    PreferredOutputs=             pinned outputs (the pin buttons fill this in)
    OutputNames=                  names you gave outputs (Rename fills this in)
    MicHotkey=Ctrl+Alt+M          mute every microphone (empty: no shortcut)
    MicMode=Toggle                Toggle (press to mute and unmute) or HoldToTalk
    MicIndicator=true             the pill on screen while muted
    MicIndicatorPlace=Top         Top or Bottom of your main screen
    MicSound=true                 a soft click when it changes
    MicTrayIcon=false             a microphone icon of its own in the tray
    MicStartMuted=false           start muted each time you sign in
    MicLock=false                 keep the microphone at MicLockLevel
    MicLockLevel=85               the level to keep (percent)
    MicLockDevice=                the microphone it's locked on (the padlock fills this in)
    MicLog=true                   keep a history of microphone level changes
    MediaCard=true                the media card above the mixer
    MediaGlow=true                the glow around it while your pointer is on it
    GlowStyle=White               White (soft white, the default), Shift (color shift), Accent, Sunset or Ocean
    GlowColor=#3B6CF6             the color GlowStyle=Accent uses
    GlowBrightness=100            10 to 150 (percent)
    GlowSize=100                  50 to 200 (percent)


REMOVE
------
Double-click Uninstall.cmd. It turns your microphone back on, stops Sound
Mixer, removes it from startup and deletes its folder. If it took the place of Windows' volume icon, that icon
comes back. Apps you sent to another output stay there: set them back
to Default first if you want, or later in Settings > System > Sound > Volume
mixer. You can also turn it off for a while in the toolkit tray app.


WHAT IT DOES (AND DOESN'T DO)
-----------------------------
- It changes the same settings as Windows' own volume mixer and sound settings.
  It doesn't record, listen to or send any sound, and never connects to the
  internet.
- To show the moving level on each slider it reads how loud each app is right
  now, the same number Windows' mixer shows. Only while the mixer is open.
- For the app shortcuts it looks at which app is in front when you press one.
- The media card reads what's playing from Windows' own media controls, the
  same list the volume flyout shows. It does this in the background, so the
  mixer never waits on it, and if a player stops answering only the card
  hides. When you click the card it reads your browser's tab titles with UI
  Automation (the Windows feature screen readers use) to find the tab that's
  playing. No browser extension, and nothing is sent anywhere.
- Like and dislike work the same way: while the mixer is open, the card reads
  the player's own like buttons with UI Automation and presses them for you,
  without bringing the window forward. Nothing goes online from Sound Mixer;
  the like is the app's own. A player in a browser tab that's behind another
  tab can't be read, so its card shows no like buttons until that tab is in
  front. Shuffle works the same way for players that don't offer it to Windows.
- Play never brings a player's window forward, switches tabs or takes the
  focus. It only uses Windows' media controls: if a player says yes but stays
  paused (Edge does this with a tab it has put to sleep), the card asks again
  and tries the play/pause toggle, then goes back to paused. Click the card
  itself to go to the player. An info icon on the card then says so. To stop
  Edge from putting a site to sleep, open Edge's Settings > System and
  performance > Performance and add the site (such as `music.youtube.com`)
  under "Always keep these sites active" (older versions call it "Never put
  these sites to sleep"). Web apps with their own slider in Edge are kept
  awake for you, in their own copy only.
- For a song or video playing in Chrome or Edge, the browser only gives
  Windows a small picture. Sound Mixer looks in the files that browser saved in
  the last few minutes (its cache, on your PC) for the same picture in full
  size, and shows that. It only reads; it keeps nothing and never downloads
  anything.
- For a web app with its own slider, when another app opens a link to it in
  your browser, Sound Mixer reads the new tab's address with UI Automation and
  opens the link in the web app's own window instead. It only reads the address
  bar of a browser window that another app just brought forward.
- The card needs
  Windows 10 (October 2018 update) or newer; on older PCs it doesn't show.
- The microphone switch only turns microphones off and on in Windows. Sound
  Mixer listens to your microphone only while you run a test (up to six
  seconds, or until you click Stop or close the mixer). The sound
  is kept in memory so you can play it back, and is gone when you close the
  microphone's options or the mixer, or start a new test. It's never saved to a
  file or sent anywhere. The level on the microphone's slider is read only while
  the mixer is open. Hold to talk checks whether your shortcut's keys are held
  down, and nothing else you type.
- The microphone lock and its history only watch your microphone's level
  setting. Windows doesn't say which app changed it, so the history names the
  apps that had the microphone open at that moment ("likely Zoom"). The
  history is kept in %LOCALAPPDATA%\SoundMixer\mic-changes.txt (the last 60
  changes) and never leaves your PC.
- A web app you give its own slider runs in a separate copy of its browser,
  kept in %LOCALAPPDATA%\SoundMixer\WebApps. To find the app's web address,
  Sound Mixer reads the browser's own list of installed web apps on your PC
  (or uses a short built-in list of well-known ones). It changes that app's
  Start menu, desktop and taskbar shortcuts, and puts them back when you move
  it back or remove Sound Mixer.
- So the site doesn't keep offering to install it, the web app is also
  installed inside that copy, using the browser's own install (through its
  DevTools, on a hidden copy that only listens on your PC and closes right
  after). The extra shortcuts and Apps list entry the browser makes for it are
  taken away.
- It remembers each app's volume in %LOCALAPPDATA%\SoundMixer\volumes.ini, by
  program name (like spotify.exe). Delete a line to make it forget an app.
- Sending an app to another output needs Windows 10 (April 2018 update) or
  newer. It uses the same switch as Settings > Volume mixer > Output device.
  Credit to the EarTrumpet project, which worked out how to reach it.
- SoundMixer.exe is built from SoundMixer.cs and Mixer.xaml (readable source
  code) by GitHub Actions with the C# compiler that comes with Windows, so
  everyone gets the same file. No admin rights needed.
- "Use it as the Windows volume icon" turns on the Windows setting "Remove
  the volume control icon" for your account only (HideSCAVolume under
  HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer), and
  puts back what was there when you turn it off. Windows lets only
  administrators change that key, so after the usual Windows prompt a second
  copy of SoundMixer.exe makes just that one change and quits.
- It lives in %LOCALAPPDATA%\SoundMixer and keeps a small log there (log.txt).


IF IT DOESN'T WORK
------------------
- A shortcut does nothing: another app may already use it. The log says so
  (paste %LOCALAPPDATA%\SoundMixer\log.txt into File Explorer's address bar).
  Pick another shortcut in the toolkit.
- The microphone shortcut does nothing: another app may use Ctrl+Alt+M. The
  toolkit's Sound page warns about it; pick another shortcut there.
- Nobody hears you: run Test in the microphone's options. If no sound comes
  through, unplug the microphone or its wireless dongle, plug it back in and
  test again.
- The microphone came back on by itself: another app or Windows Settings
  turned it on. Sound Mixer follows that instead of fighting it; press the
  shortcut to mute again.
- Your microphone keeps going back to the same level: the padlock beside its
  slider is on. Click it to unlock, or just drag the slider in the mixer (that
  becomes the new level to keep). Changes made in Windows Settings are put
  back too while it's locked.
- An app keeps turning your microphone down (many call apps do this when
  "adjust microphone volume automatically" is on in their settings): lock it,
  or turn that setting off in the app. Sound Mixer answers an app that keeps
  changing it less often, so the two never fight.
- An app isn't in the list: it shows up once it has made a sound since it
  started. Some apps only open their sound when they play.
- An app didn't move to another output: some apps pick their output
  themselves (Discord, Zoom, many games). Choose the output in the app's own
  settings instead.
- Scrolling on the tray icon does nothing: the icon may be behind the ^ arrow.
  Drag it onto the taskbar (on Windows 11, check that "Keep icon next to the
  clock" is on).
- No volume icon at all: Sound Mixer may have been closed while it was
  standing in for Windows' icon. Start it again, or turn off "Use it as the
  Windows volume icon". Uninstalling it also brings Windows' icon back.
- The media card doesn't show: it only appears while an app shares what it's
  playing with Windows (most browsers, Spotify, Media Player do). Check that
  "Show what's playing" is on in the toolkit's Sound page.
- Clicking the card brings the browser forward but not the right tab: the tab's
  title may not match the song's title. The log says how many tabs it looked at.
- If the installer says it "didn't stay running", Smart App Control or
  antivirus may have blocked the newly built program.
