# Window Tabs changelog

## 1.41
- After you close a tab with the x on its taskbar preview, the next tab always comes to the front. If you'd been using another app, that app could end up on top of it, when the closed app took a moment to quit.

## 1.40
- Closing a tab with the x on its taskbar preview no longer shows extra previews of the other tabs for a moment (seen with Teams when closing Aloha). The previews close as soon as you click the x, and the next time you point at the button there's one for each tab left.

## 1.39
- Pointing at a tab's taskbar preview no longer flashes a blank window before its big view shows, the first time included.
- A tab's preview always shows its own app. Going back and forth between previews could turn one tab's picture into another's (seen with Teams and Aloha in one group).
- The big view sits exactly where the window is, instead of a little down and to the right. A minimized group's big views show where its window was.

## 1.38
- Right-clicking a group's taskbar button now shows each app's own menu too. Every app in the group gets a section named after it, with what its own taskbar button would show: its tasks (like New window or New Private window), pinned and recent items, and its own extras (like Teams' status, or a browser's recently closed tabs). Ungroup and Save group come last. The group's own tabs are no longer listed there, which leaves more room for the apps' items (switch tabs from the previews or the tab row).
- Store apps' items show their real names and their own icons (like Teams' status dots), not an internal app name.
- Items run the app exactly as its own menu would. Store apps like the new Teams are started the same way Windows starts them.
- The sections update when an app changes its own menu, like a new recently closed tab.
- Windows only shows so many items above the tasks. When the apps have more than fit, each app keeps its tasks first, so no app's section disappears.
- Turn it off with "Apps' own menu items" on the Window Tabs page in the toolkit (or AppMenus=false in settings.ini).
- Taskbar previews of a group's tabs are now all the same size and shape, matching the group's window, every time you point at the button. A tab's picture is kept fresh while it's in front, so a tab you switch away from shows a real preview instead of its app icon.
- Previews no longer flash white when they appear (seen with Aloha and other browsers): the last picture shows at once and a fresh one follows, and a blank picture never replaces a real one.
- Pointing at the taskbar button no longer makes a browser-based app in front (like Aloha, or the new Teams and Outlook) flash white: Window Tabs copies what's on screen instead of asking the app to redraw itself, and leaves a covered browser window alone. The full-size view you get while pointing at a preview uses the saved picture too, so the window itself no longer flashes the first time you point at it.

## 1.37
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.

## 1.36
- If Window Tabs ever closes without being told to, its log now says when and why (and notes when Windows shuts down or signs out), to help track down a copy that went away.
- After Window Tabs restarts and brings your groups back, the tabs behind the front one now get a picture in the taskbar preview within a few seconds, instead of only the app's icon until you'd switched to them once. Each one is shown for a moment right behind the front window, where you can't see it, so its picture can be taken.
- Together with toolkit 2.32, which starts Window Tabs again when it stops running, holding Shift to make tabs no longer stops working until the next sign-in.

## 1.34
- Smoother, sharper tab edges. The rounded corners, outlines and glass highlights of the tabs, the + button, the +N pill and the compact tab bar are now drawn at four times the detail and scaled down, so they no longer look jagged or stair-stepped, at any display scale.
- Titles stay as crisp as before.

## 1.33
- No longer a beta.
- Its menus follow the toolkit's Tint setting: None takes the accent wash away, More makes it richer.

## 1.32
- The badge on a group's taskbar button now shows app icons instead of a number. With two tabs, it's the icon of the other app in the group, filling the badge's whole corner, so it's a little bigger than the number was. With three or more, the next two apps sit stacked like cards, the next one in front.
- The badge follows along as you switch tabs: it always shows the tabs that aren't in front.
- If you'd rather see the number of tabs, turn off "App icons on the badge" on the Window Tabs page in the toolkit (or set BadgeIcons=false in settings.ini).

## 1.31
- Compact tabs are on by default: a group's tabs tuck into a small bar on the window's top edge and slide down when you point at it. This update turns it on once for everyone; turn off "Compact tabs" on the Window Tabs page in the toolkit to keep the full row above each window, and it stays off from then on.
- If the installer is started from inside an app's sandbox (like the Claude desktop app), it now runs itself again outside it, so the install lands where Windows can see it.

## 1.30
- Tab right-click menus wear the same background as the other tools' menus: the toolkit's accent colour washed in from the top. Hover and separator shades sit lightly on top of it.

