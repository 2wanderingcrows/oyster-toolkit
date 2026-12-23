# Focus Guard: Max's rules

Read the root `CLAUDE.md` first. These rules are for Focus Guard only. Checks
that enforce a rule are named in brackets (self-tests that CI runs; the logic
self-test also runs on Linux with mono-mcs).

- Focus Guard is mainly a Cold Turkey-style site and app blocker. The typing
  guard is a side section.
- Starting a mode blocks matching pages at once, including a page playing a
  video behind another window. [CheckOthers in the "behind another app"
  checks]
- Blocks in every browser, private and incognito windows included (on by
  default). [every-browser check]
- When blocking ends, the block page goes back to the site by itself.
- A quick mode off and on never minimizes the browser.
- A locked session can't be stopped from the tray, by exiting or by
  uninstalling, up to its 12 hour cap.
- Clicking its tile turns off and one mode on by default; "every mode in turn"
  is the other choice.
- Each mode has its own banner art.
- Focus Guard itself never goes online. Downloaded block lists are fetched by
  the tray app, behind their own switch.
- A proxy setup the user already had is left alone.
