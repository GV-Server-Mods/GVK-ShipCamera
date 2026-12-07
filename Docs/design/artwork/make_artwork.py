"""Build GVK-ShipCamera's GitHub artwork: dark and light banners, an icon and a social preview.

Run: python Docs/design/artwork/make_artwork.py   (writes SVGs next to this script, renders PNGs with headless Chrome)
Layout, colors and rendering follow the GV Server Mods agent-skill artwork family; this copy only adds the
ship camera motif. Needs Google Chrome (CHROME below) and Pillow.
"""
import os
import subprocess
import tempfile
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parent
CHROME = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
FONT = "'Segoe UI Variable Display','Segoe UI',Inter,'Helvetica Neue',Arial,sans-serif"

NAME = "SE Rover Camera"
KICKER = "PULSAR PLUGIN"
TAGLINE = "Third-person ship camera that looks up past your hull, not into it."
SOCIAL = ("Third-person ship camera that looks", "up past your hull, not into it.")

THEMES = {
    "dark": dict(bg0="#0d1117", bg1="#141b31", frame="#262c36", dot="#ffffff", dot_op=0.05,
                 name="#f0f6fc", tag="#9da7b3", card="#161b22", cardback="#11161d",
                 cardstroke="#30363d", ink="#c9d1d9", ink2="#8b949e", shadow=0.28, glow=0.16),
    "light": dict(bg0="#ffffff", bg1="#eef3fb", frame="#d0d7de", dot="#1f2328", dot_op=0.06,
                  name="#1f2328", tag="#59636e", card="#ffffff", cardback="#f6f8fa",
                  cardstroke="#d0d7de", ink="#424a53", ink2="#8c959f", shadow=0.18, glow=0.12),
}

# bright: kicker and motif accent on dark; deep: the same on light.
COLORS = dict(bright="#f0883e", deep="#bc4c00", badge=("#f0883e", "#953800"))
SAND, SAND_DARK, GLASS = "#d9a441", "#b37a22", "#a5d6ff"


def esc(s):
    return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


# ---------------------------------------------------------------- motif
# Draws around (0,0) inside roughly x -125..125, y -100..90. a = accent, k = line weight (2 for icons).
# A rover on Kharak sand; the camera has dropped behind it along its orbit (dashed arc) around the
# pivot on the roof, and its view cone looks up past the roof at an aircraft in target brackets.

CAM = (-122, 0)        # camera position: a little above the rover, so it plainly looks over it and up
PIVOT = (-30, -6)      # orbit pivot at the top of the rover (turrets included)
AIRCRAFT = (70, -54)


def ground(t, k, icon):
    dunes = (f'<path d="M-170 74 Q -130 62 -84 64 T -36 67 T 58 64 T 130 60 T 170 62 V 160 H -170 Z" fill="{SAND}" opacity="0.22"/>'
             f'<path d="M-170 74 Q -130 62 -84 64 T -36 67 T 58 64 T 130 60 T 170 62" fill="none" stroke="{SAND}" '
             f'stroke-width="{2.5 * k}" stroke-linecap="round" opacity="0.75"/>')
    ripples = "" if icon else (
        f'<g fill="none" stroke="{SAND_DARK}" stroke-width="2" stroke-linecap="round" opacity="0.6">'
        f'<path d="M20 80 q 8 -5 16 0 t 16 0"/><path d="M74 76 q 8 -5 16 0 t 16 0"/>'
        f'<path d="M-118 84 q 8 -5 16 0 t 16 0"/></g>')
    return dunes + ripples


