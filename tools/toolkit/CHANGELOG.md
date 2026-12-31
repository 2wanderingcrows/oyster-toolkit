# Toolkit tray app changelog

## 2.38
- Removing the toolkit no longer fails when Windows happens to be reading its Start menu shortcut at that moment. It waits and tries again.

## 2.37
- Scrolling in the settings window no longer hitches. Once a second the toolkit checks which tools are running, which held the page still for a moment in the middle of a scroll. The check is much lighter now and waits until the page has stopped moving.
- Pages come to a clean stop. Before, the last few pixels of a scroll crept along one at a time with pauses in between.

## 2.36
- Window Tabs page: new "Apps' own menu items" switch, for the per-app sections in a group's taskbar menu.
- Help: "Where are my apps' own right-click items when they're grouped?"

## 2.35
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.
- The Help page's answer about Windows Defender no longer says the toolkit is built on your PC.

## 2.34
- The settings window no longer flashes white the first time you open it after the toolkit starts. 2.33 fixed this for opening it again, but the first open could still show a white frame now and then.

## 2.33
- The settings window no longer flashes white as it opens, whether you open it from the tray menu's Open Oyster Toolkit or the panel's gear. It now waits until it's fully drawn before it appears, then fades in softly.

## 2.32
- A tool that's switched on now comes back by itself if its program stops running. Before, a tool that was ended from outside (or quit without a crash report) stayed gone until the next sign-in, while its tile said "On, starting". The toolkit now starts it again once it has been missing for 20 seconds.
- This covers Sound Mixer, Window Tabs, Focus Guard, AutoZoom and Game Mode. It never happens while the toolkit or that tool is paused, while the tool is being turned on or off, or during an update. If a tool keeps stopping, the toolkit tries three times in an hour and then leaves it alone, and the log says so.

## 2.30
- Live previews in settings. They change as soon as you flip a setting:
  - Window Tabs: a window with its tabs and its taskbar button, showing tab style, the + button, compact tabs, tab colors, glass, the taskbar badge and its size.
  - Focus Guard: the page a blocked site shows in the mode you're editing.
  - Sound Mixer: the "Microphone off" pill on a little screen, at the top or just above the taskbar.

## 2.29
- Leanback Mode's quick menu is now yours to set up. Under Quick menu, a small dial shows your menu: click a spot to choose what it does (an action, an app to open or keys to press), its icon and its color, move it left or right, or remove it. Add a spot (up to 8) or reset to the menu it came with.
- Pressing Y in the quick menu on the TV opens this page at the quick menu.
- Help has a new entry on changing the quick menu.

## 2.28
- Scrolling in the settings window is smoother. On PCs with an NVIDIA graphics card, the settings window drew everything on the CPU, which couldn't redraw the glass look fast enough to keep up with the screen; it now uses the graphics card while it's open. The tray panel, menus and tooltips still draw on the CPU.
- A mouse wheel notch now eases in and out, and quick notches in a row build up speed and coast to a stop instead of starting over each time. Touchpad scrolling stays right under your fingers.

## 2.27
- Sound Mixer is always on now. Its tray panel tile and its On/Off switches are gone, Pause 1 hour and Turn off all leave it running, and profiles no longer switch it. If you had turned it off, it comes back on by itself.
- The microphone tile stays, and keeps working while the toolkit is paused.
- New tray panel order: Desktop/Leanback mode, Focus Guard, Window Tabs, Game Mode, Microphone, AutoZoom, Defender. Your panel takes this order once; you can still drag tiles around afterward.

## 2.26
- Settings pages are about settings now. The intro paragraphs under each tool's name are gone, apart from a short line where it explains how a page works (AutoZoom, Privacy and security, Profiles).
- Sound Mixer's page no longer has the big "Playing on" banner or the note under it. "Open the mixer" is a small link beside the Sliders heading, so you can still watch style changes as you make them.
- Game Mode's banner is gone; turn a mode on or off from its own card. Window Tabs' banner is a plain "Open groups" row with Ungroup all.
- Shorter notes at the bottom of Sound Mixer, Window Tabs, Game Mode and Privacy and security, and the All tools banner just says how many tools are on.

## 2.25
- Sound Mixer page: Soft white is now the default glow color for the media card. If you picked a glow color before, you keep it.

## 2.24
- Media Tab Jump no longer touches Windows' own media card in quick settings, so its settings no longer talk about clicking that card or its glow. The Media Tab Jump page keeps the media keys and headphone switches.

## 2.23
- Sound Mixer's slider styles are now called Pills and Classic. Pills (thick sliders in each app's icon color) is the new default, including for everyone who never picked a style. If you chose the old Standard style, you keep it, now called Classic.

## 2.22
- "Support on Ko-fi" is now the very top item of the tray right-click menu, with a line under it.