## 1.29
- Making tabs now needs Shift held by default: hold Shift while you drag a window onto another window's title bar (or a group's tabs). Without Shift, windows move like they always do, so you never make tabs by accident.
- This update turns Shift on once for everyone, since older versions never recorded whether it was picked on purpose. If you'd rather group without Shift, turn off "Only while holding Shift" on the Window Tabs page in the toolkit, and it stays off from then on.
- The first time Window Tabs runs, a small card in the corner of the screen explains holding Shift. It shows once, waits until no full-screen app is in front, and never takes the keyboard away from what you're doing. "Settings" opens the Window Tabs page in the toolkit.

## 1.27
- Clicking a tab no longer makes the tabs flicker. The tab you click lights up straight away and stays lit, instead of going back for a moment while the app gets ready to show.
- On snapped, compact and full-screen groups, the tab bar no longer disappears for a split second when you switch tabs. The window coming to the front used to cover it until Window Tabs put the bar back on top. Now the bar stays on top for the whole switch.
- A tab's taskbar preview no longer falls back to just the app's icon after its window left the group for a moment and came back (or moved to another group). The preview kept pointing at the window's old tab, which no longer had a picture. Window Tabs now also remembers a window's last picture when it leaves a group, in case it comes back.
- If a tab's picture can't be taken, the log says so, to help track down a preview that shows only the icon.
- Apps whose windows are layered, like Claude, are no longer briefly click-through while you switch away from them.

## 1.26
- Switching to a tab no longer flashes in Claude, Discord, Slack, VS Code, Chrome, Edge and other apps built on Chromium. These apps stop drawing while another window fully covers them, so the tab that waits behind the one in front (since 1.25) stayed blank and came to the front blank. Now the window in front is marked as see-through for that moment, so they keep drawing. Nothing changes on screen, and the mark comes off as soon as the switch is done.
- This works the same for snapped windows and free-floating ones.
- Tucked-away tabs (compact tabs, snapped and full-screen windows) fold back up sooner: 0.7 seconds after the pointer leaves or you switch tabs, instead of 1.2. You can set this yourself on the Window Tabs page in the toolkit (Tuck tabs away after), or with HideDelayMs in settings.ini.

## 1.25
- Switching to a tab no longer flashes white or black. Apps like the new Outlook and Teams throw away what they've drawn while their window is hidden, so when a tab was shown they appeared as a blank window for a moment. Now the new tab is put right behind the one you're looking at, and comes to the front once it has drawn itself (usually a split second).
- With "Hold Shift to group" on, dragging a window over a group with compact tabs (or a snapped or full-screen group) no longer pops its tabs open. They open only while you hold Shift.

## 1.24
- The Oyster Toolkit window can be a tab now. Before, Window Tabs left it out on purpose, along with the toolkit's own helper windows, so dragging it onto a title bar (or another window onto it) did nothing.

## 1.23
- Dragging a maximized or snapped window onto another window's title bar now groups them every time. Before, it sometimes did nothing: Windows shrinks the window back at its old spot for a split second before moving it under the pointer, and if Window Tabs looked in that moment it took the drag for a resize and stopped watching.
- Ungroup in a group's taskbar right-click menu works again, and so does picking a tab there. Every command from that menu was being ignored.
- Ungroup and Save group in that menu have proper icons now, in the same style as Windows' own End task and Close window, matching a light or dark taskbar.
- App icons in the new-tab list are the right way up. Some came out upside down.
- Scrolling the new-tab list is smooth: icons load in the background instead of while you scroll, and the glide keeps an even pace.
- Media Tab Jump can now jump to a video playing in a tab that's hidden behind another tab in a group.

## 1.22
- Sharper tab titles. They're now drawn in Segoe UI, the font Windows uses for this kind of text, instead of Segoe UI Variable, which came out soft. On the tab in front, and on every tab when glass is off, titles use ClearType like the rest of Windows, and the faint shadow under them is gone. See-through glass tabs keep smooth greyscale text, as Windows' own see-through surfaces do.
- The tooltip with a tab's full title is crisper too: Windows 11's tooltip colours, ClearType text, and a long title wraps onto a second line instead of ending in dots.
- In compact mode, and on full-screen or snapped windows, the tabs slide down faster when you point at the top edge and stay down a little longer after the pointer leaves or you switch tabs. Folding back up is slower and smoother.

## 1.21
- You can now group a maximized or snapped window by dragging it onto another window's title bar. Before, the drag was ignored: as Windows shrank the window back to its own size, Window Tabs took it for a resize and stopped watching. The same goes for a window dragged onto a screen with different scaling.

## 1.20
- Store apps like Clock, Calculator, Photos and Settings can be tabs now. Opening one with the + button puts it in the group, and you can drag one onto a group like any other window. Before, Window Tabs skipped them, so they always opened as a separate window.
- If a Store app that only keeps one window is already open, the + button adds that window to the group instead.
- Store app tabs show the app's own icon.
- The tab count on a group's taskbar button now wears the Oyster Toolkit colours: a teal-to-blue disc with a white number, the way Phone Link's badge matches its icon. It looks the same on a light or dark taskbar.