def rover(t, a):
    """Side view after the owner's tracked crawler (reference-crawler.png): long gray and yellow hull, tall
    yellow centre section, hazard stripes on the front deck, yellow nose, two tracked bogies, two turrets."""
    gray, gdark, yellow, ydark = "#a9b0b7", "#7d858d", "#f2c12e", "#c99a12"
    tread, tread_in, wheel, hub = "#6e7681", "#2b3138", "#c8b48a", "#8b7a55"
    white, orange = "#f0f3f6", "#f4a77c"
    out = []
    for bx in (-72, 4):  # tracked bogies: skirt, track loop, three road wheels
        out += [f'<polygon points="{bx - 22},38 {bx + 22},38 {bx + 26},46 {bx - 26},46" fill="{yellow}"/>',
                f'<rect x="{bx - 27}" y="45" width="54" height="20" rx="10" fill="{tread_in}" stroke="{tread}" stroke-width="3"/>']
        out += [f'<circle cx="{bx + dx}" cy="55" r="7.5" fill="{wheel}"/><circle cx="{bx + dx}" cy="55" r="2.8" fill="{hub}"/>'
                for dx in (-16, 0, 16)]
    out += [
        # hull: rear wedge, long gray body, front nose wedge
        _poly([(-104, 26), (-96, 16), (28, 16), (40, 28), (32, 38), (-98, 38)], gray),
        _poly([(-98, 31), (32, 31), (32, 38), (-98, 38)], gdark),
        _poly([(-94, 19), (-66, 19), (-66, 30), (-94, 30)], gdark),
        _poly([(24, 16), (28, 16), (40, 28), (32, 38), (20, 38)], yellow),
        _poly([(30, 33), (36, 33), (32, 38), (26, 38)], ydark),
        # tall yellow centre section
        _poly([(-52, 8), (-20, 8), (-20, 38), (-52, 38)], yellow),
        _poly([(-52, 30), (-20, 30), (-20, 38), (-52, 38)], ydark),
        _poly([(-44, 12), (-28, 12), (-28, 20), (-44, 20)], gdark),
    ]
    for i, x0 in enumerate(range(-20, 24, 6)):  # hazard stripes along the front deck
        out.append(_poly([(x0, 16), (x0 + 6, 16), (x0 + 6, 21), (x0, 21)], yellow if i % 2 == 0 else gdark))
    out += [
        # turrets with long barrels, a sensor dome and the antenna mast
        f'<line x1="-46" y1="8" x2="-46" y2="-12" stroke="{gdark}" stroke-width="1.6"/>',
        f'<circle cx="-46" cy="-12" r="1.6" fill="{yellow}"/>',
        f'<rect x="-28" y="4.2" width="30" height="2.8" rx="1.4" fill="{gdark}"/>',
        _poly([(-40, 8), (-38, 1), (-26, 1), (-24, 8)], orange),
        _poly([(-34, 1), (-29, 1), (-29, 8), (-34, 8)], white),
        f'<rect x="8" y="10.6" width="30" height="2.8" rx="1.4" fill="{gdark}"/>',
        _poly([(-6, 16), (-4, 9), (8, 9), (10, 16)], orange),
        _poly([(0, 9), (5, 9), (5, 16), (0, 16)], white),
        f'<circle cx="-84" cy="15" r="4" fill="{white}"/>',
    ]
    return "<g>" + "".join(out) + "</g>"


def _poly(pts, fill):
    return f'<polygon points="{" ".join(f"{x},{y}" for x, y in pts)}" fill="{fill}"/>'


def camera_and_view(t, a, k, icon):
    import math
    cx, cy = CAM
    ax, ay = AIRCRAFT
    aim = math.degrees(math.atan2(ay - cy, ax - cx))
    tip = 24 * (1.25 if icon else 1)
    lens = (cx + tip * math.cos(math.radians(aim)), cy + tip * math.sin(math.radians(aim)))
    reach, half = (200, 17)

    def ray(deg):
        r = math.radians(aim + deg)
        return lens[0] + reach * math.cos(r), lens[1] + reach * math.sin(r)

    (x1, y1), (x2, y2) = ray(-half), ray(half)
    cone = (f'<polygon points="{lens[0]:.1f},{lens[1]:.1f} {x1:.1f},{y1:.1f} {x2:.1f},{y2:.1f}" fill="{a}" opacity="0.10"/>'
            f'<g stroke="{a}" stroke-width="{2.2 * k}" stroke-linecap="round" stroke-dasharray="{5 * k} {6 * k}" opacity="0.75">'
            f'<line x1="{lens[0]:.1f}" y1="{lens[1]:.1f}" x2="{x1:.1f}" y2="{y1:.1f}"/>'
            f'<line x1="{lens[0]:.1f}" y1="{lens[1]:.1f}" x2="{x2:.1f}" y2="{y2:.1f}"/></g>')

    px, py = PIVOT
    r = math.hypot(cx - px, cy - py)
    start = math.radians(218)
    sx, sy = px + r * math.cos(start), py + r * math.sin(start)
    orbit = "" if icon else (
        f'<path d="M{sx:.1f} {sy:.1f} A{r:.1f} {r:.1f} 0 0 0 {cx:.1f} {cy:.1f}" fill="none" stroke="{a}" '
        f'stroke-width="2.2" stroke-dasharray="2 7" stroke-linecap="round" opacity="0.8"/>'
        f'<circle cx="{px}" cy="{py}" r="8" fill="none" stroke="{a}" stroke-width="2" opacity="0.45"/>')
    pivot = f'<circle cx="{px}" cy="{py}" r="{2 + 2 * k}" fill="{a}"/>'

    # Side view of a video camera: body, top handle, lens barrel and hood in the accent color.
    body = (f'<g transform="translate({cx} {cy}) rotate({aim:.1f}) scale({1.25 if icon else 1})">'
            f'<rect x="-16" y="-17" width="18" height="5" rx="2.5" fill="{t["ink2"]}"/>'
            f'<rect x="-22" y="-12" width="30" height="22" rx="5" fill="{t["ink"]}"/>'
            f'<rect x="7" y="-7" width="9" height="12" rx="2" fill="{t["ink2"]}"/>'
            f'<path d="M15 -7 L24 -11 V9 L15 5 Z" fill="{a}"/>'
            f'<circle cx="-12" cy="-1" r="3" fill="{t["card"]}"/>'
            f'<rect x="-5" y="-4" width="8" height="6" rx="1.5" fill="{t["card"]}" opacity="0.7"/></g>')
    return cone, orbit, pivot, body


