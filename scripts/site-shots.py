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

def page_card(tool, accent, name, y0=20, extra=None, out=None):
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
    st.convert('RGB').save(os.path.join(OUT, (out or tool) + '.png'), optimize=True)
    print('wrote', out or tool, crop.size)

def lean(out='leanback'):
    im = Image.open(os.path.join(SRC, 'leanback-quick-menu.png')).convert('RGB')
    bg = im.getpixel((5, 5))
    st = Image.new('RGB', (W, H), bg)
    st.paste(im, ((W - im.width) // 2, (H - im.height) // 2 + 20))
    st.save(os.path.join(OUT, out + '.png'), optimize=True); print('wrote', out)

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

# ---- More pictures per tool (the gallery under each tool's main picture): site/assets/<id>-2.png and so on.

def trimmed(n):
    im = load(n); bb = im.getbbox(); return im.crop(bb) if bb else im

def row(out, accent, names, height, gap=70, radius=0, shadow=0.0, dy=0):
    """Pictures side by side, scaled to one height, centred on the tool's stage."""
    st = stage(accent); ims = []
    for n in names:
        im = trimmed(n); s = height / im.height
        ims.append(im.resize((round(im.width * s), height), Image.LANCZOS) if s != 1 else im)
    total = sum(i.width for i in ims) + gap * (len(ims) - 1)
    x = (W - total) // 2
    for im in ims:
        if radius or shadow: place(st, im, x, (H - height) // 2 + dy, r=radius, shadow=shadow)
        else: st.alpha_composite(im, (x, (H - height) // 2 + dy))
        x += im.width + gap
    st.convert('RGB').save(os.path.join(OUT, out + '.png'), optimize=True); print('wrote', out)

def column(out, accent, names, width, gap=60, radius=0, shadow=0.0):
    """Pictures stacked, scaled to one width, centred on the tool's stage."""
    st = stage(accent); ims = []
    for n in names:
        im = trimmed(n); s = width / im.width
        ims.append(im.resize((width, round(im.height * s)), Image.LANCZOS))
    total = sum(i.height for i in ims) + gap * (len(ims) - 1)
    y = (H - total) // 2
    for im in ims:
        if radius or shadow: place(st, im, (W - width) // 2, y, r=radius, shadow=shadow)
        else: st.alpha_composite(im, ((W - width) // 2, y))
        y += im.height + gap
    st.convert('RGB').save(os.path.join(OUT, out + '.png'), optimize=True); print('wrote', out)

def has(*names): return all(os.path.exists(os.path.join(SRC, n)) for n in names)

def lean_menu(out):
    im = load('leanback-quick-menu.png')
    bg = im.getpixel((5, 5))
    m = im.crop((480, 40, 1440, 1040)); s = 1240 / m.height
    m = m.resize((round(m.width * s), 1240), Image.LANCZOS)
    st = Image.new('RGBA', (W, H), bg); st.alpha_composite(m, ((W - m.width) // 2, (H - m.height) // 2))
    st.convert('RGB').save(os.path.join(OUT, out + '.png'), optimize=True); print('wrote', out)

def browser(out, accent, name, top=68, height=1100):
    st = stage(accent); im = load(name); im = im.crop((0, top, im.width, im.height))
    s = height / im.height; im = im.resize((round(im.width * s), height), Image.LANCZOS)
    place(st, im, (W - im.width) // 2, (H - height) // 2, r=20, shadow=0.22)
    st.convert('RGB').save(os.path.join(OUT, out + '.png'), optimize=True); print('wrote', out)

if has('leanback-quick-menu.png'): lean_menu('leanback-2')
if has('dark-settings-lean.png'): page_card('leanback', '#5b5bff', 'dark-settings-lean.png', out='leanback-3')
if has('mixer-media-glow.png'): row('mediatabjump-2', '#f2552c', ['mixer-media-glow.png', 'mixer-dark.png'], 1200, gap=80)
if has('mixer-open.png', 'mixer-mic-options.png'): row('soundmixer-2', '#0e8fa3', ['mixer-open.png', 'mixer-mic-options.png'], 1200, gap=90)
if has('osd.png', 'osd-output.png', 'mic-pill.png'): column('soundmixer-3', '#0e8fa3', ['osd.png', 'osd-output.png', 'mic-pill.png'], 1100, gap=50)
if has('settings-az-screen.png'): page_card('autozoom', '#d98e04', 'settings-az-screen.png', out='autozoom-2')
if has('dark-settings-az.png'): page_card('autozoom', '#d98e04', 'dark-settings-az.png', out='autozoom-3')
if has('dark-settings-sm.png'): page_card('startupminimizer', '#16a37b', 'dark-settings-sm.png', out='startupminimizer-2')
if has('blocked-chrome.png'): browser('focusguard-2', '#7b4dff', 'blocked-chrome.png')
if has('notice.png', 'notice-dark.png'): column('focusguard-3', '#7b4dff', ['notice.png', 'notice-dark.png'], 1300, gap=70, radius=24, shadow=0.2)
if has('dark-settings-focus.png'): page_card('focusguard', '#7b4dff', 'dark-settings-focus.png', out='focusguard-4')
if has('tabs-light.png', 'tabs-dark.png'): column('windowtabs-2', '#6366f1', ['tabs-light.png', 'tabs-dark.png'], 1700, gap=90, radius=16, shadow=0.2)
if has('dark-settings-tabs.png'): page_card('windowtabs', '#6366f1', 'dark-settings-tabs.png', out='windowtabs-3')
if has('note.png'): column('gamemode-2', '#16a34a', ['note.png'], 1500, radius=60, shadow=0.25)
if has('dark-settings-game.png'): page_card('gamemode', '#16a34a', 'dark-settings-game.png', out='gamemode-3')
if has('tray-menu.png', 'tray-menu-dark.png'): row('privacy-2', '#3b6cf6', ['tray-menu.png', 'tray-menu-dark.png'], 1160, gap=90)
if has('settings-home.png'): page_card('privacy', '#3b6cf6', 'settings-home.png', out='privacy-3')
if has('updater.png', 'updater-dark.png'): row('privacy-4', '#3b6cf6', ['updater.png', 'updater-dark.png'], 1050, gap=80, radius=20, shadow=0.2)

print('Now run: python scripts/site-images.py (the website serves WebP copies of these)')
