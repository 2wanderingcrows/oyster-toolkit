#!/usr/bin/env python3
"""Build the all-in-one installer and the website from the tools/ folder.

Usage:  python scripts/build.py                    installer with each tool's source only
        python scripts/build.py --stage <dir>      write the tool folders as packed, for building
        python scripts/build.py --binaries <dir>   installer that also carries the built apps

Every tool's app is built once on GitHub (scripts/build-tools.ps1 runs each tool's Build.ps1 on the
--stage folders) and packed with --binaries, so every PC gets the same file, which can be code-signed.
Each Install.ps1 copies that file into place, and runs Build.ps1 itself only when there is none (a
build without --binaries, or a tool folder copied straight from the repository).

Writes to dist/ (not committed; GitHub Actions publishes it to GitHub Pages):
  dist/install.ps1                 for:  irm <site>/install.ps1 | iex
  dist/OysterToolkit.cmd  the same installer as a double-clickable file
  dist/install-<id>.cmd   one tool on its own, as a double-clickable file
  dist/index.html                  the website (from site/index.template.html,
                                   site/showcase.json and site/assets/)
  dist/manifest.ini                each tool's newest version; the tray app reads it
                                   to update automatically, and the setup app embeds it

The setup app (OysterToolkitSetup.exe) is built on Windows by
scripts/build-setup.ps1 from dist/install.ps1 and dist/manifest.ini.

Each tool lives in tools/<id>/ with a tool.json (see CLAUDE.md for the fields).
Every file in the tool's folder except tool.json is embedded in the installer.
"""

import base64
import datetime
import hashlib
import html
import re
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOOLS = ROOT / "tools"
DIST = ROOT / "dist"
REPO_URL = "https://github.com/2wanderingcrows/oyster-toolkit"
# The website's own address (links, the one-line install command).
SITE_URL = "https://oystertoolkit.com"
# The GitHub Pages address that installed apps have built in. GitHub redirects it to SITE_URL, and it keeps
# working on its own if the domain ever lapses, so updates stay on it.
PAGES_URL = "https://2wanderingcrows.github.io/oyster-toolkit"
HERO_ALT = "The toolkit's settings window in dark mode on All tools, with a greeting banner and a card for each tool, next to the tray panel with profiles and a round switch for each tool"
REQUIRED = ["id", "name", "version", "summary", "install", "uninstall"]


def fail(msg):
    sys.exit(f"build failed: {msg}")


def ps_quote(text):
    if not text.isascii():
        fail(f"non-ASCII text isn't allowed in tool.json fields: {text!r}")
    return "'" + text.replace("'", "''") + "'"


def build_id():
    sha = os.environ.get("GITHUB_SHA", "")
    if not sha:
        try:
            sha = subprocess.run(["git", "rev-parse", "HEAD"], cwd=ROOT,
                                 capture_output=True, text=True).stdout.strip()
        except OSError:
            sha = ""
    date = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%d")
    return f"{date} ({sha[:7]})" if sha else date


def load_tools():
    tools = []
    for meta_path in sorted(TOOLS.glob("*/tool.json")):
        folder = meta_path.parent
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        for key in REQUIRED:
            if not meta.get(key):
                fail(f"{meta_path} is missing '{key}'")
        if meta["id"] != folder.name:
            fail(f"{meta_path}: id '{meta['id']}' must match its folder name '{folder.name}'")
        for key in ("install", "uninstall"):
            if not (folder / meta[key]).is_file():
                fail(f"{meta_path}: {key} script '{meta[key]}' doesn't exist")
        # CLAUDE.md holds the tool's rules for Claude sessions; users don't need it on their PC.
        files = sorted(p for p in folder.rglob("*") if p.is_file() and p.name not in ("tool.json", "CLAUDE.md"))
        meta["files"] = [(p.relative_to(folder).as_posix().replace("/", "\\"), p.read_bytes()) for p in files]
        if meta["id"] == "toolkit":
            # The tray app compares its own version with the installed one to decide whether it needs
            # a restart, so the packed copy always carries tool.json's version, never a stale constant.
            stamped = []
            for name, data in meta["files"]:
                if name == "OysterToolkit.cs":
                    data, n = re.subn(rb'(public const string Version = ")[0-9.]+(")', rb'\g<1>' + str(meta["version"]).encode() + rb'\g<2>', data, count=1)
                    if n != 1:
                        fail("couldn't find Program.Version in tools/toolkit/OysterToolkit.cs")
                stamped.append((name, data))
            meta["files"] = stamped
        meta.setdefault("order", 100)
        meta.setdefault("admin", False)
        meta.setdefault("replaces", {})
        meta.setdefault("startup", [])
        tools.append(meta)
    if not tools:
        fail("no tools found in tools/")
    tools.sort(key=lambda t: (t["order"], t["name"].lower()))
    return tools