## 2.20
- Help: "How do I hide an output or microphone I never use?" explains Sound Mixer's Hide from list, and how to bring a hidden one back.

## 2.19
- The tray icon's right-click menu now has "Support on Ko-fi", right above Quit, just like Sound Mixer's.
- The click when you flip a switch or tile is now one single clean tap, a little lower for off than for on. The old sound was a tap with a thump right behind it, which could sound like a double click. A second click can't fire within a split second of the first either.
- The microphone tile in the tray panel no longer plays the click, because Mic Mute already plays its own sound.

## 2.18
- The tools in the tray panel are squircles (rounded squares) instead of circles, to match the app icon and the rest of the toolkit. Settings and Help now call them tiles.

## 2.17
- Names under the circles in the tray panel ("Desktop mode", "Game Mode" and the rest) are never cut off at the edges any more. They use the full width of their spot and wrap onto a second line between words when they need to.
- The built-in check that runs before every release now also fails when any text is cut off at its sides, so this can't come back unnoticed.
- When a submenu in the tray menu or a circle's menu opens to the left (Profile, Game Mode), its arrow is on the left too and points left, like Windows' own menus.

## 2.16
- "Colours" is now spelled "colors" everywhere in the settings.
- New switch under Advanced on the Sound Mixer page: "Open links in their web app" (on by default).
- Help has two new Sound Mixer answers: links that open in a web app's own window, and what Reset does.

## 2.15
- Submenus in the tray menu (Profile, Game Mode) and in the tile menus open to the left when there isn't room to the right on the same screen, so they never spill onto a second monitor.

## 2.13
- Tools are in a new order everywhere: Sound Mixer, Window Tabs, Focus Guard, Leanback Mode, Game Mode, AutoZoom, Startup Minimizer. The circles in the tray panel take this order once; you can still drag them around afterwards.
- Sound Mixer's glass look now reaches the toolkit too: with Glass background on (the new default), the tray panel and the settings window get soft pools of color behind see-through cards. Turn Glass background off on the Sound Mixer page to go back to the plain look everywhere.
- Tint in Appearance also sets how strong the accent wash is in Sound Mixer, the tray panel and every tool's menus. None takes it away, More makes it richer.
- Sound Mixer stays open beside the settings window, so you can see each change as you make it.
- Much bigger headings over each group of settings.
- The Location and Camera circles always work: when an administrator turned one off for the whole PC, a click turns it back on (Windows asks for permission first). The switches on the Privacy and security page do the same.
- Circles you moved into the More list keep a switch there, so you can turn them on and off without putting them back in the panel.
- The help button in the tray panel is a blue circle with a white question mark, like Windows' own help icon.
- A soft, quiet click when you flip a switch or a circle. Turn it off with Click sounds in Appearance.
- Window Tabs is no longer marked as a beta.

## 2.12
- The Window Tabs page has a new switch, "App icons on the badge", for the badge on a group's taskbar button. "Tab count size" is now called "Badge size".

## 2.11
- The settings window fits a narrow space. Leanback mode makes everything bigger, so a window that was roomy on the desktop can end up small; then the sidebar shows just its icons (point at one for its name), pages use slimmer margins, and the Leanback Mode page's picture steps aside so its title and text keep whole words instead of breaking mid-word.
- Volume and window switching (hold LT) is on again for everyone, once, including controller layouts kept from before. You can still turn it off.
- The Select button now jumps back to the last window (Alt+Tab), if it still had its old Refresh action.
- The quick menu settings list Controller off, the new item that switches the controller off.
- Help explains what happens when you turn the controller on during a full-screen game, how to switch the controller off, and how to switch windows with the controller.

## 2.10
- No tooltips on the Ko-fi and settings buttons.
- A button you click no longer keeps a ring or border around it afterwards, even when the click opens another app and you come back. Buttons in the settings, the tray panel, the setup app and the updater show the focus ring only when you move to them with the keyboard (Tab or the arrow keys).
- Help has a new Sound Mixer answer: how to hide an output you never use.

## 2.09
- A new Help page in settings, below Updates and about, answers the things that most often catch people out, grouped by tool: holding Shift to make window tabs and where compact tabs tuck away, changing Focus Guard's blocked sites and making modes, why the proxy setting changes, locked sessions, web app sliders and the microphone lock, pairing a controller and its buttons, a screen that stays zoomed in, a missing window, profiles, updates and older versions, uninstalling, Defender false alarms and reporting a bug. Click a question to open it; many answers have a button that takes you straight there.
- The tray panel has a small Help button at the right end of its bottom row that opens the Help page.

