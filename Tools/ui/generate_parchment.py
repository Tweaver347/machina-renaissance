"""
Generates the parchment health bar art used by Assets/Scripts/Game/ParchmentHealthBar.cs.

Everything is procedural (value noise, strokes, shading), so the art is original and can be
regenerated or restyled by tweaking the numbers here. Run from the repo root:

    python3 Tools/ui/generate_parchment.py

Outputs go to Assets/Resources/UI/. The track rectangle (where the six segments are drawn)
is written into the scroll art at TRACK below; keep ParchmentHealthBar.TrackRect in sync.
"""
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join("Assets", "Resources", "UI")
rng = np.random.default_rng(1503)  # da Vinci's year, for luck

# Scroll layout (pixels). Track = the strip where the six segment cells are drawn.
W, H = 1024, 224
BODY = (78, 30, 946, 194)         # x0, y0, x1, y1 of the flat sheet
TRACK = (150, 74, 874, 150)       # keep in sync with ParchmentHealthBar.TrackRect

PARCH = np.array([226, 200, 152], float)
PARCH_DARK = np.array([150, 104, 58], float)
INK = np.array([52, 30, 18], float)


def value_noise(w, h, cell, octaves=4, persistence=0.5):
    out = np.zeros((h, w))
    amp, total = 1.0, 0.0
    for o in range(octaves):
        c = max(1, int(cell / (2 ** o)))
        gw, gh = w // c + 3, h // c + 3
        grid = rng.random((gh, gw)).astype(np.float32)
        img = Image.fromarray((grid * 255).astype(np.uint8)).resize((gw * c, gh * c), Image.BICUBIC)
        out += amp * (np.asarray(img, float)[:h, :w] / 255.0)
        total += amp
        amp *= persistence
    return out / total


def fibers(w, h, count, length, alpha):
    """Thin paper fibres: short wavy dark/light strokes."""
    img = Image.new("L", (w, h), 128)
    d = ImageDraw.Draw(img)
    for _ in range(count):
        x, y = rng.uniform(0, w), rng.uniform(0, h)
        ang = rng.normal(0, 0.35)  # mostly horizontal, like laid paper
        pts = []
        for i in range(6):
            pts.append((x, y))
            x += np.cos(ang) * length / 6
            y += np.sin(ang) * length / 6
            ang += rng.normal(0, 0.25)
        shade = 128 + int(rng.choice([-1, 1]) * rng.uniform(20, alpha))
        d.line(pts, fill=shade, width=1)
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    return (np.asarray(img, float) - 128) / 128.0