def stage(tools, out):
    """The tool folders exactly as the installer packs them (tool.json and CLAUDE.md left out, the tray app's
    version stamped), plus the updater, for scripts/build-tools.ps1 to build on Windows."""
    if out.exists():
        shutil.rmtree(out)
    for t in tools:
        for name, data in t["files"]:
            f = out / t["id"] / name.replace("\\", "/")
            f.parent.mkdir(parents=True, exist_ok=True)
            f.write_bytes(data)
    for name in ("OysterUpdater.cs", "Build.ps1"):
        f = out / "updater" / name
        f.parent.mkdir(parents=True, exist_ok=True)
        f.write_bytes((ROOT / "updater" / name).read_bytes())
    print(f"Staged {len(tools)} tool(s) and the updater in {out}")


def add_binaries(tools, bins):
    """Every tool with a Build.ps1 carries the app GitHub built from it (<bins>/<id>/<App>.exe), next to its
    source. A missing one fails the build, so the website never ships an installer that compiles on the PC."""
    for t in tools:
        if not any(name == "Build.ps1" for name, _ in t["files"]):
            continue
        exes = sorted((bins / t["id"]).glob("*.exe"))
        if len(exes) != 1:
            fail(f"{bins / t['id']} should hold exactly one built .exe for {t['name']} (found {len(exes)})")
        t["files"].append((exes[0].name, exes[0].read_bytes()))
    updater = bins / "updater" / "OysterUpdater.exe"
    if not updater.is_file():
        fail(f"{updater} is missing")
    return updater.read_bytes()


def tool_block(t):
    replaces = "; ".join(
        f"@{{ Id = {ps_quote(i)}; Detect = {ps_quote(d)} }}" for i, d in sorted(t["replaces"].items())
    )
    files = ",\n".join(
        f"            @{{ Path = {ps_quote(path)}; Data = '{base64.b64encode(data).decode()}' }}"
        for path, data in t["files"]
    )
    return (
        "    @{\n"
        f"        Id = {ps_quote(t['id'])}; Name = {ps_quote(t['name'])}; Version = {ps_quote(t['version'])}\n"
        f"        Summary = {ps_quote(t['summary'])}\n"
        f"        Install = {ps_quote(t['install'])}; Uninstall = {ps_quote(t['uninstall'])}\n"
        f"        Admin = {'$true' if t['admin'] else '$false'}; Detect = {ps_quote(t.get('detect', ''))}\n"
        f"        Replaces = @({replaces})\n"
        f"        Startup = @({', '.join(ps_quote(n) for n in t['startup'])})\n"
        "        Files = @(\n"
        f"{files}\n"
        "        )\n"
        "    }"
    )


CMD_HEADER = (
    "@echo off\r\n"
    "title Oyster Toolkit\r\n"
    "rem Everything below the marker line is the PowerShell installer. This header\r\n"
    "rem reads this same file and runs that part. \"Bypass\" applies to this run only.\r\n"
    "set \"OYSTER_SELF=%~f0\"\r\n"
    "powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "
    "\"$t=[IO.File]::ReadAllText($env:OYSTER_SELF); $m='#'+'#OYSTER-POWERSHELL-BELOW#'+'#'; "
    "Invoke-Expression $t.Substring($t.IndexOf($m))\"\r\n"
    "echo.\r\n"
    "pause\r\n"
    "exit /b\r\n"
)


def load_showcase():
    path = ROOT / "site" / "showcase.json"
    if not path.is_file():
        return {}, []
    data = json.loads(path.read_text(encoding="utf-8"))
    return data.get("tools", {}), data.get("upcoming", [])


def rich(text):
    """Escape text, then turn **bold** into <b>bold</b>."""
    parts = html.escape(text).split("**")
    return "".join(f"<b>{p}</b>" if i % 2 else p for i, p in enumerate(parts))