def aircraft(t, a, k, icon):
    x, y = AIRCRAFT
    ink, ink2 = t["ink"], t["ink2"]
    plane = (f'<g transform="translate({x} {y}) rotate(-14)">'
             f'<polygon points="-22,-2 14,-4 24,0 14,4 -22,3" fill="{ink}"/>'
             f'<polygon points="-4,-1 8,-1 -6,-20 -12,-20" fill="{ink2}"/>'
             f'<polygon points="-4,2 8,2 -6,17 -12,17" fill="{ink}"/>'
             f'<polygon points="-22,-2 -14,-2 -22,-13 -26,-13" fill="{ink}"/>'
             f'<polygon points="14,-3 20,-1.5 14,-0.5" fill="{GLASS}"/></g>')
    L, w, g = 9, 2.6 * k, 30
    x0, y0, x1, y1 = x - g, y - g + 4, x + g, y + g - 4
    brackets = (f'<g fill="none" stroke="{a}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round">'
                f'<path d="M{x0} {y0 + L} V{y0} H{x0 + L}"/><path d="M{x1 - L} {y0} H{x1} V{y0 + L}"/>'
                f'<path d="M{x0} {y1 - L} V{y1} H{x0 + L}"/><path d="M{x1 - L} {y1} H{x1} V{y1 - L}"/></g>')
    return plane + brackets


def motif(t, a, k, icon=False):
    cone, orbit, pivot, body = camera_and_view(t, a, k, icon)
    return f'''<g>
  {ground(t, k, icon)}
  {cone}
  {orbit}
  {rover(t, a)}
  {pivot}
  {aircraft(t, a, k, icon)}
  {body}
</g>'''


def badge_glyph(cx, cy, s):
    """White camera inside the badge circle; s = scale (1 at r=26)."""
    return (f'<rect x="{cx - 13 * s}" y="{cy - 8 * s}" width="{26 * s}" height="{18 * s}" rx="{4 * s}" fill="#fff"/>'
            f'<rect x="{cx - 5 * s}" y="{cy - 12 * s}" width="{10 * s}" height="{6 * s}" rx="{2 * s}" fill="#fff"/>'
            f'<circle cx="{cx}" cy="{cy + 1 * s}" r="{5.5 * s}" fill="{COLORS["badge"][1]}"/>'
            f'<circle cx="{cx}" cy="{cy + 1 * s}" r="{2.5 * s}" fill="#fff"/>')


# ---------------------------------------------------------------- shared layout (from the skill family)

