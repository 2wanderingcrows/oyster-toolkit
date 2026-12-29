# Focus Guard changelog

## 2.9
- When blocking ends, the block page now waits longer for a slow site to open. It used to ask again every 5 seconds, which started the load over each time, so a site that needed longer than that could stay on the block page.

## 2.8
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.

## 2.7
- When a block page can't go back to its site by itself, it now leaves a short note in the browser's console saying why, so a stuck page can be looked into.
- Behind the scenes: the self-test no longer trips over browsers' own first-run prompts. Firefox asked Windows to pin it to the taskbar, and that notification stayed in front of everything, so the test's keystrokes and windows went to it instead of the browser. The test now turns those prompts off in its throwaway browser profiles, reloads pages with the browser's own Reload button instead of a keystroke, and says plainly when a Windows pop-up is in the way.

## 2.6
- A blocked site playing in a window behind another app no longer slips through when a Windows notification, Start or search is open at that moment. Windows doesn't let any app come in front of those, and Focus Guard used up its tries on them, so the site kept playing until you clicked into its window. Now Focus Guard waits until they're closed and then swaps the page.
- If Focus Guard can't bring a window forward, its log now says which window was in the way.
- A block page left open in a window you're not looking at goes back to its site more reliably when the mode ends. It could stop checking for good if going back was interrupted, or if one check never finished loading.

## 2.5
- Fixed a rare mix-up where Focus Guard could take a newly opened app or browser window for a different one. Windows reuses the number it gives each running app soon after one closes, and Focus Guard remembered names by that number alone, so a new Firefox window could be treated as the Chrome that had just closed (and a blocked app's number could make an unrelated new app look blocked). It now checks the app is still the same one before trusting what it remembered.

## 2.4
- A blocked site that's already open when a mode starts is now blocked straight away, even in a browser window you're not using right then. Before, a video kept playing until you clicked into its window (pausing it, say), and only then did the block page appear.
- Focus Guard brings such a window forward for a moment, swaps the page for the block page, and gives the focus back to the app you were in. It waits while you're typing, never jumps in front of a full-screen game or video, and leaves windows on other virtual desktops alone. A minimized window is swapped as soon as you open it.
- Keys Focus Guard presses itself no longer count as your typing for the typing guard.

## 2.3
- Blocking now works in every browser and in every private or incognito window: Chrome, Edge, Firefox, Brave, Opera, Vivaldi, Arc and the rest, and any browser Windows lists as installed. While a mode or timer blocks sites, Focus Guard sets Windows' proxy setup script to a tiny one it serves on your PC only, so browsers refuse blocked sites themselves. Everything else still goes straight to the internet, and your settings go back as they were when blocking stops.
- Where it can, the tab is still swapped for the calm block page. In a browser it can't do that in, the blocked site just won't load.
- If you set up your own proxy in Windows, Focus Guard leaves it alone and blocks through the address bar as before. To turn the new part off, add EveryBrowser=false to settings.ini.
- Blocked sites in Firefox now get the calm block page too (Focus Guard couldn't find Firefox's address bar before).
- Switching a mode off and straight back on no longer sends the browser window to the taskbar.

## 2.2
- A tab showing the block page now goes back to the page you wanted as soon as that site opens again: when you switch to Off or another mode that allows it, when a break starts, when the session ends, or when Focus Guard is turned off. Refreshing the tab does the same. Before, the block page stayed until you typed the address again.

## 2.1
- Focus Guard is now mainly a site and app blocker, built around focus modes. Work, Study and Deep focus come ready to use: pick one and it blocks that mode's lists and apps until you switch, with no timer needed. Make your own modes, rename them or delete them.
- Ready-made block lists you tick on or off for each mode: Social media, News, Video and streaming, Gaming, Shopping, Gambling and Adult content, plus My sites and any lists of your own. Add or take off sites in any list, make a copy of one, or put a list back as it came.
- The Adult content and Gambling lists can grow to tens of thousands of sites from open lists (Sinfonietta, Clefspeare13 and bigdargon through StevenBlack/hosts, MIT licence). The toolkit downloads them when a mode uses them and refreshes them weekly; Focus Guard itself still never goes online. You can turn this off.
- Blocking a site still blocks the addresses under it, and a list can keep one open with a ! line (the Shopping list blocks amazon.com but not aws.amazon.com). Big lists are checked in an instant.
- The timer (Pomodoro or one stretch) now blocks with the mode you're in. The sites and apps you blocked before move into My sites and every mode.
- The typing guard moved to its own section at the bottom of the page and works in every mode, even Off.

## 2.0
- Focus sessions: pick websites and apps to block, then start a session from the Focus Guard page or its tile in the tray panel. A blocked site in Chrome, Edge, Firefox, Brave, Opera or Vivaldi is swapped for a calm page with a countdown, and a blocked app is sent to the taskbar whenever it opens.
- A built-in Pomodoro timer: focus and break periods take turns (25 and 5 minutes to start with, 4 rounds), with a small notice and a soft chime as each one starts. Blocking pauses during breaks unless you keep it on. Pause, skip a break or end the session any time, or run one long stretch instead.
- Locked sessions, for the days you really need them: once started, a locked session can't be stopped, paused or shortened, nothing can be unblocked, and Focus Guard can't be turned off or removed until it ends. It carries on after a restart, and changing the PC's clock doesn't end it early. A lock never lasts more than 12 hours.
- The typing guard has its own switch, so you can use Focus Guard just for blocking.

## 1.1
- Part of Oyster Toolkit now, the new name for Windows Unlocked Toolkit. Your settings, and whether it's turned on or off, carry over.

## 1.0
- First version. Windows that take the focus by themselves while you type are sent back behind yours, and their taskbar button flashes.
- Anything you switch to yourself always goes through: clicks, Alt+Tab, the Windows key, Enter and shortcuts.
- Pick apps that may always come to the front, and apps that never do, on its page in the tray app.