def picture(src, alt, attrs, sizes, widths=(1200, 2400), cls=""):
    """<picture> with the WebP copies from scripts/site-images.py and the PNG as a fallback."""
    e = html.escape
    path = ROOT / "site" / src
    if not path.exists():
        fail(f"{src} is missing")
    stem = src[:-4]
    stamp = path.with_suffix(".webp.src")
    if not stamp.exists() or stamp.read_text().strip() != hashlib.sha256(path.read_bytes()).hexdigest()[:16] or \
            not all((ROOT / "site" / f"{stem}-{w}.webp").exists() for w in (480, 1200, 2400)):
        fail(f"{src} has no up-to-date WebP copies: run python scripts/site-images.py")
    srcset = ", ".join(f"{e(stem)}-{w}.webp {w}w" for w in widths)
    c = f" class=\"{cls}\"" if cls else ""
    return (f"<picture{c}><source type=\"image/webp\" srcset=\"{srcset}\" sizes=\"{sizes}\">"
            f"<img src=\"{e(src)}\" alt=\"{e(alt)}\" {attrs}></picture>")


def gallery(show):
    """The tool's main picture, and thumbnails that swap in its other pictures."""
    shots = [{"image": show["image"], "alt": show.get("alt", "")}] + list(show.get("gallery", []))
    big = "(max-width: 900px) 100vw, 820px"
    slides = []
    for i, s in enumerate(shots):
        # The first one loads right after the hero; the rest load as they come near the screen.
        load = "decoding=\"async\" fetchpriority=\"low\"" if i == 0 else "decoding=\"async\" loading=\"lazy\""
        slides.append(picture(s["image"], s["alt"], f"width=\"1200\" height=\"640\" {load}", big,
                              cls="slide on" if i == 0 else "slide"))
    out = "      <figure class=\"gallery\">\n        <div class=\"stage\">" + "".join(slides) + "</div>\n"
    if len(shots) > 1:
        thumbs = "".join(
            f"<button type=\"button\" class=\"thumb-btn{' on' if i == 0 else ''}\" aria-label=\"Show picture {i + 1}: {html.escape(s['alt'])}\""
            f"{' aria-current=\"true\"' if i == 0 else ''}>"
            + picture(s["image"], "", "width=\"240\" height=\"128\" loading=\"lazy\" decoding=\"async\"", "160px", widths=(480,))
            + "</button>" for i, s in enumerate(shots))
        out += f"        <div class=\"thumbs\">{thumbs}</div>\n"
    return out + "      </figure>\n"


def tool_card(t, show, index, names=None):
    e = html.escape
    show = show or {}
    src = f"{REPO_URL}/tree/main/tools/{t['id']}"
    accent = e(show.get("accent", ""))
    style = f" style=\"--tool:{accent}\"" if accent else ""
    image = show.get("image")
    # The tool's icon from the toolkit's icon set (scripts/icons.py); the tray app's is the oyster.
    glyph = "oyster" if t["id"] == "toolkit" else t["id"]
    if (ROOT / "site" / "assets" / "icons" / f"{glyph}.svg").exists():
        thumb = f"<img class=\"glyph\" src=\"assets/icons/{e(glyph)}.svg\" alt=\"\">"
    elif image:
        thumb = f"<img src=\"{e(image)}\" alt=\"\" loading=\"lazy\">"
    else:
        thumb = f"<span>{e(t['name'][:1])}</span>"
    bullets = "\n".join(f"          <li>{rich(b)}</li>" for b in show.get("bullets", []))
    checks = f"        <ul class=\"checks\">\n{bullets}\n        </ul>\n" if bullets else ""
    admin = "Needs admin" if t.get("admin") else "No admin needed"
    figure = gallery(show) if image else ""
    also = "".join(
        f"        <p class=\"also\">Includes <b>{e((names or {}).get(a, a))}</b>, which installs on its own: "
        f"<a href=\"install-{e(a)}.cmd\" download>install just {e((names or {}).get(a, a))}</a>.</p>\n"
        for a in show.get("also", []))
    return (
        f"    <details class=\"tool\" id=\"{e(t['id'])}\"{style} open>\n"
        "      <summary>\n"
        f"        <span class=\"thumb\">{thumb}</span>\n"
        f"        <span class=\"title\"><b>{e(t['name'])}</b> <span class=\"ver\">v{e(t['version'])}</span>"
        f"<span class=\"tagline\">{e(show.get('tagline', t['summary']))}</span></span>\n"
        "        <span class=\"chev\" aria-hidden=\"true\"></span>\n"
        "      </summary>\n"
        "      <div class=\"body\">\n"
        "      <div class=\"copy\">\n"
        f"        <p class=\"problem\">{rich(show.get('problem', t['summary']))}</p>\n"
        f"{checks}"
        f"        <div class=\"meta\"><a class=\"btn small\" href=\"install-{e(t['id'])}.cmd\" download>Install just this</a>"
        f"<span class=\"pill\">{admin}</span><a class=\"more\" href=\"{src}\">Details and source &rarr;</a></div>\n"
        f"{also}"
        "      </div>\n"
        f"{figure}"
        "      </div>\n"
        "    </details>"
    )