def defs(t, uid, glow_cx, glow_cy, glow_r):
    return f'''<defs>
    <linearGradient id="{uid}bg" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="{t["bg0"]}"/>
      <stop offset="1" stop-color="{t["bg1"]}"/>
    </linearGradient>
    <radialGradient id="{uid}glow" cx="{glow_cx}" cy="{glow_cy}" r="{glow_r}" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="{COLORS["bright"]}" stop-opacity="{t["glow"]}"/>
      <stop offset="1" stop-color="{COLORS["bright"]}" stop-opacity="0"/>
    </radialGradient>
    <linearGradient id="{uid}badge" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="{COLORS["badge"][0]}"/>
      <stop offset="1" stop-color="{COLORS["badge"][1]}"/>
    </linearGradient>
    <pattern id="{uid}dots" width="24" height="24" patternUnits="userSpaceOnUse">
      <circle cx="12" cy="12" r="1.1" fill="{t["dot"]}" fill-opacity="{t["dot_op"]}"/>
    </pattern>
    <filter id="{uid}shadow" x="-20%" y="-20%" width="140%" height="150%">
      <feDropShadow dx="0" dy="10" stdDeviation="14" flood-color="#000" flood-opacity="{t["shadow"]}"/>
    </filter>
    <clipPath id="{uid}cardclip"><rect x="880" y="62" width="300" height="216" rx="14"/></clipPath>
  </defs>'''


def card(t, accent, uid):
    """Stacked card with the motif and badge; card spans x 880..1180, y 62..278 (banner coordinates)."""
    return f'''<g filter="url(#{uid}shadow)">
    <rect x="898" y="48" width="300" height="216" rx="14" fill="{t["cardback"]}" stroke="{t["cardstroke"]}" transform="rotate(5 1048.0 156.0)" opacity="0.85"/>
    <rect x="880" y="62" width="300" height="216" rx="14" fill="{t["card"]}" stroke="{t["cardstroke"]}"/>
  </g>
  <g clip-path="url(#{uid}cardclip)"><g transform="translate(1030 172)">{motif(t, accent, 1)}</g></g>
  <circle cx="1180" cy="62" r="26" fill="url(#{uid}badge)"/>
  {badge_glyph(1180, 62, 1)}'''


def banner(theme):
    t = THEMES[theme]
    accent = COLORS["bright"] if theme == "dark" else COLORS["deep"]
    uid = "b"
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="1280" height="320" viewBox="0 0 1280 320" role="img" aria-labelledby="t d">
  <title id="t">{NAME}</title>
  <desc id="d">Pulsar plugin. {esc(TAGLINE)}</desc>
  {defs(t, uid, 1030, 160, 360)}
  <rect x="0.5" y="0.5" width="1279" height="319" rx="20" fill="url(#{uid}bg)" stroke="{t["frame"]}"/>
  <rect x="0.5" y="0.5" width="1279" height="319" rx="20" fill="url(#{uid}dots)"/>
  <rect x="0.5" y="0.5" width="1279" height="319" rx="20" fill="url(#{uid}glow)"/>
  <g font-family="{FONT}">
    <text x="80" y="114" font-size="16" font-weight="700" letter-spacing="3.2" fill="{accent}">{KICKER}</text>
    <text x="76" y="186" font-size="74" font-weight="700" letter-spacing="-1.5" fill="{t["name"]}">{NAME}</text>
    <text x="80" y="234" font-size="25" fill="{t["tag"]}">{esc(TAGLINE)}</text>
  </g>
  {card(t, accent, uid)}
</svg>
'''


def icon_body(uid):
    t = THEMES["dark"]
    return f'''{defs(t, uid, 256, 256, 300)}
  <rect width="512" height="512" rx="112" fill="url(#{uid}bg)"/>
  <rect width="512" height="512" rx="112" fill="url(#{uid}glow)"/>
  <rect x="0.75" y="0.75" width="510.5" height="510.5" rx="111" fill="none" stroke="#ffffff" stroke-opacity="0.08" stroke-width="1.5"/>
  <clipPath id="{uid}iclip"><rect width="512" height="512" rx="112"/></clipPath>
  <g clip-path="url(#{uid}iclip)"><g transform="translate(300 262) scale(1.7)">{motif(t, COLORS["bright"], 2, icon=True)}</g></g>'''


def icon():
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 512 512" role="img" aria-label="{NAME}">
  {icon_body("i")}
</svg>
'''


