WINDOW TABS
===========

> Part of [Oyster Toolkit](../../README.md). The easiest way to
> install it is the toolkit's setup app, which lets you pick this tool from a
> list. The steps below are for installing it on its own from this folder.

Put any windows together as tabs, like tabs in a browser. A chat app, a music
player and a notes window become one window with three tabs, one button on the
taskbar, and a small row of tabs floating just above it.

If an app misbehaves as a tab, take it out (see below) and add it to the
Exclude list.


INSTALL
-------
1. Download this folder (or the whole repo as a zip) and extract it.
2. Double-click Install.cmd.
   If Windows asks whether to run it, choose Run (or More info > Run anyway).
3. Wait for "Done!", then press any key to close the window.

It starts automatically each time you sign in.


USE
---
Make tabs: hold Shift and drag a window by its title bar onto the title bar of
another window. (Without Shift, windows move as usual, so you never make tabs
by accident. The first time Window Tabs runs, a small card reminds you. To group
without Shift, turn off "Only while holding Shift" in the toolkit tray app.)
After a moment the title bar lights up and says "Let go to add as a tab". Let
go, and the two windows are now tabs. To add more windows to a group, drop them
on its row of tabs. (A group's own title bar doesn't take drops, so you can drag
windows across it freely.)

Changed your mind? Move the window off the title bar before letting go. The
highlight disappears as soon as you leave, and nothing is grouped.
While the highlight is showing, Window Tabs hides the Snap Layouts bar that
Windows 11 drops from the top of the screen. Your Snap settings stay as they are.

Merge two groups: drag a group by its window's title bar onto another group's
row of tabs (or onto a single window's title bar), and every tab joins it.

Taskbar: a group has one taskbar button with a badge in its corner. With two
tabs, the badge is the other app's icon; with more, it shows the next two apps
stacked like cards. Turn off "App icons on the badge" in the toolkit to see the
number of tabs instead, and pick that number's size with "Badge size".
The button stays in the same spot while you switch tabs. Point at it to see a
preview of every tab side by side, each with its title; click one to switch to
it, or use its close button to close that window. Every preview has the same
size and shape as the group's window. Right-click the button to jump to any
tab, ungroup, or save the group. Turn all of this off with
"One taskbar button per group".

Each app's own menu: right-clicking a group's button also shows what each
app's own button would, in a section named after the app: its tasks (New
window, say), pinned and recent items, and extras like Teams' status or a
browser's recently closed tabs. Picking one does exactly what it does in the
app's own menu. Windows shows only so many items above the tasks; when the
apps have more, each one keeps its tasks first. Turn it off with "Apps' own
menu items" (AppMenus=false in settings.ini).

Taskbar icon: the group's button shows the icon of the tab in front and
changes when you switch tabs. (Browsers like Edge put their own icon on their
windows, which would keep the button showing the browser; Window Tabs sets it
aside while the window is in a group and gives it back when it leaves.)

Open an app as a new tab: click the + at the end of the tabs (or right-click a
tab and choose New tab). Pick an app from the list, or start typing to find
one, and press Enter. Its window joins the group as the last tab. The apps you
opened this way lately are listed first. Turn the + off with "New tab button"
in the toolkit.

Near the edge of the screen: if a window goes partly off screen, the tabs that
would be cut off tuck under a small "+N" pill at the edge. Click it to pick one.

Switch tabs:
- Click a tab.
- Scroll the mouse wheel over the row of tabs.
- Press Win+Alt+PageDown for the next tab, Win+Alt+PageUp for the one before.

Rearrange: drag a tab left or right. The other tabs slide out of the way.

Pick several tabs: Ctrl+click tabs to pick them (Shift+click picks a range).
Drag one of them off the row and they all come out together as their own group.
Drop them on another group's row of tabs, or a single window's title bar, to add
them there.