def build_site(tools, build):
    template = (ROOT / "site" / "index.template.html").read_text(encoding="utf-8")
    showcase, upcoming = load_showcase()
    # A tool with "mergedInto" has no card of its own: it's a feature on another tool's card.
    shown = [t for t in tools if not (showcase.get(t["id"]) or {}).get("mergedInto")]
    names = {t["id"]: t["name"] for t in tools}
    cards = "\n".join(tool_card(t, showcase.get(t["id"]), i, names) for i, t in enumerate(shown))
    soon = "\n".join(
        f"      <li><b>{html.escape(u['name'])}</b><span>{html.escape(u.get('note', ''))}</span></li>"
        for u in upcoming
    )
    if not upcoming:  # nothing announced: drop the "Coming later" block
        template = re.sub(r"\s*<!--UPCOMING-->.*?<!--/UPCOMING-->", "", template, flags=re.S)
    return (template.replace("{{TOOLS}}", cards)
                    .replace("{{UPCOMING}}", soon)
                    .replace("{{TOOL_COUNT}}", str(len(shown)))
                    .replace("{{BUILD}}", html.escape(build))
                    .replace("{{REPO_URL}}", REPO_URL)
                    .replace("{{SITE_URL}}", SITE_URL)
                    .replace("{{HERO_IMG}}", picture("assets/toolkit.png", HERO_ALT,
                             "width=\"1200\" height=\"640\" fetchpriority=\"high\"", "(max-width: 1260px) 100vw, 1200px")))


def build_manifest(tools, build):
    """Flat key=value lines (no JSON parser needed in the C# 5 apps)."""
    def clean(text):
        if not text.isascii() or "\n" in text:
            fail(f"manifest text must be one line of ASCII: {text!r}")
        return text
    lines = [
        "# Oyster Toolkit: the newest version of each tool.",
        "# The tray app downloads this to see if there are updates. Generated by scripts/build.py.",
        f"build={clean(build)}",
        f"installer={PAGES_URL}/install.ps1",
        "tools=" + ",".join(t["id"] for t in tools),
    ]
    for t in tools:
        for key in ("name", "version", "summary", "detect"):
            lines.append(f"{t['id']}.{key}={clean(str(t.get(key, '')))}")
        lines.append(f"{t['id']}.admin={'true' if t['admin'] else 'false'}")
        if t["replaces"]:
            # Tools this one took over: a PC with one of them gets this one on its next update.
            lines.append(f"{t['id']}.replaces=" + ",".join(
                clean(f"{i}|{d}") for i, d in sorted(t["replaces"].items())))
    return "\r\n".join(lines) + "\r\n"


def updater_parts(exe=None):
    """The standalone updater (updater/OysterUpdater.cs), embedded in every installer. It keeps tools
    installed without the tray app up to date. With the app GitHub built from it, the installer carries
    that too and puts it in place; without, the installer builds it. The stamp changes whenever what it
    carries does, so an installer only replaces it when it changed."""
    data = (ROOT / "updater" / "OysterUpdater.cs").read_bytes()
    stamp = hashlib.sha1(exe if exe else data).hexdigest()[:12]
    return base64.b64encode(data).decode(), (base64.b64encode(exe).decode() if exe else ""), stamp