def social():
    t = THEMES["dark"]
    uid = "s"
    l1, l2 = (esc(x) for x in SOCIAL)
    return f'''<svg xmlns="http://www.w3.org/2000/svg" width="1280" height="640" viewBox="0 0 1280 640" role="img" aria-labelledby="t d">
  <title id="t">{NAME}</title>
  <desc id="d">Pulsar plugin. {esc(TAGLINE)}</desc>
  {defs(t, uid, 1010, 330, 520)}
  <rect width="1280" height="640" fill="url(#{uid}bg)"/>
  <rect width="1280" height="640" fill="url(#{uid}dots)"/>
  <rect width="1280" height="640" fill="url(#{uid}glow)"/>
  <g transform="translate(1000 328) scale(1.3) translate(-1030 -170)">{card(t, COLORS["bright"], uid)}</g>
  <svg x="80" y="150" width="104" height="104" viewBox="0 0 512 512">{icon_body("si")}</svg>
  <g font-family="{FONT}">
    <text x="80" y="330" font-size="16" font-weight="700" letter-spacing="3.2" fill="{COLORS["bright"]}">{KICKER}</text>
    <text x="74" y="404" font-size="76" font-weight="700" letter-spacing="-1.5" fill="{t["name"]}">{NAME}</text>
    <text x="80" y="458" font-size="28" fill="{t["tag"]}">{l1}</text>
    <text x="80" y="496" font-size="28" fill="{t["tag"]}">{l2}</text>
  </g>
</svg>
'''


# ---------------------------------------------------------------- rendering

def render(svg_path, png_path, w, h, scale):
    with tempfile.TemporaryDirectory() as prof:
        subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--no-first-run",
                        f"--user-data-dir={prof}", "--default-background-color=00000000",
                        f"--force-device-scale-factor={scale}", f"--window-size={w},{h}",
                        f"--screenshot={png_path}", Path(svg_path).as_uri()],
                       check=True, capture_output=True, timeout=60)


def optimize(png_path, limit_kb):
    """Palette PNG: 240 median-cut colors for opaque pixels, 16 entries for the antialiased transparent edge."""
    img = Image.open(png_path).convert("RGBA")
    img.save(png_path, optimize=True)
    if os.path.getsize(png_path) <= limit_kb * 1024:
        return
    alpha = img.getchannel("A")
    q = img.convert("RGB").quantize(240, method=Image.Quantize.MEDIANCUT)
    pal = q.getpalette()[:240 * 3]
    idx = q.load()
    px, ap = img.load(), alpha.load()
    sums = [[0, 0, 0, 0] for _ in range(16)]
    w, h = img.size
    edge = []
    for y in range(h):
        for x in range(w):
            av = ap[x, y]
            if av < 255:
                lv = round(av / 255 * 15)
                edge.append((x, y, lv))
                if av:
                    r, g, b, _ = px[x, y]
                    s = sums[lv]
                    s[0] += r; s[1] += g; s[2] += b; s[3] += 1
    for x, y, lv in edge:
        idx[x, y] = 240 + lv
    for lv, s in enumerate(sums):
        n = max(s[3], 1)
        pal += [s[0] // n, s[1] // n, s[2] // n]
    q.putpalette(pal)
    trns = bytes([255] * 240 + [round(lv / 15 * 255) for lv in range(16)])
    q.save(png_path, optimize=True, transparency=trns)


def build():
    files = {
        "banner-dark.svg": banner("dark"),
        "banner-light.svg": banner("light"),
        "icon.svg": icon(),
        "social-preview.svg": social(),
    }
    for name, text in files.items():
        with open(OUT / name, "w", encoding="utf-8", newline="\r\n") as f:
            f.write(text)
    render(OUT / "banner-dark.svg", OUT / "banner-dark.png", 1280, 320, 2)
    render(OUT / "banner-light.svg", OUT / "banner-light.png", 1280, 320, 2)
    render(OUT / "icon.svg", OUT / "icon.png", 512, 512, 1)
    render(OUT / "social-preview.svg", OUT / "social-preview.png", 1280, 640, 1)
    for name in ("banner-dark.png", "banner-light.png", "social-preview.png"):
        optimize(OUT / name, 300)
    big = Image.open(OUT / "icon.png").convert("RGBA")
    big.resize((128, 128), Image.LANCZOS).save(OUT / "icon-128.png", optimize=True)
    optimize(OUT / "icon.png", 60)


if __name__ == "__main__":
    build()
    print("built", NAME)
