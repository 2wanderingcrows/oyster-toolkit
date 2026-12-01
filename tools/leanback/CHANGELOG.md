# Leanback Mode changelog

## 1.8
- Leanback scaling is no longer saved in Windows, so after a crash, power cut or reset the sign-in screen comes up at normal size instead of zoomed in. Before, it could stay zoomed in until Leanback Mode started a few minutes after sign-in, which looked like Leanback mode turning on by itself and then switching off.
- Switching back to desktop size is written to disk right away, so a crash soon after can't undo it.
- Locking the PC in Leanback mode shows the lock screen at normal size. Unlocking goes back to Leanback mode.
- If the screen wakes up or reconnects in Leanback mode and Windows puts normal scaling back, Leanback scaling comes back on by itself (not while a game is in front).
- The log notes the screen's scaling when Leanback Mode starts.

## 1.7
- The controller mouse now works when the controller turns on after you sign in (AntiMicroX is restarted when it sees the controller).
- Desktop scaling is put back when you sign out or shut down while in Leanback mode.
- Games no longer start zoomed in under Leanback scaling. New setting `FixGameScaling` (on by default).

## 1.6
- Leanback steps aside for apps with their own controller controls, such as Playnite, Kodi and Steam Big Picture. The Home button turns the controller mouse back on.

## 1.5
- Any controller button can open an app, for example Start opening Playnite.

## 1.4
- Silent automatic updates.

## 1.3
- Hold LT for smooth volume and window switching, and record your own key combos.

Earlier versions: see the [releases page](https://github.com/2wanderingcrows/windows-unlocked-toolkit/releases).
