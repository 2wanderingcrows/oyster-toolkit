#!/usr/bin/env python3
"""Build the all-in-one installer and the website from the tools/ folder.

Usage:  python scripts/build.py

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
        files = sorted(p for p in folder.rglob("*") if p.is_file() and p.name != "tool.json")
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


def updater_parts():
    """The standalone updater's source (updater/OysterUpdater.cs), embedded in every installer. It keeps
    tools installed without the tray app up to date. The stamp changes whenever the source does, so an
    installer only rebuilds it when it changed."""
    data = (ROOT / "updater" / "OysterUpdater.cs").read_bytes()
    return base64.b64encode(data).decode(), hashlib.sha1(data).hexdigest()[:12]


def make_script(template, tools, build):
    updater, stamp = updater_parts()
    script = (template.replace("__TOOLS__", ",\n".join(tool_block(t) for t in tools))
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


def main():
    check_presets()
    check_no_ellipses()
    check_focus_ring()
    sys.path.insert(0, str(ROOT / "scripts"))
    import icons
    stale = icons.check()
    if stale:
        sys.exit("The icon set is out of date in: " + ", ".join(stale) + ". Run python scripts/icons.py")
    tools = load_tools()
    build = build_id()
    template = (ROOT / "scripts" / "installer-template.ps1").read_text(encoding="utf-8")
    script = make_script(template, tools, build)

    DIST.mkdir(exist_ok=True)
    (DIST / "install.ps1").write_bytes(script.encode("ascii"))
    (DIST / "OysterToolkit.cmd").write_bytes((CMD_HEADER + script).encode("ascii"))
    # One tool on its own: the same installer holding just that tool (install-leanback.cmd).
    for t in tools:
        header = CMD_HEADER.replace("title Oyster Toolkit", f"title {t['name']} - Oyster Toolkit")
        (DIST / f"install-{t['id']}.cmd").write_bytes((header + make_script(template, [t], build)).encode("ascii"))
    (DIST / "manifest.ini").write_bytes(build_manifest(tools, build).encode("ascii"))
    (DIST / "index.html").write_text(build_site(tools, build), encoding="utf-8")
    assets = ROOT / "site" / "assets"
    if assets.is_dir():
        shutil.copytree(assets, DIST / "assets", dirs_exist_ok=True, ignore=shutil.ignore_patterns("*.webp.src"))
    print(f"Built {len(tools)} tool(s): {', '.join(t['name'] for t in tools)}")
    print(f"Build {build} -> {DIST}")


if __name__ == "__main__":
    main()