## 1.19
- Closing a tab no longer makes the whole window disappear for a moment. The next tab now waits right behind the one you close, at the same spot and size, so it's already there the instant the closed window goes away, and the tab row stays put.
- The same goes for a tab whose app closes or hides its own window (its own close button, Alt+F4, or closing to the tray).
- If the app asks "Save changes?" and you cancel, everything stays as it was.

## 1.18
- The tab row always sits right above its own window and is never kept "always on top". A window in front of the group, including one you're dragging around, now covers its tabs the same way it covers the window. Before, the tabs could float over a window you were moving.
- Dropping a window onto a tab row still works the same: the highlight and "Let go to add as a tab" show above everything while you drag.

## 1.17
- The tabs behind the one in front now stay at the group's exact size while they wait, maximized included. Before, a tab was resized only when you switched to it. After you maximized a group, apps like Outlook, Discord and Edge could show a black window for a moment while they redrew at the new size.
- After you switch tabs (from a taskbar preview, the tab row or a shortcut), the taskbar previews are set up afresh in tab order, and once more a moment later. This fixes a case where one tab showed twice and another was missing.
- The scroll bar in the + app list is thicker and easier to grab. It widens under the pointer, and you can drag it or click above or below it to jump a page.

## 1.16
- Sharper tabs: edges and outlines line up with the screen's pixels, so they're crisp like Windows' own buttons instead of soft or fuzzy. The shadow under each tab is tighter.
- Crisper titles, in Windows 11's own UI typeface at a whole pixel size and drawn on whole pixels, so they no longer look smudged. The + and the active tab's edge are sharper too.

## 1.15
- A + button at the end of the tabs, like a browser. Click it to pick an app, or start typing to find one, and its window opens as a new tab at the end of the group. Apps you opened this way lately are at the top of the list. Right-click a tab for New tab too, and turn the + off with "New tab button" in the toolkit.
- Pointing at a group's taskbar button now shows a preview of every tab, not just the one in front.
- A group's taskbar button now shows the icon of the tab in front, so it changes as you switch tabs. It used to keep the icon of the window that started the group (often Edge).
- Tab titles are easier to read, especially in dark mode: crisp near-white semibold text with a faint shadow on dark tabs, and a long title fades out at the end of the tab instead of being cut off with dots.
- Pointing at a tab lights it up with a soft glow in your accent colour that fades in and out, so you can tell it's clickable. Its close button is easier to see too.

## 1.14
- Pulling a tab out of a group is smooth now. The window peels away from where it was and glides to the pointer, instead of disappearing and popping back up somewhere else. A tab from behind appears in the group's spot and glides out the same way.
- The tabs left in the group slide together to close the gap instead of jumping.
- No minimize or restore flash on the window coming out or on the tab that takes its place.
- You can drag any tab out, even one that isn't in front, and it comes out on top. The group it came from stays right behind it.
- Glass tabs are less see-through and look more like frosted glass: a milky frost, a brighter sheen and edge along the top, and a soft shade along the bottom. Titles are easier to read on busy backgrounds.

## 1.13
- A tab you drag out of a group now stays on top of everything while you drag it, and when you let go it lands in front, ready to use, with the group behind it. It used to slip behind the group it came from.

## 1.12
- Closing a tab in a group of two leaves the other window right where the group was, at the same size, in front and ready to use. It no longer drops behind other windows, looks minimized, or jumps back to where the group was when you last switched tabs.
- The same goes for any group: after you close the tab in front, the next tab opens exactly where the group is now and comes to the front.

## 1.11
- Tabs no longer get pushed sideways and bunched up when a window goes past the edge of the screen. The tabs stay lined up with the window, and the ones that would be cut off tuck under a small "+N" pill at that edge of the screen. Click the pill for a list of those tabs and pick one to switch to it. Drag the window back and the tabs slide out from under the pill as it fades away.
- The pill takes on the group's colour when the tab in front is one of the tucked-away ones.

## 1.10
- Point at a group's taskbar button to see a preview of every tab side by side, each with its title and icon, like Windows' own grouped previews. Click one to switch to that tab, or use its close button to close that window. Tabs behind the one in front show how they looked when you last left them.
- The tab-count badge on the taskbar is bigger and easier to read, and on a dark taskbar it's now a light disc with a dark number so it stands out. Pick Small, Medium or Large with "Tab count size" in the toolkit.

