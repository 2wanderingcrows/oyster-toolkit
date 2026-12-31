# Sound Mixer changelog

## 1.89
- Hear your microphone test back: after a test that picked something up, click the play button beside Test. The recording stays in memory only, and is gone when you close the options or the mixer, or start a new test.
- A microphone test listens a little longer, so there's time to say a sentence.
- A slider at 0 now looks the same as a muted one: the red x on the icon and a gray bar, for every app, the microphone and the master volume.
- A web app with its own slider that got stuck while closing no longer keeps its window from opening again.

## 1.88
- More sliders fit on screen in Leanback mode. The mixer was meant to shrink there so you don't have to scroll, but it only did if Sound Mixer had started after Leanback mode came on. Now it notices when the display scaling changes, in both directions, and is drawn sharp at the new size instead of stretched.
- Steam has one slider instead of two. Its windows play their sound from a helper program, "Steam Client WebHelper", which now belongs to Steam's row. The same goes for any app whose helper is named after it and sits in its folder.

## 1.87
- Test your microphone without opening Windows' sound settings: click the settings button beside its name, then Test, and say something. A bar moves with your voice, and a few seconds later it says whether sound came through. If nothing did (a wireless dongle that needs reseating, say), it tells you that, or that the microphone is muted, at 0%, blocked by Windows or held by another app.
- Sound Mixer listens only during a test, and never keeps or plays what it hears.

## 1.86
- Every app's row now goes by the app's common name: Chrome, Edge and VLC instead of Google Chrome, Microsoft Edge and VLC media player.
- What an app is playing never becomes its name. Some players name their sound after what they're playing, so Plezy's row showed a file name with a Plex sign-in token in it, and VLC's could end in "(LibVLC 3.0.24)".
- Sign-in tokens in web addresses are kept out of Sound Mixer's log, and any already in it are removed.

## 1.85
- The media card keeps its size whatever the title. Some web pages (a post with a video, say) send their whole text as the title, which made the card more than twice as tall. A long title now gets slightly smaller type so it fits, and a whole post shows its first paragraph. Point at the words to read all of it.

## 1.84
- With the App colors sliders, the moving shade that shows the live sound level now ends in a crisp edge instead of a soft fade.
- Closing a web app that has its own slider and opening it again right away now always brings back its own window. Its browser copy could still be shutting down and miss the request, which left the app open inside the browser.

## 1.83
- A web app you gave its own slider now gets it however you open it. Edge puts web apps like YouTube Music on the taskbar and in Start in a way Sound Mixer can't change, so its old button still opened it inside Edge, on Edge's slider. Now its own window opens instead, in Edge, Chrome and Brave, also for apps that open when you sign in to Windows. A window that's already open is left alone until you close it.
- While such an app does play inside the browser, Sound Mixer no longer mistakes it for the one with its own slider.

## 1.82
- When a browser has put a page to sleep and play can't start it, its media card now shows a small info icon. Point at it to see what to do: open the page once, and add its site to the browser's list of sites to keep active.
- Web apps with their own slider that run in Edge no longer go to sleep after a long pause, so play works right away. Sound Mixer sets this only in the app's own copy of Edge, never in the Edge you browse with.

## 1.81
- The media card no longer keeps saying "playing" when a player didn't start. Edge puts a page it hasn't used for a while to sleep, and a sleeping page can't play until its window is shown. The card stayed on "playing" with no sound; now it goes back to paused after a few seconds. The README says how to keep a site awake in Edge.

## 1.80
- Clicking a media card opens the exact video or episode it shows. With two episodes of the same show open in different windows, it could open the other one, because the show's name was enough. Now every window's tabs are checked and the title decides.
- The card shows the tab that's playing. When a second tab in the same browser was paused last, the browser kept telling Windows about that one, so the card showed a paused video while another played. Sound Mixer now notices and asks the browser for the playing one.

## 1.79
- With the App colors sliders, the color now runs right up to the knob. A thin sliver of the darker bar showed above and below the knob's left side.

## 1.78
- Clicking a media card always opens the right tab, also when the browser needs a moment to list its tabs. Before, its window could come forward on another tab.

## 1.77
- The media card's picture now always belongs to the song or video it names. A browser (Edge or Chrome playing YouTube, say) tells Windows the new video's title before it has the new picture, and Sound Mixer could keep showing the last video's picture for the whole video. Now it keeps checking, and swaps in the right picture as soon as the player has it. Until then the card shows no picture rather than the wrong one.
- This works even if the mixer was closed when the video changed.

## 1.76
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.

