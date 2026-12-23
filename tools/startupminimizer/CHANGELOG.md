# Startup Minimizer changelog

## 2.3
- Installs and updates now bring the app ready-built from its public source on GitHub, the same file for everyone, instead of building it on your PC. Updates are quicker, and Microsoft Defender sees one known file instead of a new one on every PC, which makes false alarms rarer.

## 2.2
- Fixes apps like Discord and Claude staying open at sign-in. They show a splash or updater window first and their real window later; it used to minimize only the first one. Now it watches each app for the whole watch time and minimizes every window it opens.
- An app that pops back up after loading is minimized again even if you're moving the mouse. It only backs off once you open the app yourself.

## 2.1
- Part of Oyster Toolkit now, the new name for Windows Unlocked Toolkit. Your settings, and whether it's turned on or off, carry over.

## 2.0
- Joins the toolkit, rebuilt as a small program with a page in the tray app.
- Lists your startup apps and lets you pick, per app: as usual, minimized, later, or later and minimized.
- Apps set to open later wait a minute (or the time you choose) after sign-in.
- Minimizes an app again if it pops itself back up right after starting.
- Keeps the apps list from the first version.

## 1.0
- First version: a script that minimized chosen apps at sign-in.