## 2.08
- Menu text is crisper and lighter on every row. Rows with an icon (most of the tray menu) were drawn in plain grey smoothing, which made the letters blocky and heavy; they now use Windows' own ClearType text, like the rows without icons always did.
- Right-click and drop-down menus wear the same background as the tray panel and Sound Mixer: your accent colour washed in from the top, fading into the panel colour. They follow the toolkit's light or dark mode and accent (before, they were Windows' plain grey and followed the taskbar's mode). Menus stay solid, and their text is checked for readability with every accent in light and dark.
- The drop-down menus on the settings pages (choosing an app or a controller button action, for example) now look like the tray menus: rounded corners, roomy rows and the same background, in light and dark.

## 2.07
- Window Tabs' "Only while holding Shift" switch is on by default now, and its description says what it does.

## 2.05
- Sound Mixer's page has a new Advanced section with the Split all installed web apps switch, what it costs (a one-time sign-in for each web app, more memory), and how many web apps have a slider of their own.

## 2.04
- Sound Mixer's icon in the tray panel, sidebar and tool pages is now the new green slider and speaker, to match its tray icon.

## 2.03
- If Focus Guard has to be ended rather than closed when you turn it off, Windows' proxy settings are still put back as they were.

## 2.02
- Each focus mode on the Focus Guard page has its own banner: Work is a clear morning blue with soft ribbons, Study a warm lamplight orange, Deep focus a starry night, and Off a calm slate. Breaks get a fresh teal, and modes you make get one of four extra looks. Switching modes fades softly from one to the next.
- New "Panel circle" setting on the Focus Guard page. By default a click on the circle now turns one mode on and the next click turns it off; pick which mode, or choose "Every mode in turn" to keep the old way of stepping through every mode.

## 2.01
- The Window Tabs page has a new slider, Tuck tabs away after, for how long tucked-away tabs (compact tabs, snapped and full-screen windows) stay down after the pointer leaves or you switch tabs. It starts at 0.7 seconds.

## 2.00
- Leanback has a new controller icon: rounder grips, a d-pad and four buttons, in two shades of blue. It shows in the panel, the sidebar and on the Leanback page.
- The oyster in the panel header, the sidebar and the setup app now has the same shape as the taskbar icon.

## 1.99
- AutoZoom's page has a new switch, Pause in Leanback mode. Turn it on and AutoZoom leaves apps alone while you're in Leanback mode; the page says when it's paused right now.

## 1.98
- Profiles you save or export are now .oysterprofile files. Profiles you already have are renamed for you, and older profile files can still be imported.
- The toolkit's old name is gone from the installer, the setup app and the settings it passes around. Copies installed before this still update as usual.

## 1.97
- The toolkit no longer switches Microsoft Defender off. Microsoft Defender flagged the toolkit as a threat after it turned real-time protection off, because that is what harmful apps do. The Defender circle and the Privacy and security page now only show whether real-time protection is on, and a click opens Windows Security, where you change it. Cloud protection, sample submission and exclusions are gone from the toolkit too; they're all in Windows Security.
- The Defender circle follows changes you make in Windows Security straight away. It shows "Turning on" or "Turning off" until Windows confirms the change, instead of staying on the old state for a while.

## 1.96
- Buttons, switches and circles no longer keep a border after you click them, also when the click closes the panel or opens another window. As in Windows, the border only shows when you move around with Tab or the arrow keys. The setup app and the Updates window work the same way.
- Long names on the settings pages wrap onto a second line instead of being cut off with "...".

## 1.95
- The Focus Guard circle in the tray panel is now your focus mode. A click goes Off, Work, Study, Deep focus and back to Off, like the Leanback circle, and the circle lights up while a mode blocks. Right-click picks a mode directly or starts a timer.
- The Focus Guard page is rebuilt around the blocker: pick a mode in the banner, tick the block lists each mode uses, edit any list (search, add, take off, copy, put back), add apps, and make your own modes and lists. The timer and the typing guard have their own sections further down.
- Each profile remembers the Focus Guard mode you were in, so switching to a Work profile can turn on Work mode. The profile list says which mode a profile uses.

## 1.94
- Drag a circle in the tray panel onto the "N more" circle to tuck it away. The "more" circle lights up like a folder while you hold a circle over it, and when you let go the circle glides into it and the rest slide over to close the gap. It's the same as Remove from panel, and the count on the "more" circle goes up.
- Drag a circle back out too: open the "more" list, press on a tool you took out of the panel and move it. The list slides away and the circle follows the pointer, so you can drop it in any spot.
- Taking a circle out of the panel or adding one back no longer makes the other lit circles fade in again.
- The self-test now drags circles onto the "more" circle and back out of its list on the real panel, including a quick second drag while the first is still going in, and checks the panel stays above the taskbar.