## 1.75
- The media card is the right size again. Another player's card (one of the slim cards at the side, or one out of sight) with a long title made the whole card and its side cards just as tall, with a big empty space above and below the words, and quitting Sound Mixer didn't help while that player was open. Now the card is only as tall as what's on it, and it changes height smoothly when you switch players.
- Sound Mixer is in the Start menu with its own icon, so searching for "Sound Mixer" or "soundmixer" finds it. Opening it there opens the mixer.

## 1.74
- Fixed a rare mix-up where Sound Mixer could take one running app for another. Windows soon gives a closed app's number to a newly started one, and Sound Mixer remembered details (like which browser copy a process belongs to) by that number alone. A web app's browser copy could then be left running after Sound Mixer closed it, or another browser window taken for it. It now checks the process is still the same one before trusting what it remembered.
- Closing a web app's hidden browser copy after installing it now keeps going until every part of it has really closed. Browsers start new helper processes while they close, and one pass could miss them.

## 1.73
- Play on the media card now only resumes the media. It never brings the app or browser forward, never switches tabs and never takes the focus, not even for a moment. Only clicking the card itself takes you to the player.
- If a player says yes to play but stays paused (Edge does this with a tab it has put to sleep), Sound Mixer asks it again and tries Windows' play/pause toggle, and that's all. If it still won't play, the card goes back to paused.
- The microphone's lock now sits beside its settings button, so the microphone slider is as long as the app and master volume sliders and lines up with them.

## 1.72
- A web app with its own slider (YouTube Music, say) no longer shows its site's "Install" banner as if it weren't installed. Sound Mixer now installs the app inside the app's own browser copy too, quietly and once. Apps you split before get this the next time their window is closed.
- The browser's extra shortcuts and Apps list entry from that install are taken away, so your Start menu and desktop look the same as before.