def make_script(template, tools, build, updater_exe=None):
    updater, updater_bin, stamp = updater_parts(updater_exe)
    script = (template.replace("__TOOLS__", ",\n".join(tool_block(t) for t in tools))
                      .replace("__UPDATER_EXE__", updater_bin)
                      .replace("__UPDATER__", updater)
                      .replace("__UPDATER_STAMP__", stamp)
                      .replace("__BUILD__", build)
                      .replace("__REPO_URL__", REPO_URL))
    if not script.isascii():
        fail("the installer must be plain ASCII")
    return script.replace("\r\n", "\n").replace("\n", "\r\n")


SITE = re.compile(r"^!?(?=.{4,253}$)([a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z0-9-]{2,63}(/[A-Za-z0-9._~%/+-]*)?$")


def check_presets():
    """Focus Guard's ready-made block lists: a header naming each, and one valid site per line."""
    folder = TOOLS / "focusguard" / "presets"
    if not folder.is_dir():
        return
    for f in sorted(folder.glob("*.txt")):
        lines = f.read_text(encoding="ascii").splitlines()
        if not any(l.startswith("# Name: ") for l in lines):
            fail(f"{f.name}: needs a '# Name: ...' line at the top")
        seen = set()
        for n, line in enumerate(lines, 1):
            t = line.strip()
            if not t or t.startswith("#"):
                if t.startswith("# Download: ") and not t[12:].startswith("https://"):
                    fail(f"{f.name}:{n}: downloads must use https")
                continue
            if t != t.lower() or not SITE.match(t) or t.startswith("www."):
                fail(f"{f.name}:{n}: not a site: {t!r}")
            if t in seen:
                fail(f"{f.name}:{n}: listed twice: {t}")
            seen.add(t)


