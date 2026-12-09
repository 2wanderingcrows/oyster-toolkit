"""Builds the website's tool pictures (site/assets/<id>.png) from the self-test renders.

The tray app, Sound Mixer and Leanback self-tests in .github/workflows/build.yml draw their
windows with sample data. Collect those PNGs (settings-*.png, mixer*.png, tray-menu.png,
leanback-quick-menu.png) into one folder, then run:

    python scripts/site-shots.py <renders folder> <output folder>

and copy the results into site/assets/. The hero picture, site/assets/toolkit.png, is
site-toolkit.png from the tray app's self-test as it is.
"""
import sys, os
from PIL import Image, ImageDraw, ImageFilter
SRC = sys.argv[1]; OUT = sys.argv[2]; os.makedirs(OUT, exist_ok=True)
W, H = 2400, 1280

def hexrgb(h): h = h.lstrip('#'); return tuple(int(h[i:i+2], 16) for i in (0, 2, 4))
def mix(a, b, t): return tuple(round(a[i] * (1 - t) + b[i] * t) for i in range(3))

def stage(accent):
    a = hexrgb(accent); white = (255, 255, 255)
    c1, c2 = mix(white, a, 0.16), mix(white, a, 0.07)
    im = Image.new('RGB', (W, H))
    px = im.load()
    for y in range(H):
        for x in range(0, W):
            t = (x / W * 0.7 + y / H * 0.3)
            px[x, y] = mix(c1, c2, t)
    return im.convert('RGBA')

def rounded(img, r):
    m = Image.new('L', img.size, 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, img.width - 1, img.height - 1), r, fill=255)
    out = img.convert('RGBA'); out.putalpha(m); return out

def place(st, img, x, y, r=28, shadow=0.18):
    img = rounded(img, r)
    sh = Image.new('RGBA', st.size, (0, 0, 0, 0))
    blk = Image.new('RGBA', img.size, (20, 28, 60, int(255 * shadow)))
    sh.paste(blk, (x, y + 16), img)
    sh = sh.filter(ImageFilter.GaussianBlur(34))
    st.alpha_composite(sh)
    st.alpha_composite(img, (x, y))

def page_crop(name, y0=0, x0=520, x1=None, h=None):
    im = Image.open(os.path.join(SRC, name)).convert('RGBA')
    x1 = x1 or im.width - 40
    h = h or round((x1 - x0) / 1.95)
    return im.crop((x0, y0, x1, min(im.height, y0 + h)))

def page_card(tool, accent, name, y0=20, extra=None):
    st = stage(accent)
    side, top = 150, 110
    crop = page_crop(name, y0, h=1)  # width only
    s = (W - 2 * side) / crop.width
    need = round((H - top) / s) + 2
    crop = page_crop(name, y0, h=need)
    if crop.height < need:  # short page: pad with its own background
        pad = Image.new('RGBA', (crop.width, need), crop.getpixel((10, crop.height - 5))); pad.paste(crop, (0, 0)); crop = pad
    crop = crop.resize((W - 2 * side, H - top + 2), Image.LANCZOS)
    # Rounded top corners only: the window runs off the bottom of the picture.
    tall = Image.new('RGBA', (crop.width, crop.height + 60), crop.getpixel((10, crop.height - 2)))
    tall.paste(crop, (0, 0))
    place(st, tall, side, top)
    if extra: extra(st)
    st.convert('RGB').save(os.path.join(OUT, tool + '.png'), optimize=True)
    print('wrote', tool, crop.size)

def lean():
    im = Image.open(os.path.join(SRC, 'leanback-quick-menu.png')).convert('RGB')
    bg = im.getpixel((5, 5))
    st = Image.new('RGB', (W, H), bg)
    st.paste(im, ((W - im.width) // 2, (H - im.height) // 2 + 20))
    st.save(os.path.join(OUT, 'leanback.png'), optimize=True); print('wrote leanback')

def panel_card(tool, accent, name, box, scale=1.0):
    st = stage(accent)
    im = Image.open(os.path.join(SRC, name)).convert('RGBA').crop(box)
    if scale != 1.0: im = im.resize((round(im.width * scale), round(im.height * scale)), Image.LANCZOS)
    place(st, im, (W - im.width) // 2, (H - im.height) // 2, r=0, shadow=0)
    st.convert('RGB').save(os.path.join(OUT, tool + '.png'), optimize=True); print('wrote', tool, im.size)


def load(n): return Image.open(os.path.join(SRC, n)).convert('RGBA')

def overlay_menu(st):
    m = load('leanback-quick-menu.png').crop((480, 120, 1440, 960))
    bg = Image.new('RGBA', m.size, (24, 26, 36, 255)); bg.alpha_composite(m)
    bg = bg.resize((round(m.width * 0.95), round(m.height * 0.95)), Image.LANCZOS)
    place(st, bg, W - bg.width - 70, H - bg.height - 60, r=36, shadow=0.35)

def overlay_media(st):
    m = load('mixer-media-glow.png').crop((92, 12, 862, 400))
    st.alpha_composite(m, (W - m.width - 60, H - m.height - 50))

def overlay_tray(st):
    m = load('tray-menu.png'); bb = m.getbbox(); m = m.crop(bb)
    s = 1000 / m.height; m = m.resize((round(m.width * s), 1000), Image.LANCZOS)
    st.alpha_composite(m, (W - m.width - 70, H - m.height - 60))

def mixers():
    st = stage('#0e8fa3')
    names = ['mixer.png', 'mixer-pills.png', 'mixer-glass-dark.png']
    ims = []
    for n in names:
        im = load(n); bb = im.getbbox(); im = im.crop(bb)
        s = 1200 / im.height; ims.append(im.resize((round(im.width * s), 1200), Image.LANCZOS))
    gap = 60; total = sum(i.width for i in ims) + gap * (len(ims) - 1)
    x = (W - total) // 2
    for im in ims: st.alpha_composite(im, (x, 40)); x += im.width + gap
    st.convert('RGB').save(os.path.join(OUT, 'soundmixer.png'), optimize=True); print('wrote soundmixer')

page_card('leanback', '#5b5bff', 'settings-lean.png', extra=overlay_menu)
page_card('mediatabjump', '#f2552c', 'settings-sound.png', y0=3230, extra=overlay_media)
mixers()
page_card('autozoom', '#d98e04', 'settings-az.png')
page_card('startupminimizer', '#16a37b', 'settings-sm.png')
page_card('focusguard', '#7b4dff', 'settings-focus.png')
page_card('windowtabs', '#6366f1', 'settings-tabs.png')
page_card('gamemode', '#16a34a', 'settings-game.png')
if os.path.exists(os.path.join(SRC, 'settings-privacy.png')):
    page_card('privacy', '#3b6cf6', 'settings-privacy.png', y0=1800)
print('Now run: python scripts/site-images.py (the website serves WebP copies of these)')
