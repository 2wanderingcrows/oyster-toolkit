"""The Oyster Toolkit icon set ("Tonal"), in one place.

Every tool's icon is a flat glyph on a 24-unit grid, drawn in three shades of the tool's own colour
(deep, mid, light), with no tile behind it. This script writes:

  - site/assets/icons/<id>.svg      one per tool, used on the website and in the README
  - site/assets/logo.svg            the oyster, the site's favicon and brand mark
  - the OysterGlyphs C# class, between the "<oyster-glyphs>" markers in every source file listed in
    CS_FILES, so the tray app, the setup app and tools that draw their own tray icon all share it

Change shapes or colours here, then run:  python scripts/icons.py
build.py fails if the C# copies or SVG files are out of date.
"""
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Roles: d deep, m mid, l light, a accent, w white, p the pearl (a circle in the accent colour, drawn shiny:
# a soft gradient lit from the upper left and a white glint).
# A part is a path ("M..Z", absolute M L H V C Z only), a circle ("O cx cy r"),
# or a round-capped line through points ("P x y x y ... width").
GLYPHS = {
    "oyster": {
        "name": "Oyster Toolkit",
        "hue": ["#86D9EA", "#1FA2C4", "#2459E0"], "accent": "#FFE2BD",
        "parts": [
            ("m", "M2.4 10.8C2.2 6.4 6 2.6 11.2 2.1C15 1.7 18.4 2.8 19.6 4.4C19.9 4.9 19.7 5.5 19.1 5.7L3.6 11.6C3 11.8 2.4 11.4 2.4 10.8Z"),
            ("p", "O 14.2 10.1 3.8"),
            ("d", "M2 13.2C2 12.7 2.4 12.4 2.9 12.4H21.1C21.6 12.4 22 12.7 22 13.2C21.4 18 17.2 21 12 21C6.8 21 2.6 18 2 13.2Z"),
        ],
        # Small renders fill the square edge to edge (as Edge's and Windows' own app icons do) and land these edges on whole pixels:
        # the pearl's sides and top, and the bowl's flat rim.
        "hints": {"x": [10.4, 18.0], "y": [6.3, 12.4]},
    },
    "leanback": {
        "name": "Leanback Mode",
        "hue": ["#A9C2FF", "#4F86FF", "#3B3FD8"],
        # A pad with curved grips, split mid / deep down the middle like Focus Guard and Defender; d-pad and four buttons.
        "parts": [
            ("m", "M7.4 5.2C9 5.2 10.2 5.8 12 5.8C13.8 5.8 15 5.2 16.6 5.2C19.4 5.2 21 6.8 21.8 9.8L23 15.6C23.5 18.2 22.2 19.6 20.6 19.6C19.4 19.6 18.6 19 17.8 17.8L16.6 16C16.2 15.4 15.6 15.2 14.8 15.2H9.2C8.4 15.2 7.8 15.4 7.4 16L6.2 17.8C5.4 19 4.6 19.6 3.4 19.6C1.8 19.6 0.5 18.2 1 15.6L2.2 9.8C3 6.8 4.6 5.2 7.4 5.2Z"),
            ("d", "M12 5.8C13.8 5.8 15 5.2 16.6 5.2C19.4 5.2 21 6.8 21.8 9.8L23 15.6C23.5 18.2 22.2 19.6 20.6 19.6C19.4 19.6 18.6 19 17.8 17.8L16.6 16C16.2 15.4 15.6 15.2 14.8 15.2H12Z"),
            ("l", "M6.05 8H7.95V9.55H9.5V11.45H7.95V13H6.05V11.45H4.5V9.55H6.05Z"),
            ("l", "O 17 8.55 1.05"), ("l", "O 15.05 10.5 1.05"), ("l", "O 18.95 10.5 1.05"), ("l", "O 17 12.45 1.05"),
        ],
    },
    "mediatabjump": {
        "name": "Media Tab Jump",
        "hue": ["#FFD0B8", "#FF7A59", "#E23B6E"],
        "parts": [
            ("d", "M3.4 7L4.5 4.2C4.7 3.7 5.2 3.4 5.7 3.4H11.3C11.8 3.4 12.3 3.7 12.5 4.2L13.6 7Z"),
            ("m", "M2 8.8C2 7.7 2.9 6.8 4 6.8H20C21.1 6.8 22 7.7 22 8.8V18.4C22 19.5 21.1 20.4 20 20.4H4C2.9 20.4 2 19.5 2 18.4Z"),
            ("l", "M10 10.3C10 9.6 10.7 9.2 11.3 9.6L15.9 12.6C16.4 12.9 16.4 13.7 15.9 14L11.3 17C10.7 17.4 10 17 10 16.3Z"),
        ],
    },
    "autozoom": {
        "name": "AutoZoom",
        "hue": ["#FFE7A3", "#FFB938", "#E8710C"],
        "parts": [
            ("d", "M15.2 13.4L21.6 19.8C22.4 20.6 22.4 21.8 21.6 22.6C20.8 23.4 19.6 23.4 18.8 22.6L12.4 16.2Z"),
            ("m", "O 9.8 9.8 8.2"),
            ("l", "O 9.8 9.8 5.6"),
            ("d", "M8.8 6.8H10.8V8.8H12.8V10.8H10.8V12.8H8.8V10.8H6.8V8.8H8.8Z"),
        ],
    },
    "startupminimizer": {
        "name": "Startup Minimizer",
        "hue": ["#A6F0D0", "#2FC98E", "#0C8C7C"],
        "parts": [
            ("m", "M2 5C2 3.9 2.9 3 4 3H20C21.1 3 22 3.9 22 5V14.6C22 15.7 21.1 16.6 20 16.6H4C2.9 16.6 2 15.7 2 14.6Z"),
            ("d", "M2 5C2 3.9 2.9 3 4 3H20C21.1 3 22 3.9 22 5V6.8H2Z"),
            ("l", "M8.4 9.4H15.6C16.3 9.4 16.7 10.2 16.2 10.7L12.6 14C12.3 14.3 11.7 14.3 11.4 14L7.8 10.7C7.3 10.2 7.7 9.4 8.4 9.4Z"),
            ("d", "M5.5 18.6H18.5C19.3 18.6 19.9 19.2 19.9 20C19.9 20.8 19.3 21.4 18.5 21.4H5.5C4.7 21.4 4.1 20.8 4.1 20C4.1 19.2 4.7 18.6 5.5 18.6Z"),
        ],
    },
    "focusguard": {
        "name": "Focus Guard",
        "hue": ["#B5F0FB", "#22C3E6", "#2B6FE0"],
        "parts": [
            ("d", "M12 1.8L4.2 4.8C3.6 5 3.2 5.6 3.2 6.2V11.2C3.2 16.2 6.8 20.2 12 22.4Z"),
            ("m", "M12 1.8L19.8 4.8C20.4 5 20.8 5.6 20.8 6.2V11.2C20.8 16.2 17.2 20.2 12 22.4Z"),
            ("l", "P 8.2 12.2 11 15 16 9.6 2.4"),
        ],
    },
    "soundmixer": {
        "name": "Sound Mixer",
        "hue": ["#B4F8CB", "#2BEA6A", "#12A150"],
        "parts": [],  # drawn by PaintMixer(), because the knob follows the volume
    },
    "windowtabs": {
        "name": "Window Tabs",
        "hue": ["#CDD2FF", "#7C8CFF", "#4747D6"],
        "parts": [
            ("l", "M12.4 7.6V5.4C12.4 4.6 13 4 13.8 4H19.6C20.4 4 21 4.6 21 5.4V7.6Z"),
            ("d", "M3 8.2V5.4C3 4.6 3.6 4 4.4 4H10.2C11 4 11.6 4.6 11.6 5.4V8.2Z"),
            ("m", "M3 8H21V18.6C21 19.7 20.1 20.6 19 20.6H5C3.9 20.6 3 19.7 3 18.6Z"),
            ("l", "M3 8H11.6V9.8H3Z"),
        ],
    },
    "gamemode": {
        "name": "Game Mode",
        "hue": ["#DDF59A", "#A3D93B", "#3E9B2A"],
        "parts": [
            ("d", "M14.2 1.6L4.1 13.2C3.7 13.7 4 14.4 4.7 14.4H10.9L13.2 10.2Z"),
            ("m", "M10.9 14.4L9.6 22.4L19.9 10.8C20.3 10.3 20 9.6 19.3 9.6H13.2L14.2 1.6L13.2 10.2Z"),
        ],
    },
}

def _rr(x, y, w, h, r):
    """A rounded rectangle as M H V C Z path data."""
    k = round(r * 0.4477, 3)
    f = lambda v: ("%.3f" % v).rstrip("0").rstrip(".")
    return (f"M{f(x+r)} {f(y)}H{f(x+w-r)}C{f(x+w-k)} {f(y)} {f(x+w)} {f(y+k)} {f(x+w)} {f(y+r)}V{f(y+h-r)}"
            f"C{f(x+w)} {f(y+h-k)} {f(x+w-k)} {f(y+h)} {f(x+w-r)} {f(y+h)}H{f(x+r)}C{f(x+k)} {f(y+h)} {f(x)} {f(y+h-k)} {f(x)} {f(y+h-r)}"
            f"V{f(y+r)}C{f(x)} {f(y+k)} {f(x+k)} {f(y)} {f(x+r)} {f(y)}Z")


# Icons for the tray app's own pages and quick toggles (not tools of their own).
GLYPHS.update({
    "alltools": {
        "name": "All tools",
        "hue": ["#86D9EA", "#1FA2C4", "#2459E0"],
        "parts": [("d", _rr(3, 3, 8, 8, 2.2)), ("m", _rr(13, 3, 8, 8, 2.2)), ("m", _rr(3, 13, 8, 8, 2.2)), ("l", _rr(13, 13, 8, 8, 2.2))],
    },
    "profiles": {
        "name": "Profiles",
        "hue": ["#D8C4FF", "#B07CFF", "#7342E0"],
        "parts": [
            ("d", "M3.2 15.6L12 20.4L20.8 15.6L17.6 13.8L12 16.9L6.4 13.8Z"),
            ("m", "M3.2 11.6L12 16.4L20.8 11.6L17.6 9.8L12 12.9L6.4 9.8Z"),
            ("l", "M12 3L20.8 7.8L12 12.6L3.2 7.8Z"),
        ],
    },
    "appearance": {
        "name": "Appearance",
        "hue": ["#FFD0EA", "#FF7AC6", "#D63A9A"],
        "parts": [
            ("m", "M12 2.5C6.5 2.5 2.5 6.6 2.5 11.8C2.5 17.3 6.8 21.5 12 21.5C13.4 21.5 14.2 20.6 14.2 19.5C14.2 18.2 13.1 17.8 13.1 16.6C13.1 15.6 13.9 14.9 15 14.9H16.8C19.6 14.9 21.5 12.9 21.5 10.3C21.5 5.8 17.3 2.5 12 2.5Z"),
            ("w", "O 7.4 11.2 1.6"), ("d", "O 10.2 6.9 1.6"), ("l", "O 15.2 7 1.6"),
        ],
    },
    "about": {
        "name": "Updates and about",
        "hue": ["#DCE1EA", "#98A2B5", "#5D6679"],
        "parts": [("m", "O 12 12 9.5"), ("w", "O 12 7.6 1.4"), ("w", _rr(10.8, 10.2, 2.4, 7.6, 1.2))],
    },
    "help": {
        "name": "Help",
        "hue": ["#C4E4FF", "#4BA3F2", "#1F66C9"],
        "parts": [
            ("m", "O 12 12 9.5"),
            ("w", "P 9.1 9.5 9.5 8.2 10.5 7.2 12 6.9 13.5 7.2 14.6 8.2 14.9 9.5 14.4 10.8 13.2 11.7 12.3 12.5 12 13.6 12 14.2 2.3"),
            ("w", "O 12 17.4 1.4"),
        ],
    },
    "mic": {
        "name": "Microphone",
        "hue": ["#FFC4CA", "#FF5E6C", "#C9264F"],
        "parts": [
            ("d", "M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z"),
            ("m", _rr(8.4, 2, 7.2, 12, 3.6)), ("l", _rr(10.2, 4.2, 1.8, 5, 0.9)),
        ],
    },
    # The microphone tile in the tray panel: green while the mic is on, red with a slash while it's muted.
    "micon": {
        "name": "Microphone on",
        "hue": ["#B6F2C4", "#34C759", "#1E8E3E"],
        "parts": [
            ("d", "M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z"),
            ("m", _rr(8.4, 2, 7.2, 12, 3.6)), ("l", _rr(10.2, 4.2, 1.8, 5, 0.9)),
        ],
    },
    "micoff": {
        "name": "Microphone muted",
        "hue": ["#FFC4CA", "#FF5E6C", "#C9264F"],
        "parts": [
            ("d", "M5 10.6H7C7 13.9 9.2 16.2 12 16.2C14.8 16.2 17 13.9 17 10.6H19C19 14.6 16.3 17.6 13 18.1V20H16C16.6 20 17 20.4 17 21C17 21.6 16.6 22 16 22H8C7.4 22 7 21.6 7 21C7 20.4 7.4 20 8 20H11V18.1C7.7 17.6 5 14.6 5 10.6Z"),
            ("m", _rr(8.4, 2, 7.2, 12, 3.6)), ("l", _rr(10.2, 4.2, 1.8, 5, 0.9)),
            ("w", "P 3.8 3.4 20.2 20.6 4.8"), ("d", "P 3.8 3.4 20.2 20.6 2.4"),
        ],
    },
    # The Leanback tile in the tray panel while the PC is in desktop mode (a monitor; magenta, so it is lit and reads differently from Leanback's blue).
    "desktop": {
        "name": "Desktop mode",
        "hue": ["#FFC4E4", "#F0489E", "#B0226B"],
        "parts": [
            ("m", _rr(2.5, 3.5, 19, 13.2, 2.4)), ("l", _rr(4.8, 5.8, 14.4, 8.6, 1.1)),
            ("d", _rr(10.4, 16.2, 3.2, 3.6, 0.6)), ("d", _rr(7, 19.2, 10, 2.2, 1.1)),
        ],
    },
    # Privacy and security: the page's icon, and the tray panel's Location, Camera and Defender switches
    # (lit in their own colour while allowed or protecting, red with a slash while off, like the microphone).
    "privacy": {
        "name": "Privacy and security",
        "hue": ["#BFE3FF", "#3A9BF0", "#1F5FC0"],
        "parts": [
            ("d", "M7.6 10.4V7.6C7.6 5.2 9.6 3.2 12 3.2C14.4 3.2 16.4 5.2 16.4 7.6V10.4H14.4V7.6C14.4 6.3 13.3 5.2 12 5.2C10.7 5.2 9.6 6.3 9.6 7.6V10.4Z"),
            ("m", _rr(4.4, 10, 15.2, 11.6, 2.6)), ("l", "O 12 14.9 1.7"), ("l", _rr(11.2, 15, 1.6, 3.6, 0.8)),
        ],
    },
    "location": {
        "name": "Location",
        "hue": ["#B8DCFF", "#3D8BFF", "#1D4FD1"],
        "parts": [
            ("m", "M12 2C8 2 4.8 5.1 4.8 9.1C4.8 14 12 22 12 22C12 22 19.2 14 19.2 9.1C19.2 5.1 16 2 12 2Z"),
            ("d", "M12 2C16 2 19.2 5.1 19.2 9.1C19.2 14 12 22 12 22Z"), ("w", "O 12 9.2 2.9"),
        ],
    },
    "locationoff": {
        "name": "Location off",
        "hue": ["#FFC4CA", "#FF5E6C", "#C9264F"],
        "parts": [
            ("m", "M12 2C8 2 4.8 5.1 4.8 9.1C4.8 14 12 22 12 22C12 22 19.2 14 19.2 9.1C19.2 5.1 16 2 12 2Z"),
            ("d", "M12 2C16 2 19.2 5.1 19.2 9.1C19.2 14 12 22 12 22Z"), ("w", "O 12 9.2 2.9"),
            ("w", "P 3.8 3.4 20.2 20.6 4.8"), ("d", "P 3.8 3.4 20.2 20.6 2.4"),
        ],
    },
    "camera": {
        "name": "Camera",
        "hue": ["#FFD9BD", "#FF8A4C", "#D4521C"],
        "parts": [
            ("d", "M8.2 6L9.3 4.2C9.6 3.7 10.1 3.4 10.7 3.4H13.3C13.9 3.4 14.4 3.7 14.7 4.2L15.8 6Z"),
            ("m", _rr(2, 5.4, 20, 15, 3)), ("d", "O 12 12.9 4.7"), ("l", "O 12 12.9 2.7"), ("l", "O 18.2 8.6 1"),
        ],
    },
    "cameraoff": {
        "name": "Camera off",
        "hue": ["#FFC4CA", "#FF5E6C", "#C9264F"],
        "parts": [
            ("d", "M8.2 6L9.3 4.2C9.6 3.7 10.1 3.4 10.7 3.4H13.3C13.9 3.4 14.4 3.7 14.7 4.2L15.8 6Z"),
            ("m", _rr(2, 5.4, 20, 15, 3)), ("d", "O 12 12.9 4.7"), ("l", "O 12 12.9 2.7"), ("l", "O 18.2 8.6 1"),
            ("w", "P 3.8 3.4 20.2 20.6 4.8"), ("d", "P 3.8 3.4 20.2 20.6 2.4"),
        ],
    },
    "defender": {
        "name": "Defender",
        "hue": ["#B9F0C9", "#2EBD62", "#147A3C"],
        "parts": [
            ("m", "M12 1.8L3.8 5V11.2C3.8 16.4 7.3 20.6 12 22.4C16.7 20.6 20.2 16.4 20.2 11.2V5Z"),
            ("d", "M12 1.8L20.2 5V11.2C20.2 16.4 16.7 20.6 12 22.4Z"),
            ("l", "M12 5.4L7 7.3V11.4C7 14.9 9.1 17.8 12 19.1Z"),
        ],
    },
    "defenderoff": {
        "name": "Defender off",
        "hue": ["#FFC4CA", "#FF5E6C", "#C9264F"],
        "parts": [
            ("m", "M12 1.8L3.8 5V11.2C3.8 16.4 7.3 20.6 12 22.4C16.7 20.6 20.2 16.4 20.2 11.2V5Z"),
            ("d", "M12 1.8L20.2 5V11.2C20.2 16.4 16.7 20.6 12 22.4Z"),
            ("l", "M12 5.4L7 7.3V11.4C7 14.9 9.1 17.8 12 19.1Z"),
            ("w", "P 3.8 3.4 20.2 20.6 4.8"), ("d", "P 3.8 3.4 20.2 20.6 2.4"),
        ],
    },
    "mouse": {
        "name": "Controller mouse",
        "hue": ["#CFD6FF", "#8B9BFF", "#4F5BD5"],
        "parts": [("m", _rr(5.5, 2, 13, 20, 6.5)), ("d", "M12 2C8.4 2 5.5 4.9 5.5 8.5V10H12Z"), ("l", _rr(11, 5.2, 2, 4.6, 1))],
    },
    "glow": {
        "name": "Hover glow",
        "hue": ["#FFD0EA", "#FF7AC6", "#D63A9A"],
        "parts": [
            ("m", "M12 2.5L13.9 8.6C14.2 9.5 14.5 9.8 15.4 10.1L21.5 12L15.4 13.9C14.5 14.2 14.2 14.5 13.9 15.4L12 21.5L10.1 15.4C9.8 14.5 9.5 14.2 8.6 13.9L2.5 12L8.6 10.1C9.5 9.8 9.8 9.5 10.1 8.6Z"),
            ("l", "O 12 12 2.4"), ("d", "O 19 5 1.6"),
        ],
    },
})

# Sound Mixer: a slider (white line, green knob) above a speaker (short white line, green speaker and
# sound waves), on the 24-unit grid. The knob slides along the top line with the volume.
MIXER = dict(
    x0=2.2, x1=21.8,        # left and right ends of both lines
    line=2.4,               # line thickness
    ty=6.6, by=16.6,        # centre heights of the slider and speaker rows
    knob=4.1, gap=0.9,      # knob radius, and the clear gap between knob and line
    sx=8.4,                 # left edge of the speaker (its line stops 1.4 short of it)
    box=(2.4, 3.6),         # speaker box width and height
    cone=(3.4, 8.4),        # cone width and height at its open end
    wave=2.2, waves=(3.4, 6.4),  # wave thickness; outer radius of each wave, from just inside the cone's mouth
    xhalf=2.0, xw=1.8,      # muted: half size and thickness of the x where the waves were
)
MIXER_STATIC_VOL = 0.6

CS_FILES = [
    "tools/toolkit/OysterToolkit.cs",
    "setup/Setup.cs",
    "tools/leanback/LeanbackMode.cs",
    "tools/soundmixer/SoundMixer.cs",
    "tools/gamemode/GameMode.cs",
    "updater/OysterUpdater.cs",
]
BEGIN = "// <oyster-glyphs> generated by scripts/icons.py; edit there, not here"
END = "// </oyster-glyphs>"


def colour(role, g):
    if role == "w":
        return "#FFFFFF"
    if role in "ap":
        return g.get("accent", g["hue"][0])
    return {"d": g["hue"][2], "m": g["hue"][1], "l": g["hue"][0]}[role]


def mix(a, b, f):
    a, b = [int(a[i:i + 2], 16) for i in (1, 3, 5)], [int(b[i:i + 2], 16) for i in (1, 3, 5)]
    return "#" + "".join("%02X" % int(a[i] + (b[i] - a[i]) * f) for i in range(3))


# The pearl's light: these numbers are mirrored in OysterGlyphs.Pearl (C#) and TonalIcons (WPF).
PEARL_LIGHT = (-0.38, -0.42, 1.6)      # gradient centre (x, y) and radius, in pearl radii from its centre
PEARL_GLINT = (-0.38, -0.38, 0.42, 0.3, -38)  # glint centre (x, y), solid radii (in pearl radii; it fades out to 1.12 times) and tilt


def pearl_tones(c):
    """Highlight, body and edge colours of a pearl in colour c."""
    return mix(c, "#FFFFFF", 0.75), c, mix(c, "#965A32", 0.75)


def r2(v):
    return ("%.2f" % v).rstrip("0").rstrip(".")


def svg_pearl(cx, cy, r, c):
    hi, mid, lo = pearl_tones(c)
    fx, fy, fr = PEARL_LIGHT
    gx, gy, rx, ry, tilt = PEARL_GLINT
    return (f'<defs><radialGradient id="pearl" gradientUnits="userSpaceOnUse" cx="{r2(cx + fx * r)}" cy="{r2(cy + fy * r)}" '
            f'r="{r2(fr * r)}"><stop offset="0" stop-color="{hi}"/><stop offset=".4" stop-color="{mid}"/>'
            f'<stop offset="1" stop-color="{lo}"/></radialGradient><radialGradient id="glint"><stop offset=".45" '
            'stop-color="#FFF"/><stop offset="1" stop-color="#FFF" stop-opacity="0"/></radialGradient></defs>'
            f'<circle cx="{r2(cx)}" cy="{r2(cy)}" r="{r2(r)}" fill="url(#pearl)"/>'
            f'<ellipse cx="{r2(cx + gx * r)}" cy="{r2(cy + gy * r)}" rx="{r2(rx * r * 1.12)}" ry="{r2(ry * r * 1.12)}" '
            f'transform="rotate({tilt} {r2(cx + gx * r)} {r2(cy + gy * r)})" fill="url(#glint)"/>')


def outline(data):
    """Points along a path (curves sampled), for its bounds."""
    import re
    pts, x, y, sx, sy = [], 0.0, 0.0, 0.0, 0.0
    for m in re.finditer(r"[MLHVCZ][^MLHVCZ]*", data):
        c = m.group()[0]
        n = [float(v) for v in re.findall(r"-?(?:\d+\.?\d*|\.\d+)", m.group()[1:])]
        if c in "ML":
            for i in range(0, len(n) - 1, 2):
                x, y = n[i], n[i + 1]
                pts.append((x, y))
            if c == "M":
                sx, sy = n[0], n[1]
        elif c == "H":
            for v in n:
                x = v
                pts.append((x, y))
        elif c == "V":
            for v in n:
                y = v
                pts.append((x, y))
        elif c == "C":
            for i in range(0, len(n) - 5, 6):
                p = [(x, y), (n[i], n[i + 1]), (n[i + 2], n[i + 3]), (n[i + 4], n[i + 5])]
                for k in range(1, 33):
                    t = k / 32
                    w = ((1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t * t, t ** 3)
                    pts.append((sum(w[j] * p[j][0] for j in range(4)), sum(w[j] * p[j][1] for j in range(4))))
                x, y = p[3]
        elif c == "Z":
            x, y = sx, sy
    return pts


def bounds(g):
    xs, ys = [], []
    for _, data in g["parts"]:
        if data.startswith("O "):
            cx, cy, r = map(float, data[2:].split())
            xs += [cx - r, cx + r]
            ys += [cy - r, cy + r]
        else:
            for x, y in outline(data):
                xs.append(x)
                ys.append(y)
    return min(xs), min(ys), max(xs), max(ys)


def svg_part(role, data, g):
    c = colour(role, g)
    if role == "p":
        x, y, r = map(float, data[2:].split())
        return svg_pearl(x, y, r, c)
    if data.startswith("O "):
        x, y, r = data[2:].split()
        return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{c}"/>'
    if data.startswith("P "):
        n = data[2:].split()
        w = n.pop()
        pts = " ".join(f"{n[i]},{n[i + 1]}" for i in range(0, len(n), 2))
        return (f'<polyline points="{pts}" fill="none" stroke="{c}" stroke-width="{w}" '
                'stroke-linecap="round" stroke-linejoin="round"/>')
    return f'<path d="{data}" fill="{c}"/>'


def mixer_geometry(vol):
    """Sound Mixer's shapes on the 24 grid, unsnapped: lines [(xa, xb, y)], knob (cx, cy, r), speaker polygon,
    waves [(cx, cy, centre radius)] and the muted x (cx, cy, half)."""
    M = MIXER
    vol = max(0.0, min(1.0, vol))
    r = M["knob"]
    kx = M["x0"] + r + vol * (M["x1"] - M["x0"] - 2 * r)
    ty, by, sx = M["ty"], M["by"], M["sx"]
    lines = [(M["x0"], kx - r - M["gap"], ty), (kx + r + M["gap"], M["x1"], ty), (M["x0"], sx - 1.4, by)]
    bw, bh = M["box"]
    cw, ch = M["cone"]
    spk = [(sx, by - bh / 2), (sx + bw, by - bh / 2), (sx + bw + cw, by - ch / 2),
           (sx + bw + cw, by + ch / 2), (sx + bw, by + bh / 2), (sx, by + bh / 2)]
    mouth = sx + bw + cw
    waves = [(mouth - 0.6, by, w - M["wave"] / 2) for w in M["waves"]]
    return lines, (kx, ty, r), spk, waves, (mouth + 3.2, by, M["xhalf"])


def svg_mixer(vol):
    import math
    lines, (kx, ky, kr), spk, waves, _ = mixer_geometry(vol)
    M = MIXER
    out = ""
    for xa, xb, y in lines:
        h = M["line"] / 2
        if xb - xa > 2 * h:
            out += (f'<line x1="{r2(xa + h)}" y1="{r2(y)}" x2="{r2(xb - h)}" y2="{r2(y)}" '
                    f'stroke-width="{M["line"]}" stroke-linecap="round"/>')
    out += f'<circle class="g" cx="{r2(kx)}" cy="{r2(ky)}" r="{kr}"/>'
    out += '<path class="g" d="M' + "L".join(f"{r2(x)} {r2(y)}" for x, y in spk) + 'Z"/>'
    for cx, cy, r in waves:
        a = math.radians(48)
        x, y = cx + r * math.cos(a), r * math.sin(a)
        out += (f'<path class="w" fill="none" stroke-width="{M["wave"]}" stroke-linecap="round" '
                f'd="M{r2(x)} {r2(cy - y)}A{r2(r)} {r2(r)} 0 0 1 {r2(x)} {r2(cy + y)}"/>')
    return out


def svg(gid):
    g = GLYPHS[gid]
    if gid == "soundmixer":
        d, m = g["hue"][2], g["hue"][1]
        body = svg_mixer(MIXER_STATIC_VOL)
        # Lines follow the page's text colour where the SVG is inlined; as a file they stay dark, with a light
        # variant for dark pages. The green is the deep shade on light pages and the bright one on dark pages.
        body = (f'<style>line{{stroke:#1B1B21}}.g{{fill:{d}}}.w{{stroke:{d}}}@media (prefers-color-scheme:dark)'
                f'{{line{{stroke:#FFFFFF}}.g{{fill:{m}}}.w{{stroke:{m}}}}}</style>') + body
    else:
        body = "".join(svg_part(r, d, g) for r, d in g["parts"])
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24">'
            f'<title>{g["name"]}</title>{body}</svg>\n')


def cs_str(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def hexint(h):
    return "0x" + h.lstrip("#").upper()


def cs_block():
    entries = []
    for gid, g in GLYPHS.items():
        parts = ", ".join(cs_str(r + "|" + d) for r, d in g["parts"])
        tones = ", ".join(hexint(h) for h in g["hue"] + [g.get("accent", g["hue"][0])])
        hint = ""
        if "hints" in g:
            fl = lambda vs: ", ".join(r2(v) + "f" for v in vs)
            h = g["hints"]
            hint = (f", new float[][] {{ new float[] {{ {fl(bounds(g))} }}, new float[] {{ {fl(h['x'])} }}, "
                    f"new float[] {{ {fl(h['y'])} }} }}")
        entries.append(f'            {{ {cs_str(gid)}, new object[] {{ new int[] {{ {tones} }}, new string[] {{ {parts} }}{hint} }} }},')
    table = "\n".join(entries)
    M = MIXER
    mixer = ", ".join(f"{v}f" for v in [M["x0"], M["x1"], M["line"], M["ty"], M["by"], M["knob"], M["gap"], M["sx"],
                                          *M["box"], *M["cone"], M["wave"], *M["waves"], M["xhalf"], M["xw"]])
    static_vol = MIXER_STATIC_VOL
    return f"""{BEGIN}
// The Oyster Toolkit icon set ("Tonal"): flat glyphs on a 24-unit grid, each tool in three shades of its own
// colour (deep, mid, light) with no tile behind it. The same shapes are in site/assets/icons/*.svg.
static class OysterGlyphs
{{
    // id -> {{ int[] tones (light, mid, deep, accent as 0xRRGGBB), string[] parts ("role|data"), and optionally
    // float[][] hints {{ bounds x0 y0 x1 y1, x edges, y edges }} for crisp small renders (see Map) }}
    static readonly System.Collections.Generic.Dictionary<string, object[]> Table = new System.Collections.Generic.Dictionary<string, object[]>
    {{
{table}
    }};

    public static bool Has(string id) {{ return Table.ContainsKey(id); }}

    // The parts of a glyph, each "role|data": role d deep, m mid, l light, a accent, w white, p pearl; data is
    // absolute M L H V C Z path data, "O cx cy r" for a circle or "P x y x y ... width" for a round line.
    public static string[] PartsOf(string id) {{ return (string[])Table[id][1]; }}

    public static System.Drawing.Color Rgb(int v) {{ return System.Drawing.Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }}

    // Light, mid, deep and accent for a tool.
    public static System.Drawing.Color[] Tones(string id)
    {{
        var t = (int[])Table[id][0];
        return new[] {{ Rgb(t[0]), Rgb(t[1]), Rgb(t[2]), Rgb(t[3]) }};
    }}

    // Light, mid and deep shades of any colour (a Game Mode mode's colour, or grey for "off").
    public static System.Drawing.Color[] Tones(System.Drawing.Color c)
    {{
        return new[] {{ Mix(c, System.Drawing.Color.White, 0.55f), c, Mix(c, System.Drawing.Color.Black, 0.3f), Mix(c, System.Drawing.Color.White, 0.8f) }};
    }}

    static System.Drawing.Color Mix(System.Drawing.Color a, System.Drawing.Color b, float f)
    {{
        return System.Drawing.Color.FromArgb(255, (int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
    }}

    // A tool's icon as a square bitmap. tones: null for the tool's own colours. It's drawn 8 times larger
    // (4 or 2 times for big sizes) and averaged down, so each edge pixel gets exactly the share of colour it
    // covers; a glyph with hints is also fitted to the square and has its key edges on whole pixels.
    public static System.Drawing.Bitmap Draw(string id, int size, System.Drawing.Color[] tones, bool darkTaskbar)
    {{
        int k = size <= 64 ? 8 : size <= 128 ? 4 : 2;
        using (var big = new System.Drawing.Bitmap(size * k, size * k, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {{
            using (var g = System.Drawing.Graphics.FromImage(big))
            {{
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(System.Drawing.Color.Transparent);
                g.ScaleTransform(k, k);
                if (id == "soundmixer") PaintMixer(g, size / 24f, {static_vol}f, false, darkTaskbar);
                else Paint(g, id, Map.For(id, size), tones ?? Tones(id));
            }}
            return Shrink(big, k);
        }}
    }}

    // Averages each k x k block of a premultiplied bitmap into one pixel.
    static System.Drawing.Bitmap Shrink(System.Drawing.Bitmap big, int k)
    {{
        int n = big.Width / k, kk = k * k;
        var bd = big.LockBits(new System.Drawing.Rectangle(0, 0, big.Width, big.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        int stride = bd.Stride;
        var src = new byte[stride * big.Height];
        System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, src, 0, src.Length);
        big.UnlockBits(bd);
        var small = new System.Drawing.Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var sd = small.LockBits(new System.Drawing.Rectangle(0, 0, n, n), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var dst = new byte[sd.Stride * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {{
                int b = 0, gr = 0, r = 0, a = 0;
                for (int j = 0; j < k; j++)
                {{
                    int p = (y * k + j) * stride + x * k * 4;
                    for (int i = 0; i < k; i++, p += 4) {{ b += src[p]; gr += src[p + 1]; r += src[p + 2]; a += src[p + 3]; }}
                }}
                if (a == 0) continue;
                int o = y * sd.Stride + x * 4;
                dst[o] = (byte)System.Math.Min(255, (b * 255 + a / 2) / a);
                dst[o + 1] = (byte)System.Math.Min(255, (gr * 255 + a / 2) / a);
                dst[o + 2] = (byte)System.Math.Min(255, (r * 255 + a / 2) / a);
                dst[o + 3] = (byte)((a + kk / 2) / kk);
            }}
        System.Runtime.InteropServices.Marshal.Copy(dst, 0, sd.Scan0, dst.Length);
        small.UnlockBits(sd);
        return small;
    }}

    // From the 24-unit grid to pixels: a plain scale, or for a glyph with hints, fitted to the square (a margin of
    // 1 px for every 64) and centred, with its key edges moved onto whole pixels and the rest stretched to suit.
    public class Map
    {{
        float s, ox, oy;
        float[] xu, xp, yu, yp;
        public Map(float scale) {{ s = scale; }}
        public float Scale {{ get {{ return s; }} }}

        public static Map For(string id, int size)
        {{
            var o = Table[id];
            if (o.Length < 3) return new Map(size / 24f);
            var h = (float[][])o[2];
            float[] b = h[0];
            int pad = size / 64;
            var m = new Map((size - 2 * pad) / (b[2] - b[0]));
            m.ox = pad - b[0] * m.s;
            m.oy = (float)System.Math.Round((size - (b[3] - b[1]) * m.s) / 2) - b[1] * m.s;
            Snap(m.ox, m.s, b[0], b[2], h[1], out m.xu, out m.xp);
            Snap(m.oy, m.s, b[1], b[3], h[2], out m.yu, out m.yp);
            return m;
        }}

        static void Snap(float off, float s, float lo, float hi, float[] keys, out float[] u, out float[] p)
        {{
            var all = new System.Collections.Generic.SortedSet<float>(keys);
            all.Add(lo); all.Add(hi);
            u = new float[all.Count]; p = new float[all.Count];
            int i = 0;
            float last = float.MinValue;
            foreach (float v in all)
            {{
                float px = (float)System.Math.Round(v * s + off);
                if (px < last) px = last;
                u[i] = v; p[i] = px; last = px; i++;
            }}
        }}

        public float X(float v) {{ return xu == null ? v * s + ox : Through(xu, xp, v); }}
        public float Y(float v) {{ return yu == null ? v * s + oy : Through(yu, yp, v); }}

        static float Through(float[] u, float[] p, float v)
        {{
            int i = 0;
            while (i < u.Length - 2 && v > u[i + 1]) i++;
            return p[i] + (v - u[i]) * (p[i + 1] - p[i]) / (u[i + 1] - u[i]);
        }}
    }}

    public static void Paint(System.Drawing.Graphics g, string id, float s, System.Drawing.Color[] tones)
    {{
        Paint(g, id, new Map(s), tones);
    }}

    public static void Paint(System.Drawing.Graphics g, string id, Map m, System.Drawing.Color[] tones)
    {{
        foreach (string part in (string[])Table[id][1])
        {{
            char role = part[0];
            string data = part.Substring(2);
            var c = role == 'w' ? System.Drawing.Color.White : role == 'a' || role == 'p' ? tones[3] : role == 'l' ? tones[0] : role == 'm' ? tones[1] : tones[2];
            var n = Numbers(data);
            if (data[0] == 'O')
            {{
                float l = m.X(n[0] - n[2]), r = m.X(n[0] + n[2]), t = m.Y(n[1] - n[2]), b = m.Y(n[1] + n[2]);
                if (role == 'p') Pearl(g, (l + r) / 2, (t + b) / 2, (r - l + b - t) / 4, c);
                else using (var br = new System.Drawing.SolidBrush(c)) g.FillEllipse(br, l, t, r - l, b - t);
            }}
            else if (data[0] == 'P')
                using (var pen = new System.Drawing.Pen(c, n[n.Count - 1] * m.Scale))
                {{
                    pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    var pts = new System.Drawing.PointF[(n.Count - 1) / 2];
                    for (int i = 0; i < pts.Length; i++) pts[i] = new System.Drawing.PointF(m.X(n[2 * i]), m.Y(n[2 * i + 1]));
                    g.DrawLines(pen, pts);
                }}
            else
                using (var path = Path(data, m))
                using (var br = new System.Drawing.SolidBrush(c)) g.FillPath(br, path);
        }}
    }}

    // Highlight, body and edge colours of a pearl in colour c.
    public static System.Drawing.Color[] PearlTones(System.Drawing.Color c)
    {{
        return new[] {{ Mix(c, System.Drawing.Color.White, 0.75f), c, Mix(c, System.Drawing.Color.FromArgb(0x96, 0x5A, 0x32), 0.75f) }};
    }}

    // The pearl, lit from the upper left: a soft gradient from a pale centre to a warmer edge, and a white glint.
    // When the pearl is only a few pixels across the glint is a clean bright block of about 2 x 2 whole pixels.
    static void Pearl(System.Drawing.Graphics g, float cx, float cy, float r, System.Drawing.Color c)
    {{
        var t = PearlTones(c);
        float fx = cx + {PEARL_LIGHT[0]}f * r, fy = cy + {PEARL_LIGHT[1]}f * r, fr = {PEARL_LIGHT[2]}f * r;
        var state = g.Save();
        using (var disc = new System.Drawing.Drawing2D.GraphicsPath())
        {{
            disc.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
            using (var light = new System.Drawing.Drawing2D.GraphicsPath())
            {{
                light.AddEllipse(fx - fr, fy - fr, 2 * fr, 2 * fr);
                using (var br = new System.Drawing.Drawing2D.PathGradientBrush(light))
                {{
                    br.CenterPoint = new System.Drawing.PointF(fx, fy);
                    var blend = new System.Drawing.Drawing2D.ColorBlend(3);
                    blend.Colors = new[] {{ t[2], t[1], t[0] }};
                    blend.Positions = new[] {{ 0f, 0.6f, 1f }};
                    br.InterpolationColors = blend;
                    g.FillPath(br, disc);
                }}
            }}
            g.SetClip(disc, System.Drawing.Drawing2D.CombineMode.Intersect);
        }}
        float gx = cx + {PEARL_GLINT[0]}f * r, gy = cy + {PEARL_GLINT[1]}f * r, rx = {PEARL_GLINT[2]}f * r, ry = {PEARL_GLINT[3]}f * r;
        if (r < 5) {{ gx = (float)System.Math.Round(gx); gy = (float)System.Math.Round(gy); rx = System.Math.Max(rx, 1f); ry = System.Math.Max(ry, 0.75f); }}
        g.TranslateTransform(gx, gy);
        g.RotateTransform({PEARL_GLINT[4]}f);
        using (var glint = new System.Drawing.Drawing2D.GraphicsPath())
        {{
            glint.AddEllipse(-rx * 1.12f, -ry * 1.12f, rx * 2.24f, ry * 2.24f);
            using (var br = new System.Drawing.Drawing2D.PathGradientBrush(glint))
            {{
                br.CenterPoint = new System.Drawing.PointF(0, 0);
                br.CenterColor = System.Drawing.Color.White;
                br.SurroundColors = new[] {{ System.Drawing.Color.FromArgb(0, 255, 255, 255) }};
                var fade = new System.Drawing.Drawing2D.Blend(3);
                fade.Factors = new[] {{ 0f, 1f, 1f }};
                fade.Positions = new[] {{ 0f, 0.55f, 1f }};
                br.Blend = fade;
                g.FillPath(br, glint);
            }}
        }}
        g.Restore(state);
    }}

    // Sound Mixer's shape on the 24 grid (from MIXER in scripts/icons.py): x0, x1, line, slider y, speaker y,
    // knob radius, knob gap, speaker x, box w, box h, cone w, cone h, wave width, wave radii (2), muted x half, x width.
    public static readonly float[] MixerShape = {{ {mixer} }};

    // Sound Mixer: a slider above a speaker. The lines are in the taskbar's ink (white on a dark taskbar); the
    // knob, speaker and sound waves are green. The knob slides along the top line with the volume, with a clear
    // gap either side so it stands out. Muted, it turns grey and a round red badge with a white x sits over the
    // speaker, so it reads as off at a glance even at 16 px (a green x where the waves were was too easy to miss).
    // Lines land on whole pixels, so they stay sharp at every scale.
    public static void PaintMixer(System.Drawing.Graphics g, float s, float vol, bool muted, bool darkTaskbar)
    {{
        var t = Tones("soundmixer");
        var ink = darkTaskbar ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(0x1B, 0x1B, 0x21);
        var green = darkTaskbar ? t[1] : t[2];
        if (muted) green = darkTaskbar ? System.Drawing.Color.FromArgb(0x9A, 0x9A, 0x9A) : System.Drawing.Color.FromArgb(0x80, 0x80, 0x86);
        var m = MixerShape;
        float x0 = m[0], x1 = m[1], kr = m[5], gap = m[6], sx = m[7];
        vol = System.Math.Max(0, System.Math.Min(1, vol));
        float kx = x0 + kr + vol * (x1 - x0 - 2 * kr);
        float lw = Whole(m[2] * s);
        float ty = SnapLine(m[3] * s, lw), by = SnapLine(m[4] * s, lw);
        float bw = m[8], bh = m[9], cw = m[10], ch = m[11];
        float mouth = sx + bw + cw;
        using (var line = new System.Drawing.Pen(ink, lw))
        using (var fill = new System.Drawing.SolidBrush(green))
        {{
            line.StartCap = line.EndCap = System.Drawing.Drawing2D.LineCap.Round;
            System.Action<float, float, float> bar = (xa, xb, y) =>
            {{
                float a = xa * s + lw / 2, b = xb * s - lw / 2;
                if (b > a) g.DrawLine(line, a, y, b, y);
            }};
            bar(x0, kx - kr - gap, ty);
            bar(kx + kr + gap, x1, ty);
            bar(x0, sx - 1.4f, by);
            g.FillEllipse(fill, (kx - kr) * s, ty - kr * s, 2 * kr * s, 2 * kr * s);
            float c = by / s;
            g.FillPolygon(fill, new[] {{
                new System.Drawing.PointF(sx * s, (c - bh / 2) * s), new System.Drawing.PointF((sx + bw) * s, (c - bh / 2) * s),
                new System.Drawing.PointF(mouth * s, (c - ch / 2) * s), new System.Drawing.PointF(mouth * s, (c + ch / 2) * s),
                new System.Drawing.PointF((sx + bw) * s, (c + bh / 2) * s), new System.Drawing.PointF(sx * s, (c + bh / 2) * s) }});
            if (muted)
            {{
                // The badge, with a clear ring cut around it so it stands apart from the grey shape below.
                var red = darkTaskbar ? System.Drawing.Color.FromArgb(0xFF, 0x4D, 0x4F) : System.Drawing.Color.FromArgb(0xD1, 0x34, 0x38);
                float bc = 17f * s, br = 6.6f * s, cut = 1.4f * s;
                var mode = g.CompositingMode;
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                using (var clear = new System.Drawing.SolidBrush(System.Drawing.Color.Transparent))
                    g.FillEllipse(clear, bc - br - cut, bc - br - cut, 2 * (br + cut), 2 * (br + cut));
                g.CompositingMode = mode;
                using (var dot = new System.Drawing.SolidBrush(red)) g.FillEllipse(dot, bc - br, bc - br, 2 * br, 2 * br);
                using (var cross = new System.Drawing.Pen(System.Drawing.Color.White, System.Math.Max(1f, 2.0f * s)))
                {{
                    cross.StartCap = cross.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    float h = 2.5f * s;
                    g.DrawLine(cross, bc - h, bc - h, bc + h, bc + h);
                    g.DrawLine(cross, bc + h, bc - h, bc - h, bc + h);
                }}
            }}
            else
                using (var wave = new System.Drawing.Pen(green, Whole(m[12] * s)))
                {{
                    wave.StartCap = wave.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    float wx = (mouth - 0.6f) * s;
                    for (int i = 13; i <= 14; i++)
                    {{
                        float r = m[i] * s - wave.Width / 2;
                        g.DrawArc(wave, wx - r, by - r, 2 * r, 2 * r, -48, 96);
                    }}
                }}
        }}
    }}

    // A pen width in whole pixels (at least one).
    static float Whole(float w) {{ return (float)System.Math.Max(1, System.Math.Round(w)); }}

    // Moves a line's centre so a line w pixels wide covers whole pixels: on a pixel centre for odd widths,
    // on a pixel edge for even ones.
    static float SnapLine(float c, float w)
    {{
        float edge = (float)System.Math.Round(c - w / 2);
        return edge + w / 2;
    }}

    // Sound Mixer's tray icon at a real pixel size, drawn large and averaged down like the other glyphs.
    public static System.Drawing.Bitmap DrawMixer(int size, float vol, bool muted, bool darkTaskbar)
    {{
        int k = size <= 64 ? 8 : size <= 128 ? 4 : 2;
        using (var big = new System.Drawing.Bitmap(size * k, size * k, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {{
            using (var g = System.Drawing.Graphics.FromImage(big))
            {{
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(System.Drawing.Color.Transparent);
                g.ScaleTransform(k, k);
                PaintMixer(g, size / 24f, vol, muted, darkTaskbar);
            }}
            return Shrink(big, k);
        }}
    }}

    static System.Collections.Generic.List<float> Numbers(string data)
    {{
        var list = new System.Collections.Generic.List<float>();
        foreach (var m in System.Text.RegularExpressions.Regex.Matches(data, @"-?(\\d+\\.?\\d*|\\.\\d+)"))
            list.Add(float.Parse(((System.Text.RegularExpressions.Match)m).Value, System.Globalization.CultureInfo.InvariantCulture));
        return list;
    }}

    // Absolute M L H V C Z path data, through a Map.
    static System.Drawing.Drawing2D.GraphicsPath Path(string data, Map t)
    {{
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        float x = 0, y = 0, sx = 0, sy = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(data, @"[MLHVCZ][^MLHVCZ]*"))
        {{
            char cmd = m.Value[0];
            var n = Numbers(m.Value.Substring(1));
            switch (cmd)
            {{
                case 'M': p.StartFigure(); x = sx = n[0]; y = sy = n[1]; for (int i = 2; i + 1 < n.Count; i += 2) {{ p.AddLine(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1])); x = n[i]; y = n[i + 1]; }} break;
                case 'L': for (int i = 0; i + 1 < n.Count; i += 2) {{ p.AddLine(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1])); x = n[i]; y = n[i + 1]; }} break;
                case 'H': foreach (float v in n) {{ p.AddLine(t.X(x), t.Y(y), t.X(v), t.Y(y)); x = v; }} break;
                case 'V': foreach (float v in n) {{ p.AddLine(t.X(x), t.Y(y), t.X(x), t.Y(v)); y = v; }} break;
                case 'C':
                    for (int i = 0; i + 5 < n.Count; i += 6)
                    {{
                        p.AddBezier(t.X(x), t.Y(y), t.X(n[i]), t.Y(n[i + 1]), t.X(n[i + 2]), t.Y(n[i + 3]), t.X(n[i + 4]), t.Y(n[i + 5]));
                        x = n[i + 4]; y = n[i + 5];
                    }}
                    break;
                case 'Z': p.CloseFigure(); x = sx; y = sy; break;
            }}
        }}
        return p;
    }}

    // A .ico holding a PNG image for every size Windows asks for, at every display scale up to 300%, each drawn for
    // its own size so Windows never has to stretch one.
    public static void WriteIco(string file, System.Func<int, System.Drawing.Bitmap> draw)
    {{
        int[] sizes = {{ 16, 20, 24, 28, 30, 32, 36, 40, 42, 48, 56, 60, 64, 72, 80, 96, 128, 256 }};
        var images = new System.Collections.Generic.List<byte[]>();
        foreach (int size in sizes)
            using (var bmp = draw(size))
            using (var ms = new System.IO.MemoryStream())
            {{
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                images.Add(ms.ToArray());
            }}
        using (var f = System.IO.File.Create(file))
        using (var w = new System.IO.BinaryWriter(f))
        {{
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {{
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }}
            foreach (var img in images) w.Write(img);
        }}
    }}
}}
{END}
"""


def outputs():
    files = {}
    for gid in GLYPHS:
        files[ROOT / "site" / "assets" / "icons" / f"{gid}.svg"] = svg(gid)
    files[ROOT / "site" / "assets" / "logo.svg"] = svg("oyster")
    block = cs_block()
    for rel in CS_FILES:
        path = ROOT / rel
        text = path.read_text(encoding="utf-8")
        if BEGIN in text:
            a = text.index(BEGIN)
            b = text.index(END, a) + len(END) + 1
            text = text[:a] + block + text[b:]
        else:
            text = text.rstrip("\n") + "\n\n" + block
        files[path] = text
    return files


def check():
    """Names of files that don't match what this script would write."""
    stale = []
    for path, text in outputs().items():
        if not path.exists() or path.read_text(encoding="utf-8") != text:
            stale.append(str(path.relative_to(ROOT)))
    return stale


def main():
    if "--check" in sys.argv:
        stale = check()
        for s in stale:
            print("out of date:", s)
        return 1 if stale else 0
    for path, text in outputs().items():
        path.parent.mkdir(parents=True, exist_ok=True)
        if not path.exists() or path.read_text(encoding="utf-8") != text:
            # C# sources keep Windows line endings (see .gitattributes).
            path.write_text(text, encoding="utf-8", newline="\r\n" if path.suffix == ".cs" else "\n")
            print("wrote", path.relative_to(ROOT))
    return 0


if __name__ == "__main__":
    sys.exit(main())