## 1.93
- Clicking the Defender circle while Windows' Tamper Protection is on no longer jumps to the Privacy and security page. A small window explains that Windows blocks every app from turning off real-time protection until Tamper Protection is off, with an Open Tamper Protection button that goes straight to the switch in Windows Security. The Privacy page's real-time switch and the circle's right-click menu do the same, so a blocked click is never silent.
- Once Tamper Protection is off (a one-time step), a click on the circle turns real-time protection off for the time you picked and back on, directly. It still turns itself back on when the timer runs out or Windows restarts.
- The Open Tamper Protection and Open Windows Security buttons no longer log an error when Windows Security is already running.

## 1.92
- Adding a circle to the tray panel (from the "more" list or anywhere else) no longer pushes the panel down behind the taskbar. The panel now grows upward, away from the taskbar, in the same instant it gets bigger, so it never overlaps the taskbar or jumps. The 1.90 fix only caught some size changes.
- The self-test now opens the real panel above the taskbar, takes circles out and adds them back from the "more" list, and fails if the panel ever leaves its place against the taskbar.

## 1.91
- The Support on Ko-fi pill no longer covers "Updates and about" when the settings window is short. The tool list now scrolls on its own while the Ko-fi pill stays pinned at the bottom of the sidebar.

## 1.90
- Text in the tray panel's "More tools" list is readable in the dark theme again (the names were dark grey on dark). The cause was app-wide: any text inside a button or switch that didn't pick its own colour used Windows' classic black. All such text now follows the light and dark theme, including text added later.
- Warning notes (a shortcut already taken, a problem with a tool) use a brighter orange in the dark theme, so they're easy to read.
- Coloured banners (All tools, Focus Guard, Sound Mixer, Window Tabs, Game Mode), the accent colour behind white text and app initials on their tiles are a touch deeper where white text on them was hard to read, with any accent. The buttons on the All tools banner are dark glass instead of white glass for the same reason.
- Grey hint text, accent-coloured text and the Ko-fi link are a little stronger wherever they were too faint, in both themes.
- The self-test now reads every piece of text on every page and tray panel view, in light and dark, against what is really behind it, and fails if any of it is too faint to read comfortably.
- The tray panel stays against the taskbar when it changes size (a circle added or taken out). Before, it kept its old top edge and ended up floating above the taskbar.
- The Defender switch no longer opens Windows Security behind your back. When Tamper Protection is on (Windows' default), it can't turn real-time protection off, so the Privacy and security page now says so plainly, with an Open Tamper Protection button. Turn Tamper Protection off once there and the toolkit notices within seconds; from then on the switch and the Defender circle turn real-time protection off and back on directly (Windows asks for administrator rights each time).
- The Defender switch always shows the real state: a reading asked for while another was still running now runs right after it, instead of being skipped.

## 1.89
- The Focus Guard page is rebuilt around focus sessions: a big timer with Start, Pause, Skip and End, the Pomodoro and session settings, and the websites and apps to block (with one-click popular sites). The typing guard settings are under "While you type".
- The Focus Guard tile shows the time left in a session, and its right-click menu can start, pause, skip or end one.
- A locked focus session keeps Focus Guard on: its switch, Pause and Turn off don't stop it until the session ends.
- "Recently held back" shows the full time for an earlier day again (it showed "7 Dec, A").

## 1.88
- New Privacy and security page: Windows' "Let apps use" switches in one list (location, camera, microphone access, notifications, contacts, calendar, radios, screenshots, files and personalized ads), the same switches as in Windows Settings.
- Microsoft Defender on the same page: turn real-time protection off for 15 minutes, 1 hour, 4 hours or until you restart, or turn off everything at once (behavior monitoring, download and script scanning, cloud protection and sample submission too). It always comes back on by itself, even if the toolkit is closed.
- Cloud-delivered protection and automatic sample submission switches, and Add an exclusion (a folder, a file or an app).
- New circles for the tray panel: Location, Camera and Defender. They start in the panel's "more" list; add the ones you want. Right-click the Defender circle to turn things off for a while, turn everything off, or add an exclusion.
- With Tamper Protection on, Windows doesn't let apps turn off Defender, so the toolkit opens Windows Security for you to switch it there instead.

## 1.87
- Opening the Oyster Toolkit window while it's a tab hidden behind another one in a Window Tabs group now brings its tab to the front, instead of doing nothing.

## 1.84
- The Sound Mixer page has a new Hidden apps card: the apps you hid from the mixer, each with a Show button to put it back in the list.

## 1.83
- The taskbar now really shows the new oyster after an update. Windows kept drawing its saved copy of the old icon; the app now tells Windows to read the icon again the first time each new version starts.
- The oyster also fills the larger icon sizes edge to edge, which Windows shrinks for the taskbar, so it matches Edge's size there too.
- A circle in the tray panel no longer keeps a white ring after you click it (for example Desktop mode, which closes the panel while it switches). The ring is only for moving around with the keyboard, as in Windows.

## 1.82
- The oyster on the taskbar is now the same size as Edge's icon: it fills its square edge to edge.
- The pearl is bigger and clearly shiny at taskbar size: a brighter highlight, a deeper edge, and a white glint you can see at a glance.

## 1.81
- Tooltips in the right-click menus (such as the Ko-fi one) now look like the other tooltips: Windows 11 colours and rounded corners, just above the item, after half a second. They were the old yellow box.

## 1.80
- Sound Mixer's Sliders section has a Style choice (Standard or App colours, thick pill sliders in each app's icon colour) and a Glass background switch, with a preview.

