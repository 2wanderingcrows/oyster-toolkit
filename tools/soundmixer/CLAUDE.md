# Sound Mixer: Max's rules

Read the root `CLAUDE.md` first. These rules are for Sound Mixer only. Checks
that enforce a rule are named in brackets (self-tests that CI runs).

## Media card

- Play/resume only resumes the audio, in place, for every app and source. It
  never brings a window, tab or app forward, switches tabs or takes the focus,
  not even briefly and not as a fallback. If the player ignores it, leave it
  paused and log it, and the card goes back to paused too: it never says
  "playing" over a player that didn't start. Only a click on the card body jumps to the player.
  [ResumeSelfCheck, from Sound Mixer 1.73]
- A card whose page is asleep shows an info icon that says to open it and how
  to keep it awake. Web apps with their own slider are kept awake in their own
  copy of Edge; the browser the user has is never changed. [InstallCheck]
- Like, dislike and shuffle press the app's own buttons in place. The mixer
  stays open and whatever was in front stays in front. [LikeCheck]
- A play or pause press shows at once and never blinks back to the old state.
- The carousel follows Android's Pixel media carousel as closely as possible,
  animations included: a full card plus up to two pills, the app icon top
  left, a draggable scrub bar whose row never shifts the layout. Titles wrap
  in full, in smaller type when long.
- On the desktop the card is as tall as Windows 11's quick settings media
  card, and never grows with its title. A page that sends a whole post as its
  title shows the first paragraph (or the sentences that fit), and all of it
  on hover. [CardHeightCheck]
- Artwork, buttons and text arrive together with the card. The last song's
  artwork never shows for the new song.
- The picture always belongs to the title shown, for every app and browser.
  The picture is read again for the whole song, so one that arrives late
  replaces the old one; an earlier song's picture is held back at the start
  of a new song, even if the mixer was closed. [ArtTrack.SelfCheck]
- A card keeps its slot when its player drops out for a moment.
- "Remove from lineup" holds until that player really starts playing again.
- Soft white is the default card glow.
- Clicking the card jumps to the player's own window or tab, the right one
  even for paused browser tabs and web apps. The media's own title decides: the
  same show, channel or artist in another tab is never enough. [TabJumpCheck,
  PickCheck]
- The card shows what is actually playing. A paused tab never hides one that's
  playing in the same browser. [ToldSelfCheck]
- Tab jumping happens only from Sound Mixer's card. Windows' own quick
  settings media card behaves like stock Windows.

## Mixer

- Sound Mixer is always on: no tile and no On/Off switch anywhere. Pause,
  Turn off all and profiles leave it running.
- Squircles, not circles, in Sound Mixer's design language.
- Columns line up: left icons centered 33 px from the panel's inner edge,
  right-hand buttons centered 28 px from the right edge, app cards with 8 px
  gaps on both sides.
- Every row icon has the same visible size.
- Every app's row says its common name, by one rule for all apps: "VLC", "Edge",
  "Chrome", with no maker, version or library, and never the file or address
  it's playing. Tokens in addresses never reach the log. [NameSelfCheck]
- Expanded boxes (outputs list, mic list, mic options) all use 12 px side
  insets and an 11 px corner radius.
- Mic, master and System sounds use neutral graphite pills. App pills take the
  app icon's color, spread so neighbors are at least 30 degrees of hue apart.
  Pills is the default slider style.
- The live level shade inside a pill ends in a crisp edge, never a soft fade.
  [LevelEdge]
- Keep the glass look and its text as they are. Max has seen firmer cards,
  shadows, scrims and a calmer glow and declined them; don't propose them again.
- No tooltips on the mute, play/pause, like/dislike, card output, Ko-fi or
  settings buttons. The one wanted exception is "Change Output" on each app's
  output button.
- The master volume sits on its own "Master volume" card at the bottom.
- Fits on screen at Leanback's 175% scale: the top is never cut off.
  [FitsShort]
- In Leanback mode every app's slider shows without scrolling whenever it can.
  Sound Mixer starts itself again when the display scaling changes, because
  Windows otherwise stretches it and it never learns the new size.
  [ScreenScale; CI: the Install Sound Mixer step]
- One slider per app: a helper program (steamwebhelper) belongs to its app's
  row. [Helpers.SelfCheck]
- Anything hidden (apps, outputs, mics) can always be brought back from a
  right-click menu. The default output and the mic in use always show.
  [HideDeviceCheck]
- Switching outputs never leaves an app silent. [MoveCheck]
- The microphone is opened only while the user runs a test from its options, and
  the sound stays in memory for the play button, never in a file. Closing the
  options or the mixer stops the test and drops the recording.
  A test's result never moves the layout. [MicTestCheck]
- A slider at 0 looks exactly like a muted one (the x and the gray bar), for apps,
  the microphone and the master volume. Moving it to 0 doesn't mute it. [ZeroCheck]
- Slider drags never make the pointer stutter.
- Never changes a volume or mic level on its own. The mic lock puts the level
  back when something else changes it and logs which app did.
  [ListenerCheck]
- A menu stays open while the pointer is on it. [MenuTipCheck]
- Splitting web apps into their own sliders is opt-in (off by default), and a
  split copy never shows "Install this app" banners. [SplitAllCheck,
  InstallCheck]
- A web app with its own window and taskbar button that has been split has its
  own slider however it's opened, its old taskbar pin and Start entry
  included. A window that was already open is never closed. [OriginalCheck]
- Sound Mixer never goes online, not even for artwork.
- Leanback owns switching sound to the TV; Sound Mixer doesn't duplicate it.