## 1.9
- Fixed a stray taskbar button, still showing a group's tab count, that could stay behind after a window in a group closed to the tray (Claude, Discord and other apps that keep running in the background). Window Tabs now waits until that window shows again before giving it its own button back.
- The tab-count badge moves to the new tab the moment you switch, and comes off a window as soon as it leaves its group.
- After Window Tabs restarts (for example after an update), leftover badges from the earlier copy are cleared too.

## 1.8
- The right-click menu keeps the normal arrow cursor instead of a pointing hand; items still highlight softly as you point at them.

## 1.7
- One taskbar button per group: a group's windows share one button that stays put while you switch tabs, with a small, quiet badge showing how many tabs it has. Right-click it to jump to any tab, ungroup, or save the group. Taking a window out of a group gives it its own button back. Turn it off with "One taskbar button per group" in the toolkit.
- Add a window to a snapped group by dragging it over the group's bar and letting go. The bar opens and lights up as the window comes near, and the new tab takes the snapped spot.
- A group now takes new windows only on its row of tabs, not its title bar, so dragging a window across a group no longer groups it by accident. Single windows still group by their title bar.
- While you drag a window onto a group, its tabs come in front of the window you're dragging so you can see where you're dropping.
- Fixed an error when the right-click menu closed while it was still fading.
- Icons-only tabs: a new Tab style option in the toolkit makes each tab a small square with just the app's icon, like a pinned browser tab. Point at one to see its title. Works snapped or not.
- The tab row now stays on top of its window when you click into it (it used to slip behind snapped and maximized windows).
- Pick several tabs at once: Ctrl+click adds or removes a tab, Shift+click picks a range. Drag any picked tab off the row and they all come out together as a new group; drop them on another group to merge them in.
- Snapped windows keep their tabs. Halves, thirds, quarters and maximized windows have no room above them, so the tabs tuck into a small bar resting on the window's top edge, styled like Windows' own Snap bar, with a dot per tab. It stays there; point at it and the tabs slide down, move away and they tuck back up. After you switch tabs they fold back to the bar quickly.
- Switching tabs in a snapped group keeps the snapped size and spot.
- New "Compact tabs" switch in the toolkit uses that small bar on every window, snapped or not.
- Point at a tab whose title is cut off and a small label shows the full title, like browser tabs.
- Glass tabs: each tab is its own frosted glass pill with a soft shadow and a light sheen along the top, with nothing behind or between them. Set how see-through they are with the Glass slider in the toolkit, or turn it off for the solid row.

## 1.6
- Part of Oyster Toolkit now, the new name for Windows Unlocked Toolkit. Your settings, and whether it's turned on or off, carry over.

## 1.4
- The right-click menu on a tab fades and slides in, and fades out when it closes.
- The tab row fades in when it appears and fades out when a group is ungrouped or merged into another.
- With Windows' Animation effects turned off, these appear and go instantly.

## 1.3
- Windows' Snap Layouts bar no longer drops down from the top of the screen while you're about to drop a window into a group. It comes back if you move off the title bar, and your Snap settings aren't touched.
- The "Let go to add as a tab" highlight now fades away the moment the window leaves the title bar, so you can change your mind. Letting go anywhere else doesn't group anything.
- Merge groups: drag a group by its window's title bar onto another group (or any window) and all its tabs join it.
- Reordering tabs works like a browser: the tab follows your pointer, the others slide smoothly out of the way, and it eases into place when you let go.

## 1.2
- The tab row's bottom corners are now rounded like the window's, instead of sharp.

## 1.1
- The tab row now stays on top of its window while you drag or resize it, instead of slipping behind other windows, and only touches the screen when something actually changed (no flicker).
- The blue "let go to add as a tab" highlight now appears the instant you reach a title bar (the wait is 0 by default; the slider in the toolkit still lets you add one).
- Tabs above a window are now attached to it: no gap, the left edges line up, and the bottom edge is square so the row reads as part of the window.
- Switching tabs no longer plays Windows' minimize/maximize animation (seen with Claude and other maximized apps).
- A new, cleaner right-click menu: rounded, with icons and a row of color dots. It closes when you click elsewhere, switch apps, or press Esc.

## 1.0
- First version (beta): drag a window onto the top of another to make browser-style tabs, with one taskbar button per group.
- Switch by clicking, scrolling over the tabs, or Win+Alt+PageUp / PageDown. Drag tabs to reorder; pull one down to take it out.
- Color each group, save it, and reopen it later. Saved groups can keep their apps together whenever they open.
- Maximized windows keep their tabs out of the way until you point at the top edge.
- Open groups come back after an update, and every hidden tab is shown again if Window Tabs stops.