## 1.79
- The oyster icon is much sharper in the notification area and on the taskbar. Each size is drawn for itself with its edges on whole pixels, and the app now asks Windows for the real display scale, so the icon is no longer stretched (and blurred) after the scale changes, such as when you switch to Leanback mode.
- The pearl is shiny: a soft glow lit from the upper left and a bright glint, and it now sits inside the shell.
- On the taskbar the oyster fills its square like Edge's icon and sits centred.

## 1.78
- The panel header counts the circles you can see lit, so it no longer says "All 7 tools on" while Game Mode (or any other circle) is off. It now reads, for example, "6 of 7 tools on", and updates as you switch them.

## 1.76
- The Ko-fi button says "Support on Ko-fi" again, and "If you're feeling generous :)" appears when you point at it. The text can no longer be clipped at the edge.

## 1.75
- Dragging the round toggles in the tray panel works now. Before, the drag stopped the moment it began, so nothing moved. The circle you pick up follows the pointer, the others slide out of its way, and it glides into its new place when you let go. The panel remembers the order.
- Right-click a toggle (or press the menu key) for a menu like Windows' Quick Settings: Go to settings, Turn off or on, Restart, Remove from panel and Check for updates, plus shortcuts for that tool:
  - Sound Mixer: pick the output, Mute all sound, open the mixer, Windows sound settings.
  - Microphone: mute or unmute, Lock mic level, Microphone history, Windows sound settings.
  - Leanback: Switch to Leanback mode or Back to desktop, the controller mouse on or off, Open AntiMicroX.
  - Window Tabs: Ungroup all windows, Group taskbar buttons.
  - AutoZoom: add the app you were just using, Pause for 1 hour.
  - Focus Guard: Pause for 15 minutes or 1 hour.
  - Game Mode: its modes, to turn one on or off.
- A paused tool shows grey with the time it comes back on; click it, or Resume in its menu, to bring it back sooner. The pause lasts through a restart of the toolkit.
- A toggle you remove from the panel moves to the "more" list, with an Add button to put it back.

## 1.74
- The Ko-fi button now says "If you're feeling generous :)", and wraps onto a second line instead of being cut off when space is tight.

## 1.73
- The tray panel's background now matches Sound Mixer's: the same soft wash of your accent colour at the top, fading into the same panel colour. Change the accent or switch light and dark, and both panels follow together.

## 1.72
- Tooltips appear a little sooner (about half a second after you point at something, instead of nearly a second).

## 1.71
- The right-click menu's text uses Segoe UI, the font Windows uses for menus drawn this way, so letters sit cleanly on the pixel grid instead of looking a little chunky.

## 1.70
- Switching between Leanback and desktop mode (or any display change) closes the tray panel and right-click menu, as Windows does with its own flyouts. Before, a panel left open could end up floating far from the tray.
- Clicking a button, switch or slider no longer leaves a blue focus ring around it. Like Windows, the ring only shows when you move around with the keyboard.
- Tooltips sit just above what you're pointing at, close to it, the way Windows shows them (below it only when there's no room above).

## 1.69
- Tooltips wait a moment before they appear, also when you move from one control to the next, and always show in the same place: centred just below what you're pointing at (above it near the bottom of the screen).
- Turning a tool off and straight back on works again, for every tool. The new copy could start while the old one was still closing and go away with it, which left Sound Mixer on "Starting..." with the microphone tile greyed out. Each tool now waits until its old copy is gone, then starts.
- "Check for updates" in the right-click menu keeps the menu open. The row shows "Checking" with dots while it looks, then "Update now" to apply right there, or "Up to date". When it finds an update, a Windows notification says so too; click it to update.
- The right-click menu's text is as crisp as in Windows' own menus. It was drawn while the menu faded in, when Windows smooths text less sharply, and stayed that way; now the menu redraws its text once it is fully shown.

## 1.68
- With Sound Mixer installed, Media Tab Jump no longer has its own card on All tools and isn't counted in "X of Y tools on". It keeps working as before, and its settings are on the Sound Mixer page.