Take a window out: drag its tab down (or up) off the row, and it follows your
pointer as its own window. Drop it on another group's row of tabs to move it to
that group instead. Or right-click the tab and choose Take out of the group.

Close a tab: click the x on the tab, or middle-click the tab. This closes that
app's window, the same as its own close button.

Snapped windows: a window snapped to a half, third or quarter of the screen has
no room above it, so its tabs tuck into a small bar on its top edge. Point at the
bar and the tabs slide down; move away and they tuck back up. To add a window,
drag it over the bar: the tabs open and light up, and letting go adds it in the
snapped spot. Every window uses that bar by default (Compact tabs); turn
Compact tabs off in the toolkit to keep the full row above unsnapped windows. Tuck tabs away after, on
the same page, sets how long the tabs stay down once the pointer leaves.

Full titles: point at a tab whose title is cut off and the full title appears
under it.

Icons only: set Tab style to Icons only in the toolkit and each tab becomes a
small square with the app's icon, like a pinned browser tab.

Maximized windows: when a window fills the screen there is no room above it, so
the tabs stay out of the way. Point at the very top edge of the screen above the
window for a moment and they slide in. You can have them always show inside the
title bar instead.

Right-click a tab for more:
- Save group: give the group a name so you can open it again later. If you turn
  on "Keep these apps together", the apps in the group join each other as tabs
  whenever they open, for example right after you sign in.
- Color: pick a color for the group's tabs.
- Ungroup these tabs: every tab becomes its own window again.

In the toolkit tray app (Window Tabs page) you can open or delete saved groups,
change the shortcuts, choose whether Shift has to be held while dropping, change how long a window has
to hover before it can be dropped, and pick light or dark tabs.


REMOVE
------
Double-click Uninstall.cmd. Every tab becomes a normal window again first.


PRIVACY
-------
Window Tabs watches which windows open, move and close, and reads their titles
and icons to draw the tabs. Saved groups store each app's program path and the
window title it had when you saved it, in groups.ini on your PC. The apps you
open with the + button are remembered (just their names in Windows' app list)
in recent-apps.txt next to it, so they can be listed first. For the
taskbar previews it keeps a picture of each tab in a group as it last looked;
those pictures stay in memory, are never saved to disk, and are gone when the
window leaves its group. To show each app's own menu items in a group's
menu it reads the lists Windows already keeps for each app's taskbar button
(nothing is copied anywhere else, and the group's menu goes away with the
group); Store app icons for those items are made into small icon files in its
icons folder. It never goes online. The only thing it changes on
other apps' windows is which taskbar button they belong to while they're in a
group (and, for the same reason, the icon an app asks the taskbar to show for
it); they get their own back when they leave it, or when Window Tabs stops.


HOW IT WORKS AND TROUBLESHOOTING
--------------------------------
The tabs you aren't looking at are hidden windows, put in the same place and
size as the one you are. When Window Tabs stops or updates, it shows every
hidden window again first, and after an update your groups come back by
themselves.

- A window disappeared. Open the toolkit tray app and choose Ungroup all on the
  Window Tabs page, or run Uninstall.cmd. Both show every hidden window.
- A window doesn't light up when I drag it. Windows that run as administrator
  and small dialog boxes can't be tabs. Store apps like Clock and Calculator can
  (since 1.20), but not while they are still showing their splash screen.
  Also check that Drag to group is on, and hold Shift while you drag (or turn
  off "Only while holding Shift" in the tray app).
- It groups windows when I don't want it to. Check that "Only while holding
  Shift" is on in the tray app, or make the wait longer.
- An app doesn't behave well as a tab. Add a line Exclude=<program name> to
  settings.ini, for example Exclude=Teams.
- The shortcuts don't work. Another app may already use them. The tray app
  page says so and lets you pick others.

Files are in %LOCALAPPDATA%\WindowTabs: settings.ini, groups.ini (saved groups),
state.ini (the groups open now) and log.txt.