def check_no_ellipses():
    """Max's rule: UI text never ends in "..." because it didn't fit. Long labels wrap between words instead,
    so TextTrimming (WPF) and ellipsis flags (WinForms, GDI) aren't allowed anywhere in the apps' sources."""
    banned = re.compile(r"TextTrimming|EndEllipsis|PathEllipsis|WordEllipsis|AutoEllipsis|DT_END_ELLIPSIS|DT_WORD_ELLIPSIS|DT_PATH_ELLIPSIS")
    found = []
    for folder in (TOOLS, ROOT / "setup", ROOT / "updater"):
        for f in sorted(folder.rglob("*")):
            if f.suffix.lower() not in (".cs", ".xaml"):
                continue
            for n, line in enumerate(f.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                if banned.search(line):
                    found.append(f"{f.relative_to(ROOT)}:{n}")
    if found:
        fail("text is cut off with an ellipsis (wrap it between words instead): " + ", ".join(found))


def _focus_ring_class(text):
    """The FocusRing class's source, from its declaration to its closing brace, indentation removed."""
    i = text.find("static class FocusRing")
    if i < 0:
        return None
    depth = 0
    for k in range(text.index("{", i), len(text)):
        if text[k] == "{":
            depth += 1
        elif text[k] == "}":
            depth -= 1
            if depth == 0:
                return "\n".join(l.strip() for l in text[i:k + 1].splitlines() if l.strip())
    return None


def check_focus_ring():
    """Max's rule: a click never leaves a ring, border or shade on a button. Every app with WPF windows carries the
    same FocusRing class (the keyboard focus goes to a button only from the keyboard), turns it on, and runs its
    real-mouse self-test; and no template may light up on logical focus (IsFocused), which a click sets."""
    wpf = re.compile(r"System\.Windows\.(Controls\b|Window\b|Markup\b)|<Window\b")
    sources = []
    for folder in (TOOLS, ROOT / "setup", ROOT / "updater"):
        for f in sorted(folder.rglob("*")):
            if f.suffix.lower() in (".cs", ".xaml"):
                sources.append((f, f.read_text(encoding="utf-8", errors="replace")))
    canon = _focus_ring_class((TOOLS / "toolkit" / "OysterToolkit.cs").read_text(encoding="utf-8"))
    if canon is None:
        fail("tools/toolkit/OysterToolkit.cs: the FocusRing class is missing")
    problems = []
    for f, text in sources:
        name = str(f.relative_to(ROOT))
        for n, line in enumerate(text.splitlines(), 1):
            if re.search(r"Property=[\"']IsFocused[\"']", line):
                problems.append(f"{name}:{n}: a trigger on IsFocused (use IsKeyboardFocused, which FocusRing guards)")
        if f.suffix.lower() != ".cs" or not wpf.search(text):
            continue
        ring = _focus_ring_class(text)
        if ring is None:
            problems.append(f"{name}: has WPF windows but no FocusRing class (copy it from tools/toolkit/OysterToolkit.cs)")
            continue
        if ring != canon:
            problems.append(f"{name}: its FocusRing class differs from the one in tools/toolkit/OysterToolkit.cs (keep every copy the same)")
        calls_install = re.search(r"FocusRing\.Install\(\)", text) is not None
        calls_test = re.search(r"FocusRing\.SelfTest\(", text) is not None
        if not calls_install:
            problems.append(f"{name}: never calls FocusRing.Install() at startup")
        if not calls_test:
            problems.append(f"{name}: never runs FocusRing.SelfTest on its windows")
    if problems:
        fail("buttons could keep a ring after a click: " + "; ".join(problems))


def _sources(suffixes, folders=None):
    """(path, text) of every file with one of these suffixes under the apps' folders."""
    out = []
    for folder in folders or (TOOLS, ROOT / "setup", ROOT / "updater"):
        for f in sorted(folder.rglob("*")):
            if f.is_file() and f.suffix.lower() in suffixes:
                out.append((f, f.read_text(encoding="utf-8", errors="replace")))
    return out


def _cs_strings(line):
    """The string literals on one line of C#, skipping a line that is only a comment."""
    if line.lstrip().startswith("//"):
        return []
    return [m.group(1) for m in re.finditer(r'@?"((?:[^"\\]|\\.)*)"', line)]


def _user_text(include_cs=True):
    """(place, text) of everything a user reads: READMEs, the site, XAML text and C# string literals."""
    out = []
    docs = [ROOT / "README.md", ROOT / "site" / "showcase.json", ROOT / "site" / "index.template.html"]
    docs += sorted(TOOLS.glob("*/README.md"))
    for f in docs:
        if f.is_file():
            for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
                out.append((f"{f.relative_to(ROOT)}:{n}", line))
    for f, text in _sources((".xaml",)):
        for n, line in enumerate(text.splitlines(), 1):
            for a in re.finditer(r'\b(Text|Content|Header|ToolTip|Title|Tag)="([^"]*)"', line):
                out.append((f"{f.relative_to(ROOT)}:{n}", a.group(2)))
    if include_cs:
        for f, text in _sources((".cs",)):
            for n, line in enumerate(text.splitlines(), 1):
                if "spelling-ok" in line:
                    continue
                for s in _cs_strings(line):
                    out.append((f"{f.relative_to(ROOT)}:{n}", s))
    return out


BRITISH = re.compile(r"\b(colour\w*|favourite\w*|behaviour\w*|centre[sd]?|centring|grey\w*|"
                     r"(organ|custom|recogn|minim|maxim|optim|personal|summar|prior|initial|real|synchron|normal|"
                     r"apolog|categor|visual|util|author|emphas)is(e|ed|es|ing|ation)s?)\b", re.I)


def check_american_spelling():
    """Max's rule: American spelling everywhere users read (color, gray, recognize). A line that has to match
    another app's own British text (a button name to find) carries the comment spelling-ok."""
    found = [f"{place} ({m.group(0)})" for place, text in _user_text() if "spelling-ok" not in text
             for m in BRITISH.finditer(text)]
    if found:
        fail("British spelling in text users read (use American spelling): " + ", ".join(found))


EMOJI = re.compile("[\U0001F000-\U0001FAFF\u2600-\u27BF\u2B00-\u2BFF\uFE0F]")


def check_no_emoji():
    """Max's rule: no emoji in READMEs, the site or the apps' text."""
    found = [place for place, text in _user_text() if EMOJI.search(text)]
    found += [f"{f.relative_to(ROOT)}" for f in sorted(TOOLS.glob("*/CHANGELOG.md"))
              if EMOJI.search(f.read_text(encoding="utf-8"))]
    if found:
        fail("emoji in user-facing text: " + ", ".join(found))


def check_no_hand_cursor():
    """Max's rule: never the hand/pointer cursor anywhere. Keep the arrow and show a hover shade instead."""
    banned = re.compile(r"Cursors\.Hand\b|Cursor=\"Hand\"|IDC_HAND\b|\b32649\b")
    found = [f"{f.relative_to(ROOT)}:{n}" for f, text in _sources((".cs", ".xaml"))
             for n, line in enumerate(text.splitlines(), 1) if banned.search(line)]
    if found:
        fail("hand cursor used (keep the arrow and add a hover shade): " + ", ".join(found))


def check_defender_read_only():
    """Max's rule since tray 1.97: the toolkit only reads Microsoft Defender's status. Nothing may change Defender's
    settings or add exclusions (that got the tray app flagged as a Trojan)."""
    banned = re.compile(r"(Set|Add|Remove)-MpPreference|Exclusion(Path|Process|Extension)|DisableAntiSpyware|"
                        r"MpPreference\W{1,6}(Set|Add|Remove)\b|Windows Defender.{1,3}Exclusions", re.I)
    found = [f"{f.relative_to(ROOT)}:{n}" for f, text in _sources((".cs", ".ps1", ".cmd", ".xaml"),
                                                                     (TOOLS, ROOT / "setup", ROOT / "updater", ROOT / "scripts"))
             for n, line in enumerate(text.splitlines(), 1) if banned.search(line)]
    if found:
        fail("code that changes Microsoft Defender (the toolkit may only read its status): " + ", ".join(found))


# The only files allowed to name the old product: they carry deliberate migration fallbacks for old installs.
OLD_NAME_FALLBACKS = {"scripts/installer-template.ps1", "setup/Setup.cs", "tools/toolkit/Install.ps1",
                      "tools/toolkit/Uninstall.ps1", "tools/toolkit/OysterToolkit.cs"}


def check_old_names():
    """Max's rule: the toolkit is Oyster. Nothing new says "Windows Unlocked" or "wut" (env vars, folders, copy)."""
    banned = re.compile(r"windows ?unlocked|\bwut(_\w+)?\b", re.I)
    found = []
    for f, text in _sources((".cs", ".ps1", ".cmd", ".xaml", ".md", ".json", ".html", ".py", ".yml"),
                            (TOOLS, ROOT / "setup", ROOT / "updater", ROOT / "scripts", ROOT / "site")):
        rel = f.relative_to(ROOT).as_posix()
        if rel in OLD_NAME_FALLBACKS or f.name in ("CHANGELOG.md", "CLAUDE.md") or rel == "scripts/build.py":
            continue
        found += [f"{rel}:{n}" for n, line in enumerate(text.splitlines(), 1) if banned.search(line)]
    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    found += [f"README.md:{n}" for n, line in enumerate(readme.splitlines(), 1) if banned.search(line)]
    if found:
        fail("old product name (use Oyster names): " + ", ".join(found))


def check_changelog_version():
    """Every version bump has its own section at the top of the tool's CHANGELOG.md (the release notes)."""
    for meta_path in sorted(TOOLS.glob("*/tool.json")):
        version = str(json.loads(meta_path.read_text(encoding="utf-8"))["version"])
        log = meta_path.parent / "CHANGELOG.md"
        if not log.is_file():
            fail(f"{meta_path.parent.relative_to(ROOT)} has no CHANGELOG.md")
        top = next((l[3:].strip() for l in log.read_text(encoding="utf-8").splitlines() if l.startswith("## ")), None)
        if top != version:
            fail(f"{log.relative_to(ROOT)}: the top section is '## {top}' but tool.json says {version}; add a section for {version}")


def check_install_scripts():
    """Install and uninstall scripts run silently during automatic updates: plain ASCII, and they never wait for
    the user."""
    for f in sorted(TOOLS.glob("*/*.ps1")):
        data = f.read_bytes()
        if not data.isascii():
            fail(f"{f.relative_to(ROOT)} must be plain ASCII")
        for n, line in enumerate(data.decode("ascii").splitlines(), 1):
            code = line.split("#")[0]
            if re.search(r"\bRead-Host\b|^\s*pause\s*$|\[Console\]::ReadKey", code, re.I):
                fail(f"{f.relative_to(ROOT)}:{n}: waits for the user (updates run it in a hidden window)")


def check_prebuilt_apps():
    """Users get the app GitHub built (and signs), so each tool has a Build.ps1 that compiles it, and its
    Install.ps1 copies the built copy into place, calling Build.ps1 only when there is none. An Install.ps1
    that compiles by itself would put a different, unsigned exe on every PC (see CLAUDE.md)."""
    for meta_path in sorted(TOOLS.glob("*/tool.json")):
        folder = meta_path.parent
        if not list(folder.glob("*.cs")):
            continue
        rel = folder.relative_to(ROOT)
        if len(list(folder.glob("*.cs"))) != 1:
            fail(f"{rel}: Build.ps1 builds one .cs file per tool")
        if not (folder / "Build.ps1").is_file():
            fail(f"{rel} has no Build.ps1 (see CLAUDE.md, Adding a tool)")
        install = (folder / "Install.ps1").read_text(encoding="ascii")
        code = "\n".join(line.split("#")[0] for line in install.splitlines())
        if "Build.ps1" not in code:
            fail(f"{rel}/Install.ps1 must call Build.ps1 when there is no ready-built app next to it")
        if re.search(r"/out:|-OutputAssembly|csc\.exe", code, re.I):
            fail(f"{rel}/Install.ps1 compiles the app itself; leave that to Build.ps1 (see CLAUDE.md)")


def check_tool_rules_files():
    """Every tool keeps its standing rules in tools/<id>/CLAUDE.md, which Claude sessions read first. Sound Mixer is
    always on, so it never has startup entries a toolkit install would park."""
    for meta_path in sorted(TOOLS.glob("*/tool.json")):
        if not (meta_path.parent / "CLAUDE.md").is_file():
            fail(f"{meta_path.parent.relative_to(ROOT)} has no CLAUDE.md with its rules (see the other tools)")
    sm = TOOLS / "soundmixer" / "tool.json"
    if sm.is_file() and json.loads(sm.read_text(encoding="utf-8")).get("startup"):
        fail("tools/soundmixer/tool.json: Sound Mixer is always on, so it must not list startup entries")


def main():
    check_presets()
    check_no_ellipses()
    check_focus_ring()
    check_no_hand_cursor()
    check_defender_read_only()
    check_american_spelling()
    check_no_emoji()
    check_old_names()
    check_changelog_version()
    check_install_scripts()
    check_tool_rules_files()
    check_prebuilt_apps()
    sys.path.insert(0, str(ROOT / "scripts"))
    import icons
    stale = icons.check()
    if stale:
        sys.exit("The icon set is out of date in: " + ", ".join(stale) + ". Run python scripts/icons.py")
    tools = load_tools()
    args = sys.argv[1:]
    if len(args) == 2 and args[0] == "--stage":
        stage(tools, Path(args[1]).resolve())
        return
    updater_exe = None
    if len(args) == 2 and args[0] == "--binaries":
        updater_exe = add_binaries(tools, Path(args[1]).resolve())
    elif args:
        fail("usage: build.py [--stage <dir> | --binaries <dir>]")
    build = build_id()
    template = (ROOT / "scripts" / "installer-template.ps1").read_text(encoding="utf-8")
    script = make_script(template, tools, build, updater_exe)

    DIST.mkdir(exist_ok=True)
    (DIST / "install.ps1").write_bytes(script.encode("ascii"))
    (DIST / "OysterToolkit.cmd").write_bytes((CMD_HEADER + script).encode("ascii"))
    # One tool on its own: the same installer holding just that tool (install-leanback.cmd).
    for t in tools:
        header = CMD_HEADER.replace("title Oyster Toolkit", f"title {t['name']} - Oyster Toolkit")
        (DIST / f"install-{t['id']}.cmd").write_bytes((header + make_script(template, [t], build, updater_exe)).encode("ascii"))
    (DIST / "manifest.ini").write_bytes(build_manifest(tools, build).encode("ascii"))
    (DIST / "index.html").write_text(build_site(tools, build), encoding="utf-8")
    assets = ROOT / "site" / "assets"
    if assets.is_dir():
        shutil.copytree(assets, DIST / "assets", dirs_exist_ok=True, ignore=shutil.ignore_patterns("*.webp.src"))
    print(f"Built {len(tools)} tool(s): {', '.join(t['name'] for t in tools)}"
          + (" with their apps built on GitHub" if updater_exe else " as source only (each PC builds them)"))
    print(f"Build {build} -> {DIST}")


if __name__ == "__main__":
    main()