## 1.67
- The tray icon's right-click menu now looks like the ones Windows itself shows from the taskbar: the same solid surface, rounded corners, border and shadow, 32-pixel rows with the Segoe UI Variable font and Fluent icons, a soft rounded highlight and full-width separators. It follows the taskbar's light or dark mode, as Windows' own menus do.
- The menu opens centred over the icon you clicked, just above the taskbar (or beside it, when the taskbar is on another edge), and rises gently into place. It always stays fully on screen, at any display scaling.
- The first row, Open Oyster Toolkit, is no longer bold, matching Windows' menus.

## 1.66
- The right-click menu on the tray icon no longer runs off the right edge of the screen, so the arrows beside Profile and Game Mode always show. The menu is measured with all its rows before it opens and placed so all of it fits, at any display scaling.
- Sound Mixer page, Microphone: a new "Lock the microphone level" switch with the level to keep, and a history of recent level changes with the app that likely made each one.

## 1.65
- The tray panel opens in the right place again after switching to Leanback mode and back. It used to drift away from the tray, up and to the left, once the display scaling had changed.
- Tray panel tooltips skip the tool's name, which is already under each circle. Hovering Desktop mode now just says "Click to lean back". "Turn off all" and "Pause 1 hour" have no tooltip, since they already say what they do.
- Tooltips everywhere in the tray app look like Windows 11's own: a small rounded box in Windows' light or dark grey, with Windows' font and size.
- Media Tab Jump no longer has a circle in the tray panel, now that Sound Mixer's media card jumps to the playing tab. It keeps working as before.
- Media Tab Jump's settings moved onto the Sound Mixer page, in a new "Media Tab Jump" section (on or off, media keys, pausing when headphones disconnect, one thing at a time). Its own page only shows when Sound Mixer isn't installed. The hover glow choices on the Sound Mixer page now set the glow for both media cards.

## 1.64
- Sound Mixer page: a new "Media card" section to turn the mixer's now-playing card on or off, and to choose its hover glow's colour, brightness and size.

## 1.63
- Window Tabs page: a "New tab button" switch for the new + at the end of the tabs.

## 1.62
- A first install of the toolkit now puts every tool on your PC switched off, so nothing runs until you choose. The tray app greets you on All tools and invites you to turn on the ones you want. Turning on Leanback Mode brings its controller mouse along.
- Existing installs and updates keep each tool on or off as it was. Installing one tool on its own, or adding one later from the tray app, still starts it right away.

## 1.61
- Leanback Mode page: "Step aside for games" has a list of apps to always pause the controller mouse for. It starts with popular emulators, and you can add any program name or window title.

## 1.60
- Every tool's page now has a small on/off switch at the top, next to its name, so you can turn a tool on or off right there. It stays in step with the switch on All tools.
- The red "Turn it on from All tools" note is gone from tool pages.

## 1.59
- Window Tabs page: a new "Tab count size" choice (Small, Medium or Large) for the badge on a group's taskbar button.

## 1.57
- The tray panel tile for Desktop mode is now a clear magenta, so it looks switched on in both modes (blue for Leanback, magenta for Desktop).
- The Controller mouse round toggle is gone from the tray panel. Its on/off stays on the Leanback Mode page.
- On PCs with an NVIDIA graphics driver, the toolkit now draws its windows without DirectX, so NVIDIA's "Press Alt+' to open NVIDIA Overlay" notice should stop appearing when you open the toolkit.
- Names under the round toggles in the tray panel now wrap onto a second line between words instead of ending in "...", for example "Desktop / mode" and "Controller / mouse".
- The extra Support on Ko-fi button is gone from the Updates and about page. The one in the sidebar and the cup in the tray panel stay.

## 1.56
- Clicking the Leanback tile in the tray panel now switches between Leanback and desktop mode. Its hint says which way a click goes.

## 1.55
- The Leanback tile in the tray panel now shows the mode: a slate monitor labelled Desktop mode, and the blue controller labelled Leanback when you lean back. It fades between them.
- The Desktop mode / Lean back card is gone from the panel, since it repeated the toggle. You can still switch modes from the tray icon's right-click menu.

## 1.54
- Fixed "Restart to finish updating" staying on screen after you restart the tray app. The app now always knows its own version, so the notice goes away once the new version is running.

## 1.53
- Fixed the right-click menu: the icons now sit in their own column to the left, and the text no longer overlaps them.
- The right-click menu now closes when you click anywhere else.

## 1.52
- The slider "Glow" option is gone from the Sound Mixer page in settings.

## 1.51
- The Microphone toggle in the tray panel now shows its state at a glance: a green tile labelled "Mic on" while your microphone works, and a red tile with a slashed microphone labelled "Muted" while it is off. It fades between the two. Click it to switch.
- The separate Hover glow toggle is gone from the tray panel. The glow is still switched on and off, and styled, on the Media Tab Jump page in settings.

## 1.50
- About a month after you start using the toolkit, opening settings shows a small card in the corner asking for a star on GitHub or a coffee on Ko-fi. It shows once: whatever you press, it doesn't come back.

