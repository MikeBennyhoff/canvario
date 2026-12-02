"""Draws the Canvario icon family and writes, for each app, assets/icons/<app>.svg, <app>-256.png and <app>.ico.

Usage: python tools/make_icons.py        (needs Pillow; run from anywhere)
One mark (three rising bars and a dot on a blue rounded square) plus a badge in the lower right:
viewer = eye (teal), reader = refresh (navy), editor = pencil (orange). At 24 px and below the badge is a plain ring and dot.
The 96-unit geometry below is the single source: the SVG text and the PNG drawing both come from it.
"""
import math
import os
from PIL import Image, ImageDraw

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'icons')
BASE, DOT = '#0F6CBD', '#9CCBF5'
APPS = {'viewer': '#0E8A7D', 'reader': '#0B3F73', 'editor': '#C2410C'}
SIZES = [16, 20, 24, 32, 48, 64, 256]
BARS = [(20, 46, 13, 26), (39, 32, 13, 40), (58, 18, 13, 54)]  # x, y, w, h


def svg(app, color):
    bars = ''.join(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="3" fill="#FFFFFF"/>' for x, y, w, h in BARS)
    badge = {
        'viewer': '<ellipse cx="72" cy="72" rx="10" ry="6.5" fill="none" stroke="#FFFFFF" stroke-width="2.4"/><circle cx="72" cy="72" r="3" fill="#FFFFFF"/>',
        'reader': ('<path d="M64.5 70a8 8 0 0 1 13.5-4.5" fill="none" stroke="#FFFFFF" stroke-width="2.6" stroke-linecap="round"/><path d="M79.5 61v6.5h-6.5z" fill="#FFFFFF"/>'
                   '<path d="M79.5 74a8 8 0 0 1-13.5 4.5" fill="none" stroke="#FFFFFF" stroke-width="2.6" stroke-linecap="round"/><path d="M64.5 83v-6.5h6.5z" fill="#FFFFFF"/>'),
        'editor': '<path d="M63.5 80.5l1.2-6 10.8-10.8 4.8 4.8-10.8 10.8z" fill="#FFFFFF"/>',
    }[app]
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 96 96" width="256" height="256">'
            f'<rect width="96" height="96" rx="22" fill="{BASE}"/>{bars}<circle cx="78" cy="18" r="5" fill="{DOT}"/>'
            f'<circle cx="72" cy="72" r="21" fill="#FFFFFF"/><circle cx="72" cy="72" r="17" fill="{color}"/>{badge}</svg>\n')


def draw(app, color, size):
    ss = 8 if size < 256 else 4
    n = size * ss
    k = n / 96.0
    img = Image.new('RGBA', (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    def R(x0, y0, x1, y1, **kw):
        d.rectangle([x0 * k, y0 * k, x1 * k, y1 * k], **kw)

    def RR(x0, y0, x1, y1, r, fill):
        d.rounded_rectangle([x0 * k, y0 * k, x1 * k, y1 * k], radius=r * k, fill=fill)

    def C(cx, cy, r, fill):
        d.ellipse([(cx - r) * k, (cy - r) * k, (cx + r) * k, (cy + r) * k], fill=fill)

    RR(0, 0, 96, 96, 22, BASE)
    for x, y, w, h in BARS:
        RR(x, y, x + w, y + h, 3, '#FFFFFF')
    C(78, 18, 5, DOT)
    small = size <= 24
    C(72, 72, 21 if not small else 24, '#FFFFFF')
    C(72, 72, 17 if not small else 19, color)
    if not small:
        if app == 'viewer':
            d.ellipse([(72 - 10) * k, (72 - 6.5) * k, (72 + 10) * k, (72 + 6.5) * k], outline='#FFFFFF', width=max(1, int(2.4 * k)))
            C(72, 72, 3, '#FFFFFF')
        elif app == 'reader':
            w = max(1, int(2.6 * k))
            d.arc([(72 - 8) * k, (72 - 8) * k, (72 + 8) * k, (72 + 8) * k], start=200, end=320, fill='#FFFFFF', width=w)
            d.arc([(72 - 8) * k, (72 - 8) * k, (72 + 8) * k, (72 + 8) * k], start=20, end=140, fill='#FFFFFF', width=w)
            d.polygon([(79.5 * k, 61 * k), (79.5 * k, 67.5 * k), (73 * k, 67.5 * k)], fill='#FFFFFF')
            d.polygon([(64.5 * k, 83 * k), (64.5 * k, 76.5 * k), (71 * k, 76.5 * k)], fill='#FFFFFF')
        else:
            d.polygon([(63.5 * k, 80.5 * k), (64.7 * k, 74.5 * k), (75.5 * k, 63.7 * k), (80.3 * k, 68.5 * k), (69.5 * k, 79.3 * k)], fill='#FFFFFF')
    return img.resize((size, size), Image.LANCZOS)


os.makedirs(OUT, exist_ok=True)
for app, color in APPS.items():
    with open(os.path.join(OUT, f'{app}.svg'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(svg(app, color))
    frames = [draw(app, color, s) for s in SIZES]
    frames[-1].save(os.path.join(OUT, f'{app}-256.png'))
    frames[-1].save(os.path.join(OUT, f'{app}.ico'), format='ICO', sizes=[(s, s) for s in SIZES], append_images=frames[:-1])
    print('wrote', app, [os.path.getsize(os.path.join(OUT, f'{app}.{e}')) for e in ('ico', 'svg')])


# ---- installer wizard pictures (Inno Setup, 100/150/200 percent): a blue side panel with the icon and the name, and a small corner icon ----
from PIL import ImageFont

WIZ = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'installer')
os.makedirs(WIZ, exist_ok=True)
FONTS = 'C:/Windows/Fonts/'
SUBTITLE = {'viewer': 'The Open Canvas Viewer', 'reader': 'The Open Canvas Reader', 'editor': 'The Open Canvas Editor'}


def font(name, px):
    try:
        return ImageFont.truetype(FONTS + name, px)
    except OSError:
        return ImageFont.load_default()


for app, color in APPS.items():
    for scale, (w, h) in ((1, (164, 314)), (1.5, (246, 471)), (2, (328, 628))):
        img = Image.new('RGB', (w, h), '#0B3F73')
        icon_px = int(96 * scale)
        icon = draw(app, color, 256).resize((icon_px, icon_px), Image.LANCZOS)
        img.paste(icon, ((w - icon_px) // 2, int(40 * scale)), icon)
        d = ImageDraw.Draw(img)
        t1, t2 = font('seguisb.ttf', int(22 * scale)), font('segoeui.ttf', int(13 * scale))
        for text, f, y, fill in (('Canvario', t1, 160, '#FFFFFF'), (SUBTITLE[app], t2, 192, '#D6E8F8')):
            bw = d.textlength(text, font=f)
            d.text(((w - bw) / 2, int(y * scale)), text, font=f, fill=fill)
        img.save(os.path.join(WIZ, f'{app}-wizard-{int(scale * 100)}.bmp'))
    for scale, px in ((1, 55), (1.5, 83), (2, 110)):
        small = Image.new('RGB', (px, px), '#FFFFFF')
        ic = draw(app, color, 256).resize((px - 6, px - 6), Image.LANCZOS)
        small.paste(ic, (3, 3), ic)
        small.save(os.path.join(WIZ, f'{app}-small-{int(scale * 100)}.bmp'))
print('wrote wizard pictures to', os.path.normpath(WIZ))
