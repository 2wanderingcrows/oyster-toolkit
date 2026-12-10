"""Make the website's light copies of each picture in site/assets.

For every assets/<name>.png it writes <name>-480.webp, <name>-1200.webp and <name>-2400.webp (WebP, quality 92: text
stays crisp at about a fifth of the PNG's size). The page serves those through srcset and keeps the
PNG as a fallback. Run it after changing a picture (scripts/site-shots.py reminds you):

    python scripts/site-images.py

build.py fails if a picture has no WebP copies or they're made from an older version of it.
Needs Pillow (pip install pillow).
"""
import hashlib
import sys
from pathlib import Path

from PIL import Image

ASSETS = Path(__file__).resolve().parent.parent / "site" / "assets"
WIDTHS = (480, 1200, 2400)
QUALITY = 92


def digest(png):
    return hashlib.sha256(png.read_bytes()).hexdigest()[:16]


def main():
    for png in sorted(ASSETS.glob("*.png")):
        stamp = png.with_suffix(".webp.src")  # which PNG the copies were made from
        if stamp.exists() and stamp.read_text().strip() == digest(png) and all(
                (ASSETS / f"{png.stem}-{w}.webp").exists() for w in WIDTHS):
            continue
        im = Image.open(png)
        im = im.convert("RGBA" if im.mode in ("RGBA", "LA", "P") else "RGB")
        for w in WIDTHS:
            x = im if im.width <= w else im.resize((w, round(im.height * w / im.width)), Image.LANCZOS)
            x.save(ASSETS / f"{png.stem}-{w}.webp", "WEBP", quality=QUALITY, method=6)
        stamp.write_text(digest(png) + "\n")
        print("wrote", png.stem, "webp copies")


if __name__ == "__main__":
    sys.exit(main())