## 1.49
- A new, much shorter tray panel. Each tool is a round toggle, four across, that glows in the tool's own colour when it's on and turns grey when it's off.
- Drag a toggle to move it. The others slide out of the way, and the panel remembers your order.
- Tools you haven't installed fold into one "more" circle. Click it to see them, with an Install button for each; click a name to open its settings page.
- Leanback is now one slim card with a Lean back button. The card turns Oyster blue while you're leaning back.
- Turn off all and Pause 1 hour are two small buttons at the bottom. Open settings is the gear at the top, and Quit is in the right-click menu.
- The Support on Ko-fi link at the bottom of the panel is gone; the cup next to the gear does the same thing.

## 1.47
- Startup Minimizer, AutoZoom, Focus Guard, Game Mode and Window Tabs lists show each app's own icon instead of a coloured letter. Apps whose icon can't be found keep the letter.

## 1.46
- The toolkit's tray icon stays next to the clock on Windows 11. Windows sometimes tucks new tray icons under the ^ arrow, for example after an update; the toolkit now puts its icon back beside the wifi and sound button each time. Turn it off with "Keep icon next to the clock" under Updates and about. Windows 10 doesn't let apps do this, so there the switch is hidden.
- Sound page: the same switch for Sound Mixer's icon.

## 1.45
- Right-click the tray icon for Update now (shown when an update is waiting) or Check for updates. It does the same as the button on the Updates and about page.
- The right-click menu is tidier and looks like Windows 11: rounded corners, roomy rows with an icon, a soft rounded highlight, and light or dark to match your theme. Open Oyster Toolkit is on top in bold (double-click the tray icon does the same), then Leanback mode with a check mark, Profile and Game Mode, then pause and turn off, then one update item that reads Check for updates, Checking, Up to date, or Update now with a dot, then quit. While paused it says when it ends and offers Resume.

## 1.43
- Installing from inside Claude desktop or another packaged app now works. Windows hid those installs from the rest of the PC (tools showed as "Not installed" and the Start menu icon was generic), so the installer now runs itself again outside the app.

## 1.42
- The pointing-hand cursor is gone; buttons and toggles keep the normal arrow and show a soft shade when you point at them.

## 1.41
- The Ko-fi tooltip now says "If you're feeling generous, anything is appreciated!"

## 1.38
- Window Tabs page: a "One taskbar button per group" switch (on by default).
- Window Tabs page: Tab style (Full or Icons only).
- Window Tabs page: a Compact tabs switch tucks the tabs into a small bar on the window's top edge.
- Window Tabs page: a Glass slider sets how see-through the tab row is.

## 1.37
- Scrolling in the settings window is smooth: each turn of the mouse wheel glides the page instead of jumping, quick turns build up speed and coast to a stop, and touchpad scrolling is softer. It follows the Motion switch and Windows' Animation effects setting.
- The setup app scrolls the same way.

## 1.36
- The settings sidebar, page titles, tool cards and tray panel use the new Tonal icons, the same style as the tray icons, in place of the coloured tiles.

## 1.35
- The Support on Ko-fi link is now a soft pink pill with a heart, so it is easier to spot and clearly clickable. It brightens gently when you hover it.
- A small Ko-fi cup button next to the settings gear in the tray panel. It turns pink when you hover it.
- The settings sidebar now says "Always free and open source" right under the version number, in slightly smaller text.

## 1.33
- New icon: an open oyster with a pearl, in the tray, on the taskbar and in the Start menu. It replaces the coloured tile, and turns grey while the toolkit is paused.
- All the tools now share one icon style: flat shapes in a few shades of each tool's colour.

## 1.32
- A small Support on Ko-fi link in the tray panel, the settings sidebar and the Updates and about page. Hover it for a note. It is only a link; nothing changes if you ignore it.

## 1.31
- Sound page: new switch to play a sound when the main volume changes.

## 1.30
- New Sliders section on the Sound page: choose Sound Mixer slider colours (gradients or one colour) and a glow, with a live preview.

## 1.29
- Windows Unlocked Toolkit is now Oyster Toolkit: a new name, a new oyster-and-pearl icon, and a new website address.
- Your settings, profiles and turned-off tools move to the new folder by themselves, and the old folder is removed afterwards.
- The Start menu, Settings > Apps and startup entries use the new name. The old ones are removed.
- The Lock tray icon style is now Oyster.
- Updates keep working from the old website address until the new one is live.

## 1.28
- New Turn off all tools button next to Pause everything, in the tray panel, the tray menu and the All tools banner. It stops every tool and keeps them off after a restart. Press it again (Turn everything back on) and exactly the tools that were on come back.