## 1.71
- Pills sliders: the microphone, master volume and System sounds sliders are now a neutral graphite, so they never look like one of your apps.
- Pills sliders: apps whose icons share a color (3CX, Edge and Steam are all the same blue) no longer get look-alike sliders. Going down the list, an app whose color is taken uses its icon's second color if it has one (Edge turns green), and colors that are still too close are nudged apart while staying near each icon's own color.
- App icons beside the sliders are a little bigger and always the same size. Icons with empty space around them (like Steam's) no longer look smaller than the rest.
- Pills sliders: the knob now meets the bar with no hairline gap. Its faint shadow, which looked like a thin dark seam around it, is gone, and its edge covers the bar's edge.
- The media card's hover glow is now soft white by default. If you picked a glow color before, you keep it.

## 1.70
- Pressing play on the media card now resumes the player where it is, for every app and browser tab. It never brings the player's window forward anymore. Before, a YouTube tab Edge had put to sleep after a long pause would open in front of you and still not play.
- When an app or tab says yes to play but stays paused, Sound Mixer asks it once more and then presses the player's own Play button for you, the way a screen reader would. A tab behind other tabs is shown in its window just long enough for that, and the tab you were on comes back. The window stays behind whatever you were using.
- A player that says it's playing but makes no sound is now nudged with pause and play instead of having its window brought forward.

## 1.69
- Pills (the thick sliders in each app's icon color, before called App colors) is now the default slider style, including for anyone who never picked one. Anyone who chose the old Standard style keeps it, now called Classic.
- App colors sliders: the round knob now sits flush against the bar. The thin light ring around it, which looked like a small gap between the knob and the colored bar, is gone, and the knob's shadow is softer.

## 1.68
- The media card's play/pause button no longer blinks between play and pause after you click it. It changes once, right away, and stays that way while the player catches up. It only switches back if the player really didn't start or stop.
- A quick play then pause on the media card now always ends paused, even when the player is slow to report back.
- App colors sliders: the live sound level shade now starts right at the left end of the slider and follows its rounded start, instead of beginning a little way in. It fades in softly at very low levels, so there is never a thin bar.

## 1.67
- Fixed a thin vertical bar at the start of App colors sliders (Microsoft Edge, Master volume) while sound was playing quietly. The live level shade now starts inside the bar and stays hidden until it is wide enough to look like a small pill.
- Muting or unmuting an app plays the toolkit's soft switch click (a little higher for unmute). It follows Click sounds in the toolkit's Appearance settings and stays quiet while your output is muted.

## 1.66
- "Support on Ko-fi" is now the very top item of the tray right-click menu, with a line under it.

## 1.63
- Hide microphones you never use: right-click one in the microphone list (under the microphone's name) and choose Hide from list. The microphone in use always shows.
- Outputs use the same words: right-click one in the outputs list and choose Hide from list.
- Bring a hidden output or microphone back by right-clicking the output's name at the top of the mixer, or the microphone's name, and choosing Show with its name. This works even when the list has nothing else left in it.

## 1.62
- The microphone's options box and its list of microphones now span the panel with the same space on the left and right as the output list, so every expanded box lines up.

## 1.61
- Each app's output button is a rounded square instead of a circle, matching the mixer's other buttons.

## 1.60
- The media card is as tall as Windows 11's own media card in quick settings again, with a little more room around the title. In Leanback Mode (or any screen scaled above 125%) it stays as short as in 1.58, so every app's slider still fits.
- Each app's output button is a little smaller, so it no longer crowds the slider's knob below it. It stays lined up with the other buttons on the right.
- The media card no longer shows the last video's picture for a new one. Chrome and Edge tell Windows the new video's name before they have its picture, and until then still hand over the old one; Sound Mixer took that as the new video's picture and kept it, and then found a sharper copy of the wrong picture too. Now a picture that's the same as the last song's is read again for a few seconds until the new one arrives, and a sharper copy is only used while it still matches the picture Windows has.

## 1.59
- Everything in the mixer lines up in two columns: the output's tile, every app's icon, the microphone and the master volume's speaker on the left; the settings button, every app's output button, the microphone's settings and lock, and the master volume's percent on the right. The app cards have the same gap on both sides, and the scroll bar no longer pushes them in.
- Each app's output button now looks like the media card's: a round button with the output's icon, no arrow, and the same soft shade under the pointer. Its tooltip says "Change Output". It opens the outputs menu over the mixer instead of a list between the sliders, and the menu closes when you pick one.
- The output button on the media card is gone (each app's row has one). In its place, a shuffle button for players that have shuffle: filled while shuffle is on for apps that tell Windows (Spotify), or YouTube Music's own Shuffle button.
- Like, dislike and shuffle show up together with the rest of the card when a song changes, instead of popping in a few seconds later. Sound Mixer remembers which players have them, and keeps them in place while it rereads the page.
- Sharper pictures for songs and videos playing in Chrome or Edge. Browsers only give Windows a picture of about 150 px, but they keep the full-size picture the page showed in their own saved files. Sound Mixer now looks there for the same picture in full size. It reads files already on your PC and never goes online. When the page never loaded a big picture (YouTube Music's mini player, say), the small one stays.
- With more than one microphone plugged in, the microphone's name opens a list of them, like the output list at the top. Pick one to make it the microphone every app uses.
- A Reset button at the bottom right, in place of "Windows mixer", like the one in Windows' own volume mixer: every app goes back to the default output at full volume, and Sound Mixer forgets the volumes it remembered.
- The "App colors" style shows the live sound level on each slider too, as a slightly deeper shade of the slider's own color, quieter than the standard style's.
- The microphone's click and the volume sound now play even when nothing has played for a while. A wireless or USB headset goes to sleep when nothing plays, and a short sound was over before it woke up. Now, when nothing has played lately, the sound starts with a short silence for the headset to wake up in.
- A link to a web app that has its own slider (YouTube Music, say) opened from another app now opens in that web app's window, not in a new browser tab. The browser tab closes, and if the web app was already open, its older window closes, so there's one window playing the link and it stays on its own slider. Turn off "Open links in their web app" in the toolkit's Sound Mixer settings to keep links in the browser.
- When the click or volume sound plays while the output is muted or at 0%, the log says so (at most every 10 minutes), so a silent click can be told apart from a sleeping headset.
- "Colours" is now spelled "colors" everywhere.

## 1.58
- In Leanback Mode (or any screen scaled above 125%), the whole mixer shrinks a little so every app's slider shows without scrolling, and nothing is cut off. It never goes below 125% of normal size.
- The media card is shorter. It had grown far taller than its words: a glow layer behind the card kept the height of the tallest title the card had ever shown, so a card that once had a long title stayed that tall, with an empty band above and below. It now fits what's on it, and its padding is a little slimmer.
- Rename an output: right-click it in the outputs list (or under an app's output pill) and choose Rename. The name changes in place; Enter keeps it, Esc doesn't. Your name shows everywhere in Sound Mixer, with Windows' own name underneath. Right-click and choose Use Windows' name to go back.
- Switching outputs (say from speakers to your headset) now moves the sound straight over. Before, an app could stay silent on the new output until you touched its volume: Windows starts the app's sound there at whatever level it last had on that output, which could be muted or 0%, and Sound Mixer sometimes made it worse by handing over a level remembered from a silent leftover stream. The new output now gets the level the app was really playing at, whether or not "Remember volumes" is on.
- An app's slider shows the level of the sound you're hearing, not a silent leftover stream on another output.
- Muted is much easier to see on the tray icon: it turns grey with a round red badge and a white x, instead of a small green x.

## 1.57
- The glass background is on by default. Turn it off with Glass background on the Sound Mixer page in the toolkit.
- The toolkit's Tint setting (Appearance) sets how strong the accent wash at the top of the mixer and its menus is: None takes it away, More makes it richer.
- The mixer stays open while you use the toolkit's settings window beside it, and shows each change as you make it, including the accent, light or dark, and tint. It closes as usual once you click anywhere else.

## 1.55
- The microphone's options button is now just a settings icon; the shortcut shows inside the options.
- No tooltips on the Ko-fi and settings buttons.
- Hide outputs you never use, like Steam's virtual speakers: right-click one in the outputs list or under an app's output pill and choose Hide this output. It leaves every list in Sound Mixer, including the media card's output menu. Right-click any output and choose Show with its name to bring it back.
- Pressing play and pause on a card a few times in quick succession no longer closes Sound Mixer. A check meant for a player that ignores play (it brings the player's window forward to wake it) mistook your own pause for that and pulled the browser to the front. Only the last press is checked now, and it never undoes a pause.
- A button you click no longer keeps a coloured ring around it afterwards. Pressing like or dislike on the media card left a ring on it, because the player's window took the front for a moment and Windows handed the button the keyboard's focus when Sound Mixer came back. Buttons now take the focus (and show the ring) only when you move to them with the keyboard.
- The small play and pause button on each slim side card now looks like the big one: a solid round button inside a see-through ring.
- No more tooltips on the mute buttons (apps, microphone and master volume) or on play, pause, previous and next.

## 1.54
- Like and dislike on the media card for Spotify, YouTube Music, YouTube, Pandora, Deezer, TIDAL and SoundCloud. The buttons show whether the song is already liked and press the app's own button without bringing its window forward. They only appear where the app's buttons can actually be reached.
- A new play and pause button: a round white button inside a see-through frosted ring, so it covers much less of the artwork.
- Cards keep their place in the carousel. Going to the previous song in YouTube Music no longer moves its card to the far end.
- The slim side cards show their app's icon at the top.
- Small pictures (browsers send about 150 px, and only about 84 px tall for videos) are enlarged with a sharper filter, so the card and side cards look cleaner. Detail the picture doesn't have can't be added.
- Each app's output label is now an icon of the device it plays on (headset, speakers, screen) instead of the word "Default". The "Default" row in the output menu shows the default device's own icon too.
- Web apps with their own slider no longer say "(own slider)" in the card's tooltip.
- The microphone's own tray icon is no longer forced next to the clock. It stays under the ^ arrow unless you drag it out; if Sound Mixer had pinned it, it goes back under the arrow once. The speaker icon still stays by the clock.
- Pressing like or dislike keeps Sound Mixer open, even when the player's window pulls itself forward.
- The like, dislike and output buttons on the card, and the output icon above each app's slider, no longer show tooltips.
- A "Level change history" switch in the microphone options shows or hides the list of recent level changes under the microphone slider.

## 1.53
- Right-click menu text is crisper and lighter: rows with an icon now use Windows' own ClearType text instead of plain grey smoothing.
- Changing the volume from outside the mixer (a mouse wheel, volume keys, another app) moves the mixer's output slider straight away, notch by notch. Before, the slider only caught up once a second, so it trailed behind the wheel.
- The background gradient now starts at the top of the mixer panel (the output name and sliders), now that the media cards show their own artwork. Before, it started up behind the media card and reached the panel already half faded.
- Right-click menus wear the same background as the panel: your accent colour washed in from the top. They follow the toolkit's light or dark mode instead of the taskbar's.

## 1.52
- Clicking the card for a browser tab now always opens that tab, even when the video is paused, another tab is in front in that window, or the window is minimized. Before, it could bring the browser back on whatever tab was showing, such as a New Tab page.
- The output name at the top of the mixer and on the Master volume card shows the headset or speaker's own name (such as PRO X 2 LIGHTSPEED) when several outputs are all called Speakers.
- The output button at the top right of the media card is now just the output's icon (headset, speakers or screen), in a small circle that mirrors the app icon on the left. Point at it to see the device's name; click it to change where the player's sound goes.
- If you press play on the card and the player doesn't really start, or says it's playing but no sound comes out (a browser web app like YouTube Music that went quiet after a long pause while minimized), Sound Mixer brings its window forward to wake it and asks it to play again. Play presses and what happened go in the log.
- Media card pictures are shown as sharp as the player sends them: no more blurring of mid-size pictures, full size kept up to 1200 px, and a picture that arrives a moment after the song's name is picked up. Chrome and Edge only give Windows a small picture (about 150 px) for web players, so those stay softer than desktop apps like Spotify.

## 1.51
- A player you take out of the lineup (right-click, Remove from lineup) stays out until it truly starts playing again: it has to be paused for a few seconds and then play. Players that flicker between playing and paused, or that briefly drop off Windows' list (such as a tab in Aloha or another browser loading its next video), no longer pop straight back.
- When a browser has several tabs with media, the card follows the one that's playing instead of switching between tabs.

## 1.50
- New advanced setting, Split all installed web apps (off unless you turn it on): every web app installed in Chrome, Edge or Brave, like YouTube Music or Spotify, gets a slider of its own, and ones you install later are split within a minute. Each opens in a separate copy of its browser, so you sign in to each once, and it uses more memory while open. Turning it off moves them back; ones you split yourself from the mixer stay split.
- The small play/pause on each slim side card sits on the same line as the full card's previous, bar and next buttons.
- The small i beside a browser's name now also points to that setting.

## 1.49
- Clicking the card of a web app in its own window (like YouTube Music) opens that window even while it's paused, instead of the browser's main window.
- Right-click a card or side card and choose Remove from lineup to take that player out of the carousel. It comes back the next time it starts playing.
- A long title wraps onto as many lines as it needs instead of losing its end.
- Dragging the bar no longer nudges the card's contents: the times take the buttons' place on the same line.
- Headsets that call their output plain speakers (such as Logitech's PRO X 2) get the headset icon everywhere outputs are listed: a device with both an output and a microphone counts as a headset.
- Each slim side card has a small play/pause button at its foot, so every player can be paused or resumed without bringing it to the middle.
- The tray icon's menu has Sound Mixer settings, which opens its page in the toolkit's settings. Windows' own page is now called Windows sound settings, in the menu and at the foot of the mixer.
- Play and pause on the card work for web apps like YouTube Music while their window is in the background.
- The slim side cards are wider and fully rounded on both sides (they used to be a cut-off slice of a full card), and the full card is a little narrower, closer to the Pixel's proportions.
- While a web app like YouTube Music plays through a browser's slider, a small i beside the browser's name explains how to give the web app a slider of its own.
- App sliders are as smooth as the master volume and microphone sliders: their volume is set in the background with only the newest level sent, and the mixer no longer re-reads every app while you drag, so they don't lag or jump back.
- The card's "Go to" tip waits a few seconds before showing, so it doesn't pop up while you're just passing over the card.
- The output button names outputs that share a name (several "Speakers") by their hardware, such as a headset, and ticks the one the player really plays on.
- The media card is redesigned after the media player on Pixel phones (Android 17). The song or video's picture now fills the whole card, much bigger than before, with the title, artist and a big play or pause button over it.
- Several players at once become a carousel: the one you're controlling is the full card, and the others wait as slim cards on each side. Click one, drag the card sideways, swipe with two fingers on a touchpad, or scroll the mouse wheel over it to switch. The cards glide between sizes on a soft spring.
- A bar under the title shows how far along the song or video is. It ripples gently while playing and goes flat when paused. Drag it to jump to another spot, where the player allows it (Spotify, YouTube and most browsers do). While you drag, the times show at each end.
- The app's icon sits at the top left of the card, and a button at the top right shows where it's playing. Click it to move that app to other speakers or headphones, or choose Cast to a device to open Windows' Cast panel for a TV or speaker.
- The play button is a capsule while paused and squares off while playing, and it eases between the two.
- The glow around the card stays on while the pointer is anywhere on it, buttons included.
- Small pictures, like the video stills browsers send, are softened instead of looking blocky.

## 1.48
- New tray icon: a slider above a speaker. The lines are white on a dark taskbar (dark on a light one), and the knob, speaker and sound waves are a bright green, so it stands out next to the clock.
- The knob slides along the line as you change the volume. Muted, an x takes the place of the sound waves.

## 1.46
- Right-click an app in the mixer and rest the pointer on Hide from mixer: the menu and its tooltip now stay open until you pick something or click away, like Windows' own menus. Before, the menu closed by itself as soon as the tooltip appeared.
- The same fix for the tray icon's menu: resting on Support on Ko-fi no longer closes it.

## 1.45
- The top of the mixer is no longer cut off when the screen is short, such as in Leanback mode at 175% scaling. The apps list now takes only the room that is left, and still scrolls when it needs to.
- On a very short screen the media card folds away until there is room for it again, and if even that isn't enough the whole mixer scrolls instead of going off the screen.
- Opening the output list or the microphone's options keeps the mixer on screen too.

## 1.44
- Sound Mixer hears volume and microphone changes the moment they happen again. Since 1.26 Windows' change notices never reached it, so it only noticed every second or two: the tray icon's mute x, the mixer's sliders and the mic lock now follow a change from the keyboard, Windows or another app right away.
- With the mic lock on, a level another app sets is put back in well under a second.

## 1.43
- Give a web app like YouTube Music a slider of its own: right-click Chrome's (or Edge's) row and choose "Give YouTube Music its own slider". It then opens in a window of its own, with its own row, name and icon in the mixer, while your other tabs stay under Chrome. Sign in there once. "Move back into Google Chrome" on its row undoes it.
- While a web app is the only thing Chrome or Edge is playing, the browser's row shows that app's name and icon.
- The media card follows what's playing: when you pause one video and start a song somewhere else, the card switches to the song by itself, so play, pause and skip control what you're listening to.
- The shortcuts for the app in front work on a web app with its own slider.

## 1.42
- Buttons no longer keep a coloured border after you click them. Before, a button that opened another window or closed the mixer (like "Windows mixer") showed the border again the next time the mixer opened. Now a mouse click never gives a button the keyboard focus, so there's nothing to come back. As in Windows, the border only shows when you move around with Tab or the arrow keys.
- Long names wrap onto a second line instead of being cut off with "...", like a microphone called "HyperX Cloud III Wireless".

## 1.41
- When your speakers or headphones are muted, the tray icon shows a small x in its corner, like Windows' own speaker icon. It changes the moment you mute or unmute, from the keyboard, Windows' sound flyout, another app or the mixer.
- The tray icon is a little sharper at every display scale.

## 1.40
- Text inside any button or switch follows the light and dark theme (it fell back to Windows' classic black when it didn't pick its own colour), and the self-test checks all of Sound Mixer's text for contrast in both themes.
- Grey and accent-coloured text (the output an app plays on, Put back, Clear) is a little stronger where it was too faint.

## 1.39
- Dragging the microphone slider no longer makes the pointer stutter. Some headsets and USB microphones take a moment to accept each new level, and Sound Mixer used to wait for every single step of the drag. It now sends only the newest level, a few dozen times a second, in the background, so the slider and pointer stay smooth. The output slider works the same way.

## 1.38
- Right-click an app in the mixer and choose "Hide from mixer" to leave it out of the list, for apps whose volume you never change. Its row folds away smoothly, and the app keeps playing at the volume it has. Hidden apps stay hidden after a restart.
- To bring one back, right-click any app and pick "Show" with its name, or press Show next to it under Hidden apps on the Sound Mixer page in the toolkit.

## 1.37
- The app list no longer shows rows you don't need: Sound Mixer itself (it showed up after playing its volume-change sound), the other Oyster Toolkit apps, PowerShell and other script windows that only make a sound while a background script runs, and System sounds. System sounds is still in Windows' own mixer (the "Windows mixer" link at the bottom).

## 1.36
- Tooltips in the right-click menus (such as the Ko-fi one) now look like the other tooltips: Windows 11 colours and rounded corners, just above the item, after half a second. They were the old yellow box.

## 1.35
- A new slider style, "App colours". Each app gets a thick pill slider in the colour of its own icon: a light tint up to the volume, a deeper shade of the same colour after it, and a big dark round knob. The volume number still shows above the knob while you point at it. The output and microphone use your slider colour. Pick it under Sound Mixer > Sliders > Style in the toolkit; the standard slider is still the default.
- A new "Glass background" switch: the mixer turns to frosted glass with soft pools of your accent colour glowing through it, and each app sits on its own see-through card. It works with either slider style.

## 1.34
- The Ko-fi button says "Support on Ko-fi" again, and "If you're feeling generous :)" appears when you point at it. The text can no longer be clipped at the edge.

## 1.33
- The Ko-fi button now says "If you're feeling generous :)", and wraps onto a second line instead of being cut off when space is tight.

## 1.32
- Tooltips appear a little sooner (about half a second after you point at something, instead of nearly a second).

## 1.31
- The right-click menu's text uses Segoe UI, the font Windows uses for menus drawn this way, so letters sit cleanly on the pixel grid instead of looking a little chunky.

## 1.30
- Clicking a button, switch or slider no longer leaves a blue focus ring around it. Like Windows, the ring only shows when you move around with the keyboard.
- Tooltips sit just above what you're pointing at, close to it, the way Windows shows them (below it only when there's no room above).

## 1.29
- The media card sits closer to the mixer below it, with the same small gap Windows leaves between its media card and Quick Settings.

## 1.28
- The app list matches Windows' volume mixer more closely. Store apps go by their own name and icon, so Microsoft Teams shows as Microsoft Teams instead of "Microsoft Edge WebView2", and Settings is left out, as Windows does.
- Tooltips wait a moment before they appear, also when you move from one control to the next, and always show in the same place: centred just below what you're pointing at (above it near the bottom of the screen).
- The tray icon's right-click menu: menu text is as crisp as in Windows' own menus. It was drawn while the menu faded in, when Windows smooths text less sharply, and stayed that way; now the menu redraws its text once it is fully shown.

## 1.27
- The tray icon's right-click menu now looks like the ones Windows itself shows from the taskbar: the same solid surface, rounded corners, border and shadow, 32-pixel rows with the Segoe UI Variable font and Fluent icons, a soft rounded highlight and full-width separators. It follows the taskbar's light or dark mode, as Windows' own menus do.
- The menu opens centred over the icon you clicked, just above the taskbar (or beside it, when the taskbar is on another edge), and rises gently into place. It always stays fully on screen, at any display scaling.

## 1.26
- Lock your microphone's level: click the new padlock at the end of the microphone's slider. If an app or Windows changes the level, Sound Mixer gently glides it back to the level you chose. An app that keeps changing it gets answered less and less often, so the two never fight. Drag the slider yourself to pick a new level to keep.
- A short history under the microphone's slider: when the level changed, from what to what, the app that likely did it (Windows doesn't say which app it was, so it names the apps using the microphone at that moment), and whether the lock put it back. Repeats from the same app are counted on one line. Clear it with one click.
- The accent colour wash now starts at the top of the media card when the card is showing and flows down into the mixer, so both read as one. Without the card it starts at the top of the mixer as before. It glides over when the card comes or goes.
- The tray icon's right-click menu is never cut off at the edge of the screen.

## 1.25
- Tooltips in the mixer look like Windows 11's own: a small rounded box in Windows' light or dark grey.

## 1.24
- New media card at the top of the mixer, like the one in Windows 11's volume flyout: the song or video that's playing, its picture, the app it's playing in, and previous, play or pause, and next. With more than one player, arrows switch between them. It hides when nothing is playing.
- Previous and next also work on pages that don't offer them to Windows, such as a YouTube video with a queue, while that tab is the one showing in its browser window: Sound Mixer presses the page's own button. (Windows' own card greys them out there.)
- Click the card to go straight to the browser tab or window that's playing it (the trick from Media Tab Jump).
- A soft glow lights up around the card while your pointer is on it, with the same colours, brightness and size choices as Media Tab Jump's glow. If you had changed those for Media Tab Jump, the card starts with your choices.
- You can turn the card or its glow off on the Sound Mixer page of the toolkit app (Media card).
- The card reads Windows' media controls in the background, so the mixer and its sliders never wait on it. If a player stops answering, only the card hides.

## 1.23
- The volume slider at the bottom now sits on its own card titled "Master volume", with the output's name beside it and the level in percent on the right, so it no longer looks like one more app.

## 1.22
- The main volume slider moved from the top of the panel to the bottom, just above Sound settings and Windows mixer, so it sits right next to the taskbar. The output picker stays at the top.

## 1.21
- In dark mode, the list of outputs under an app ("Play ... on") and the output list under the header now use light text. Before, the names were black on the dark panel and hard to read.
- When several outputs share a name, such as three called "Speakers", each one now shows its sound card or adapter on a second line so you can tell them apart.
- Long output names wrap to a second line instead of being cut off.

## 1.20
- New "Check for updates" in the tray icon's right-click menu. It opens the toolkit's Updates page, or, if you installed Sound Mixer on its own, the new Oyster Toolkit updates window.
- Installed on its own, Sound Mixer now updates itself automatically, like the rest of the toolkit. You can turn that off, check now, or update now in Oyster Toolkit updates (Start menu).

## 1.19
- The volume number above a slider is now shown in full on every slider, including the main Speakers slider under the header. Before, the bubble was cut down to the size of the knob.

## 1.18
- The tray icon's right-click menu now looks like the toolkit's: rounded, with an icon beside each item, light or dark to match your theme. It opens in the same place as the toolkit's menu and closes when you click anywhere else.



## 1.17
- The volume number bubble above a slider is no longer cut off at the top of the app list.
- Removed the slider glow option; sliders are always drawn without it.

## 1.16
- The microphone button in the mixer is now a green tile with a microphone while the mic is on, and a red tile with a slashed microphone while it is muted, with a soft fade between them. The tooltip says which state it is in.

## 1.15
- The volume number now appears in a small bubble above the slider's knob when you point at a slider or drag it, like Windows, instead of a number beside every slider. The sliders are a little longer as a result.
- The slider glow is softer and wider, with a gentle halo around the knob.

## 1.14
- Keeps its icon next to the clock on Windows 11. Windows sometimes tucks new tray icons under the ^ arrow, for example after an update; Sound Mixer now puts its faders back beside the wifi and sound button each time. Turn it off with "Keep icon next to the clock" on the Sound page of the tray app. Windows 10 doesn't let apps do this, so there the switch is hidden.

## 1.13
- The pointing-hand cursor is gone; buttons and toggles keep the normal arrow and show a soft shade when you point at them.

## 1.12
- The Ko-fi tooltip now says "If you're feeling generous, anything is appreciated!"

## 1.11
- The app list in the mixer scrolls smoothly with the mouse wheel and touchpad instead of jumping. It follows the toolkit's Motion switch and Windows' Animation effects setting.

## 1.10
- A small Ko-fi cup button next to the settings gear in the mixer. It turns pink when you hover it.

## 1.9
- The tray icon is easier to see on a big screen: solid, thicker sliders and bigger two-tone knobs.

## 1.8
- Added Support on Ko-fi to the tray menu.

## 1.7
- Changing the main volume plays the same sound Windows does, once you let go of the slider or stop scrolling on the icon. Turn it off in the tray app (Sound page, The mixer).

## 1.6
- The sliders are a little darker, so the filled part stands out.
- Slider colours: pick a gradient (Ocean, Sunset, Aurora, Forest, Graphite), a single colour, or your Windows accent colour, with an optional soft glow. Colours change with a smooth fade.
- The separate microphone icon in the tray is turned off once with this update, since the mixer has its own mute button. You can turn it back on in the Microphone settings.

## 1.5
- Part of Oyster Toolkit now, the new name for Windows Unlocked Toolkit. Your settings, and whether it's turned on or off, carry over.

## 1.4
- No more number above the knob while you drag; the volume next to each slider is now bolder and darker, so it's easier to read.

## 1.3
- Mic Mute is part of Sound Mixer now. Ctrl+Alt+M mutes every microphone in every app, with the small "Microphone off" pill on screen, hold to talk, the soft click and an optional microphone icon in the tray.
- If you had Mic Mute, your shortcut and settings come along and the old tool is removed. Your microphone stays muted or on as it was.
- A small button beside the microphone's name in the mixer opens its options: press to mute or hold to talk, the pill, the click sound and the tray icon. It slides open smoothly.
- The microphone button in the mixer mutes every microphone, not just the main one. Dragging the microphone's slider no longer unmutes it.
- The pill fades in and out instead of popping up.

## 1.2
- Sliders work like Windows 11's: the pointer stays an arrow, the dot in the knob grows when you point at it and shrinks a little while you hold it, and the volume shows above the knob while you drag.
- The mixer closes with a short fade and slide toward the taskbar instead of vanishing.

## 1.1
- A new tray icon: three mixer faders with teal knobs that follow the volume (crossed out when muted), so it's easy to tell apart from Windows' speaker.
- On Windows 11 the icon goes on the taskbar next to the wifi and sound button the first time it runs, instead of under the ^ arrow.
- Windows 10: a new switch, "Use it as the Windows volume icon", hides Windows' speaker and turns Sound Mixer's icon into one. Windows asks for your OK when you switch it, since only administrators can change that setting. Turning it off, or turning Sound Mixer off, brings Windows' icon back.
- The mixer opens cleanly when you click the icon, with no flicker, and is ready the moment Sound Mixer starts.
- The list of outputs and each app's output menu slide open and closed smoothly, without the mixer flashing.

## 1.0
- First version: a volume mixer in the tray. Set each app's volume, see what's playing, send an app to other speakers or headphones, and switch the output for everything in one click.
- Shortcuts for the app in front: Ctrl+Alt+PageUp and PageDown change its volume, Ctrl+Alt+End mutes it. Ctrl+Alt+Insert switches to the next output.
- Scroll on the tray icon to change the volume, middle-click it to mute.
- Apps get back the volume you gave them the next time they make sound.
- Pin an output, like your headphones, to switch to it whenever it connects.
- The microphone sits right below, and works together with Mic Mute.