def parchment_rgb(w, h, cell=48, stains=True):
    n = value_noise(w, h, cell, 5)
    fine = value_noise(w, h, 4, 2)
    col = PARCH[None, None, :] * (0.86 + 0.22 * n[..., None]) + 10 * (fine[..., None] - 0.5)
    col += 18 * fibers(w, h, w * h // 900, 26, 40)[..., None]
    if stains:
        # Tea/age stains: soft blotches with darker rims.
        for _ in range(max(2, w * h // 60000)):
            cx, cy = rng.uniform(0, w), rng.uniform(0, h)
            r = rng.uniform(18, 60)
            yy, xx = np.mgrid[0:h, 0:w]
            dist = np.sqrt((xx - cx) ** 2 + ((yy - cy) * 1.4) ** 2) / r
            wob = value_noise(w, h, 16, 2) * 0.5
            dd = dist + wob - 0.25
            blot = np.clip(1 - dd, 0, 1) * 0.10 + np.exp(-((dd - 1) ** 2) / 0.01) * 0.10
            col = col * (1 - blot[..., None]) + PARCH_DARK[None, None, :] * blot[..., None]
    return col


def wobbly_edge(length, amp, cell):
    n = value_noise(length, 1, cell, 3)[0]
    tear = value_noise(length, 1, 3, 1)[0]
    return (n - 0.5) * 2 * amp + (tear - 0.5) * amp * 0.6


def ink_line(draw, pts, width, rough=0.7):
    jittered = [(x + rng.normal(0, rough), y + rng.normal(0, rough)) for x, y in pts]
    draw.line(jittered, fill=255, width=width, joint="curve")


def rect_path(x0, y0, x1, y1, step=14):
    pts = []
    for x in np.arange(x0, x1, step): pts.append((x, y0))
    for y in np.arange(y0, y1, step): pts.append((x1, y))
    for x in np.arange(x1, x0, -step): pts.append((x, y1))
    for y in np.arange(y1, y0 - step, -step): pts.append((x0, y))
    return pts


def make_scroll():
    rgb = parchment_rgb(W, H)
    yy, xx = np.mgrid[0:H, 0:W].astype(float)

    # --- sheet alpha with torn top/bottom edges
    x0, y0, x1, y1 = BODY
    top = y0 + wobbly_edge(W, 5, 40)
    bot = y1 + wobbly_edge(W, 5, 40)
    inside = (yy >= top[None, :]) & (yy <= bot[None, :]) & (xx >= x0) & (xx <= x1)
    alpha = inside.astype(float)

    # Burnt, darkened edges: distance to torn edge
    d_edge = np.minimum(yy - top[None, :], bot[None, :] - yy)
    burn_n = value_noise(W, H, 10, 2)
    burn = np.clip(1 - (d_edge - 1) / (9 + 10 * burn_n), 0, 1) ** 1.6
    rgb = rgb * (1 - 0.65 * burn[..., None]) + np.array([70, 38, 16])[None, None, :] * 0.65 * burn[..., None]
    # Gentle vignette toward the rolled ends and edges
    vx = np.clip(1 - np.abs((xx - W / 2) / (W / 2)), 0, 1)
    vy = np.clip(1 - np.abs((yy - H / 2) / (H / 2)), 0, 1)
    rgb *= (0.80 + 0.20 * np.sqrt(vx * vy))[..., None]

    # --- rolled ends (cylinders), drawn over the sheet
    for side in (0, 1):
        cx0, cx1 = (40, 104) if side == 0 else (W - 104, W - 40)
        cy0, cy1 = 14, H - 14
        cw = cx1 - cx0
        roll_noise = parchment_rgb(cw, cy1 - cy0, cell=20, stains=False)
        u = (np.arange(cw) + 0.5) / cw * 2 - 1           # -1..1 across the roll
        shade = np.sqrt(np.clip(1 - u ** 2, 0, 1))        # cylinder lighting
        shade = 0.35 + 0.75 * shade ** 0.9
        hl = np.exp(-((u + 0.35) ** 2) / 0.02) * 0.18     # soft highlight
        roll = roll_noise * (shade + hl)[None, :, None] * 0.92
        # spiral grooves: a few dark lines following the curl
        for k in range(1, 4):
            g = np.abs(u - (k * 0.42 - 0.84) * 0.9)
            roll *= (1 - 0.25 * np.exp(-(g ** 2) / 0.0015))[None, :, None]
        ry = np.arange(cy0, cy1)
        # elliptical caps
        a = np.ones((cy1 - cy0, cw))
        cap = 9
        for j, y in enumerate(ry):
            for edge, sign in ((cy0, 1), (cy1, -1)):
                dy = (y - edge) * sign
                if dy < cap:
                    t = dy / cap
                    span = np.sqrt(np.clip(1 - (1 - t) ** 2, 0, 1))
                    a[j] *= (np.abs(u) <= span).astype(float)
        # dark rim where the sheet tucks under the roll
        rim = np.exp(-(((u * (1 if side == 0 else -1)) - 0.95) ** 2) / 0.004) * 0.5
        roll *= (1 - rim)[None, :, None]
        # end-cap spiral seen at top/bottom: darker ring
        for j, y in enumerate(ry):
            dy = min(y - cy0, cy1 - 1 - y)
            if dy < cap + 2:
                roll[j] *= 0.78
        region = (slice(cy0, cy1), slice(cx0, cx1))
        rgb[region] = rgb[region] * (1 - a[..., None]) + roll * a[..., None]
        alpha[region] = np.maximum(alpha[region], a)
        # shadow cast by the roll onto the sheet
        sx = cx1 if side == 0 else cx0
        dist = (xx - sx) * (1 if side == 0 else -1)
        sh = np.clip(1 - dist / 22, 0, 1) * (dist > 0) * 0.35
        rgb *= (1 - sh[..., None])

    # --- ink work: double border, recessed track, flourishes
    ink = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(ink)
    ink_line(d, rect_path(x0 + 26, y0 + 14, x1 - 26, y1 - 14), 3)
    ink_line(d, rect_path(x0 + 33, y0 + 20, x1 - 33, y1 - 20), 1, 0.5)
    tx0, ty0, tx1, ty1 = TRACK
    # small corner curls
    for cx, cy, sx, sy in ((x0 + 26, y0 + 14, 1, 1), (x1 - 26, y0 + 14, -1, 1),
                           (x0 + 26, y1 - 14, 1, -1), (x1 - 26, y1 - 14, -1, -1)):
        pts = []
        for t in np.linspace(0, 4.2, 30):
            r = 2 + t * 3.2
            pts.append((cx + sx * (12 + r * np.cos(t)), cy + sy * (12 + r * np.sin(t))))
        ink_line(d, pts, 2, 0.3)
    # tiny gear sketches flanking the track (clockwork theme)
    for gx in (x0 + 46, x1 - 46):
        gy = (ty0 + ty1) / 2
        pts = []
        for t in np.linspace(0, 2 * np.pi, 97):
            r = 13 + (3.5 if (int(t / (2 * np.pi) * 24) % 2 == 0) else 0)
            pts.append((gx + r * np.cos(t), gy + r * np.sin(t)))
        ink_line(d, pts, 2, 0.25)
        ink_line(d, [(gx + 5 * np.cos(t), gy + 5 * np.sin(t)) for t in np.linspace(0, 2 * np.pi, 30)], 2, 0.2)
    ink = ink.filter(ImageFilter.GaussianBlur(0.7))
    ink_a = np.asarray(ink, float) / 255.0
    ink_a *= 0.75 + 0.25 * value_noise(W, H, 6, 2)  # uneven ink
    rgb = rgb * (1 - 0.9 * ink_a[..., None]) + INK[None, None, :] * 0.9 * ink_a[..., None]

    # soft drop shadow under everything
    a_img = Image.fromarray((alpha * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(5))
    shadow = np.roll(np.asarray(a_img, float) / 255.0, (4, 3), axis=(0, 1)) * 0.45
    out_a = np.maximum(alpha, shadow)
    rgb = np.where(alpha[..., None] > 0, rgb, 0)
    return to_png(rgb, out_a)


CELL_W, CELL_H = 160, 96
CELL_BORDER = 7   # pixels of ink frame inside each cell; keep in sync with ParchmentHealthBar.CellBorder


def wash(w, h, base, dark, grain):
    """Ink wash: granulated, pooled darker at the edges, a faint wet sheen near the top."""
    n = value_noise(w, h, 22, 4)
    g = value_noise(w, h, 2, 1)
    col = np.array(base, float)[None, None, :] * (0.86 + 0.22 * n[..., None]) - grain * (g[..., None] - 0.5)
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
    pool = np.exp(-edge / 4.0) * 0.5
    col = col * (1 - pool[..., None]) + np.array(dark, float)[None, None, :] * pool[..., None]
    hl = np.exp(-((yy / h - 0.2) ** 2) / 0.008) * 0.12
    col = col + 255 * hl[..., None] * np.array([1, 0.6, 0.5])
    return col


def make_fill(w=CELL_W - 2 * CELL_BORDER, h=CELL_H - 2 * CELL_BORDER):
    """Oxblood ink: the health that is left."""
    return to_png(wash(w, h, (128, 20, 16), (58, 6, 6), 18), np.ones((h, w)))


def make_trail(w=CELL_W - 2 * CELL_BORDER, h=CELL_H - 2 * CELL_BORDER):
    """Faded ochre wash: health just lost, drains away after a beat."""
    return to_png(wash(w, h, (205, 150, 80), (150, 90, 40), 14), np.ones((h, w)))


def make_cell(w=CELL_W, h=CELL_H):
    """One empty segment: a sunken, hatched pocket in the parchment with an inked frame."""
    col = parchment_rgb(w, h, cell=24, stains=False) * 0.66
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    # inner shadow from the top/left so it reads as pressed into the sheet
    shade = np.clip(1 - (yy - CELL_BORDER) / 16, 0, 1) * 0.30 + np.clip(1 - (xx - CELL_BORDER) / 18, 0, 1) * 0.12
    col *= (1 - shade)[..., None]
    hatch = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(hatch)
    for x in range(-h, w + h, 10):
        d.line([(x, h), (x + h, 0)], fill=255, width=1)
    hatch = hatch.filter(ImageFilter.GaussianBlur(0.5))
    ha = np.asarray(hatch, float) / 255.0 * 0.28 * (0.6 + 0.4 * value_noise(w, h, 12, 2))
    col = col * (1 - ha[..., None]) + INK[None, None, :] * ha[..., None]
    # inked frame, a little uneven
    frame = Image.new("L", (w, h), 0)
    fd = ImageDraw.Draw(frame)
    b = CELL_BORDER / 2
    ink_line(fd, rect_path(b, b, w - 1 - b, h - 1 - b, 8), CELL_BORDER - 2, 0.45)
    frame = frame.filter(ImageFilter.GaussianBlur(0.6))
    fa = np.asarray(frame, float) / 255.0 * (0.8 + 0.2 * value_noise(w, h, 5, 2))
    col = col * (1 - fa[..., None]) + INK[None, None, :] * fa[..., None]
    # rounded, slightly rough corners in alpha
    a = np.ones((h, w))
    r = 5
    for cx, cy in ((r, r), (w - 1 - r, r), (r, h - 1 - r), (w - 1 - r, h - 1 - r)):
        m = ((xx - cx) * np.sign(cx - w / 2) > 0) & ((yy - cy) * np.sign(cy - h / 2) > 0)
        a[m & (np.hypot(xx - cx, yy - cy) > r)] = 0
    return to_png(col, a)


def to_png(rgb, a):
    arr = np.dstack([np.clip(rgb, 0, 255), np.clip(a, 0, 1) * 255]).astype(np.uint8)
    return Image.fromarray(arr, "RGBA")


def main():
    os.makedirs(OUT, exist_ok=True)
    make_scroll().save(os.path.join(OUT, "ParchmentScroll.png"))
    make_cell().save(os.path.join(OUT, "ParchmentSegmentCell.png"))
    make_fill().save(os.path.join(OUT, "ParchmentSegmentFill.png"))
    make_trail().save(os.path.join(OUT, "ParchmentSegmentTrail.png"))
    print("wrote", OUT)


if __name__ == "__main__":
    sys.exit(main())