## 1.27
- A small dot now appears on the corner of the tray icon when something needs you: an update is waiting and automatic updates are off, an update didn't finish, or the toolkit was updated and the tray app needs a restart. It fades in and out, and stays sharp at any display scaling.
- Click the icon and the panel shows what's new or what went wrong, with a button to update, try again or restart. The dot goes away once it's handled. With automatic updates on, normal updates install quietly and show no dot.

## 1.23
- New Game Mode page: turn a mode on or off, pick Freeze, Calm or Close for each app, add recommended modes, link a game, save a mode to the desktop, and change the shortcut.
- A Game Mode tile in the tray menu turns your shortcut's mode on and off, and right-click > Game Mode lists every mode.
- Profiles can turn Game Mode on or off, and pausing the toolkit wakes anything Game Mode paused.

## 1.22
- Mic Mute is part of Sound Mixer now, so its page moved into the Sound Mixer page as a Microphone section. Click it to open; it slides open smoothly and stays out of the way otherwise.
- The Mic Mute tile in the tray menu is now Microphone. It mutes and unmutes every microphone through Sound Mixer.
- Mic Mute is gone from All tools and from profiles. Profiles saved before still switch everything else as before.

## 1.21
- The tray menu and the quick panel now fade in and out instead of appearing and vanishing. The quick panel sinks back toward the taskbar as it closes.
- The Motion switch (Appearance) covers these too, and everything follows Windows' Animation effects setting: with it off, things open and close instantly.

## 1.20
- Sound page (Windows 10): a new switch, "Use it as the Windows volume icon", puts Sound Mixer in place of the speaker Windows shows. Windows 11 doesn't allow hiding its speaker, so the switch only shows on Windows 10.

## 1.19
- Window Tabs: the drop highlight wait now starts at None.
- A tool you just installed (or that an update just finished installing) shows up right away, with no need to restart the toolkit.

## 1.18
- Tools you don't have yet get an Install button, on their tile in All tools and at the top of their page. It installs just that tool in the background.
- Check for updates now lists tools that are new in the toolkit. Updates still only update the tools you already have.

## 1.17
- A Window Tabs page (beta): turn tab grouping on, pick the shortcuts and tab style, and open or remove saved groups.
- Window Tabs on All tools, in the tray menu and in profiles.

## 1.16
- A Sound Mixer page: pin the speakers and headphones sound should follow, pick the shortcuts for the app in front, and choose how the mixer behaves.
- Sound Mixer on All tools, in the tray menu (with where sound is playing) and in profiles.

## 1.15
- A fresh look. Every tool has its own colour and icon, in the sidebar, on All tools, at the top of its page and in the tray menu.
- All tools opens with a greeting, how many tools are on, your profile, and a button to pause everything for an hour.
- Appearance: thirteen accent colours, any colour you like by its hex code, and Surprise me for a random one.
- Appearance: Tint adds a touch of your accent to the background (none, a little or more).
- On Windows 11 the settings window can be see-through (Mica), and its title bar follows dark mode.
- Pages fade in as you switch between them (turn off with Motion).
- The tray menu shows how many tools are on, and its switches show each tool's icon.

## 1.14
- Leanback Mode page: turn the quick menu (hold Home) on or off, pick where sound plays in Leanback mode, and turn on HDR for the Leanback screen.
- Leanback Mode page: pick an app to open when Leanback mode starts (Steam Big Picture, Playnite, Kodi or any app).
- Choose what goes in the quick menu (up to 8 items).
- The Home button shows what a quick tap does; holding it opens the quick menu.
- AutoZoom page: Add an app also offers "Click a window to add it" and popular apps with ready-made levels.

## 1.12
- New Focus Guard page: how long counts as typing, the flashing taskbar button, windows it held back recently, and apps that may always or never come to the front.
- Focus Guard switch in the tray menu and on All tools, and profiles include whether it is on.

## 1.11
- Profiles: save how your tools are set up (Desk, Couch, Work) and switch everything at once from the tray menu.
- Each profile keeps which tools are on and their settings. Undo puts things back right after a switch.
- Export a profile to keep a backup or set up another PC; import it on the Profiles page.

## 1.10
- Startup Minimizer page: web apps already set to open minimized (like Google Keep) now show as Minimized.
- Mic Mute page: warns when another app already uses your shortcut.

## 1.9
- New Startup Minimizer page: pick which startup apps open minimized or a little later.
- New Mic Mute page, plus a Mic Mute tile in the tray menu to mute and unmute.
- Media Tab Jump page: media keys, pause when headphones disconnect, one thing at a time.

## 1.8
- Every controller button is mappable, including Home, D-pad and extras the controller reports. Back is now called Select.

## 1.7
- Settings for Leanback stepping aside for apps like Playnite.

## 1.6
- Controller buttons can open an app.

## 1.5
- The toolkit's padlock icon on the taskbar.

Earlier versions: see the [releases page](https://github.com/2wanderingcrows/oyster-toolkit/releases).
