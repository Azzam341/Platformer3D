"""Comic stylizer for the Platformer3D story panels.

Turns the 3D render passes made by ComicPanelStudio (Unity menu Platformer3D > Story > 4) into inked, toned comic
illustrations: ink outlines from depth / normal / object-mask edges, flat cel shading with halftone screentone in the
shadows and solid black in the deepest shadows, per-scene colour grading, painted sky and haze from depth, and
drawn effects (sparks, explosion, glass shards, mist, beams, glows, damage) placed at the anchors the studio
projected from the 3D scene. Everything is computed here: no third-party art.

Usage:  py -3.13 comic_stylize.py <project root> [panel id ... | ch01 | ch02]
        (no ids: every Chapter 01 panel; a chapter prefix such as ch02: every panel of that chapter)
Reads   Library/StoryRenders/<id>_{color,normal,depth,mask}.png + <id>_meta.json
Writes  Assets/Story/Chapter01/Panels/<id>.png (ch01_ ids), Assets/Story/Chapter02/Panels/<id>.png (ch02_ ids)
"""
import json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

# ------------------------------------------------------------------ loading
def load(root, pid):
    d = os.path.join(root, "Library", "StoryRenders")
    meta = json.load(open(os.path.join(d, pid + "_meta.json"), encoding="utf-8"))
    col = np.asarray(Image.open(os.path.join(d, pid + "_color.png")).convert("RGB"), dtype=np.float32) / 255
    nor = np.asarray(Image.open(os.path.join(d, pid + "_normal.png")).convert("RGB"), dtype=np.float32) / 255 * 2 - 1
    dep = np.asarray(Image.open(os.path.join(d, pid + "_depth.png")).convert("RGB"), dtype=np.float32)
    depth = (dep[..., 0] + dep[..., 1] / 255.0) / 255.0 * meta["far"]
    msk = np.asarray(Image.open(os.path.join(d, pid + "_mask.png")).convert("RGB"), dtype=np.float32) / 255
    return meta, col, nor, depth, msk

# ------------------------------------------------------------------ small image helpers (numpy + PIL only)
def to_img(a):
    return Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255))

def from_img(im):
    return np.asarray(im, dtype=np.float32) / 255

def blur(a, r):
    if r <= 0: return a
    if a.ndim == 2: return from_img(to_img(a).filter(ImageFilter.GaussianBlur(r)))
    return from_img(to_img(a).filter(ImageFilter.GaussianBlur(r)))

def maxf(a, size):
    return from_img(to_img(a).filter(ImageFilter.MaxFilter(size))) if size > 1 else a

def median(a, size):
    return from_img(to_img(a).filter(ImageFilter.MedianFilter(size)))

def sobel(a):
    p = np.pad(a, 1, mode="edge")
    gx = (p[:-2, 2:] + 2 * p[1:-1, 2:] + p[2:, 2:]) - (p[:-2, :-2] + 2 * p[1:-1, :-2] + p[2:, :-2])
    gy = (p[2:, :-2] + 2 * p[2:, 1:-1] + p[2:, 2:]) - (p[:-2, :-2] + 2 * p[:-2, 1:-1] + p[:-2, 2:])
    return np.sqrt(gx * gx + gy * gy) / 8

def lum(c):
    return c[..., 0] * 0.299 + c[..., 1] * 0.587 + c[..., 2] * 0.114

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)

def mix(a, b, t):
    t = t[..., None] if (isinstance(t, np.ndarray) and t.ndim == 2 and a.ndim == 3) else t
    return a * (1 - t) + b * t

# ------------------------------------------------------------------ palettes (grading of the set; the robots keep their colours)
PALETTES = {
    #          env tint            desat  haze colour          haze dist  sky top              sky horizon          shadow ink
    "lab":    ((0.62, 0.74, 0.95), 0.6,  (0.10, 0.14, 0.22),  40.0,      (0.0, 0.0, 0.0),     (0.0, 0.0, 0.0),     (0.01, 0.015, 0.03)),
    "alert":  ((1.00, 0.42, 0.40), 0.7,  (0.20, 0.03, 0.04),  35.0,      (0.0, 0.0, 0.0),     (0.0, 0.0, 0.0),     (0.03, 0.005, 0.01)),
    "forest": ((0.72, 0.92, 0.78), 0.35, (0.30, 0.42, 0.42),  55.0,      (0.06, 0.12, 0.16),  (0.42, 0.52, 0.52),  (0.01, 0.025, 0.02)),
    "night":  ((0.50, 0.62, 0.95), 0.55, (0.08, 0.12, 0.22),  45.0,      (0.01, 0.02, 0.06),  (0.10, 0.14, 0.26),  (0.005, 0.01, 0.03)),
    # Chapter 02 (2026-12-15): the cave, the cave under the giant's red eyes, the bright cave mouth, the daylight road
    "cave":     ((0.55, 0.66, 0.78), 0.55, (0.02, 0.03, 0.045), 16.0,  (0.0, 0.0, 0.0),     (0.0, 0.0, 0.0),     (0.005, 0.008, 0.014)),
    "cave_red": ((0.95, 0.50, 0.48), 0.6,  (0.06, 0.012, 0.015), 14.0, (0.0, 0.0, 0.0),     (0.0, 0.0, 0.0),     (0.02, 0.004, 0.006)),
    "exit":     ((0.55, 0.66, 0.72), 0.5,  (0.95, 0.96, 0.86),  22.0,  (0.82, 0.92, 0.98),  (1.0, 0.98, 0.9),    (0.01, 0.015, 0.02)),
    "day":      ((0.88, 1.00, 0.86), 0.22, (0.66, 0.76, 0.80),  110.0, (0.32, 0.54, 0.82),  (0.80, 0.88, 0.92),  (0.01, 0.025, 0.02)),
}

# ------------------------------------------------------------------ the stylization
def stylize(meta, col, nor, depth, msk, opts):
    H, W = depth.shape
    k = W / 2048.0                          # line widths scale with the image
    pal = PALETTES[opts.get("palette", meta["palette"])]
    tint, desat, haze_col, haze_dist, sky_top, sky_hor, ink_col = pal
    far = meta["far"]
    bg = depth > far * 0.995
    char = msk[..., 0] > 0.5
    gun = msk[..., 1] > 0.5
    guard = msk[..., 2] > 0.5
    figure = char | gun

    # --- simplified colour: median removes texture noise, a light blur keeps it painterly
    base = median(col, 5)
    base = blur(base, 0.8 * k)
    L = lum(base)

    # --- cel bands with soft steps (manga keeps few values)
    edges_ = opts.get("bands", [0.07, 0.17, 0.33, 0.58, 0.82])
    vals = opts.get("values", [0.03, 0.11, 0.26, 0.47, 0.7, 0.94])
    Lq = np.full_like(L, vals[0])
    for e, v0, v1 in zip(edges_, vals[:-1], vals[1:]):
        Lq = Lq + (v1 - v0) * smoothstep(e - 0.015, e + 0.015, L)
    chroma = base / np.maximum(L, 0.03)[..., None]
    chroma = np.clip(chroma, 0, 3.0)
    cel = np.clip(chroma * Lq[..., None], 0, 1)

    # --- grading: the set goes cold / red / green, the robots stay saturated
    grey = lum(cel)[..., None] * np.ones(3)
    env = mix(cel, grey, desat) * np.array(tint)
    fig_gain = opts.get("figure_gain", 1.0)
    out = np.where(figure[..., None], np.clip(cel * fig_gain, 0, 1), env)

    # --- guards: black silhouettes with a rim of the back light
    if guard.any():
        rim = smoothstep(0.35, 0.8, 1 - np.abs(nor[..., 2])) * smoothstep(0.08, 0.3, L)
        sil = np.array(ink_col) * np.ones_like(out) + rim[..., None] * np.array(opts.get("rim", (1.0, 0.2, 0.15)))
        out = np.where(guard[..., None], sil, out)

    # --- silhouette treatment for chosen figures (x ranges as fractions of the width)
    for x0, x1 in opts.get("silhouette_x", []):
        cols = np.zeros((H, W), bool)
        cols[:, int(x0 * W):int(x1 * W)] = True
        sel = figure & cols
        rim = smoothstep(0.4, 0.85, 1 - np.abs(nor[..., 2]))
        light = np.clip(col * 1.6, 0, 1)
        sil = np.array(ink_col) + rim[..., None] * light
        out = np.where(sel[..., None], sil, out)

    # --- haze with depth (atmosphere), never on the figures in the foreground
    haze = 1 - np.exp(-np.maximum(depth - opts.get("haze_start", 2.0), 0) / haze_dist)
    haze = np.where(bg, 1.0, haze) * opts.get("haze", 1.0)
    out = mix(out, np.array(haze_col) * np.ones_like(out), np.clip(haze, 0, 1) * np.where(figure, 0.25, 1.0))

    # --- sky (no skybox in the studio): vertical gradient with soft cloud bands
    if bg.any():
        yy = np.linspace(0, 1, H)[:, None, None]
        sky = np.array(sky_top) * (1 - yy) + np.array(sky_hor) * yy
        rng = np.random.default_rng(3)
        clouds = blur(rng.uniform(0, 1, (H // 16 + 1, W // 16 + 1)).repeat(16, 0).repeat(16, 1)[:H, :W], 24 * k)
        sky = sky * (0.85 + 0.3 * clouds[..., None])
        out = np.where(bg[..., None], sky * np.ones_like(out), out)

    # --- deep shadows go to solid ink, midtone shadows get screentone dots
    Lout = lum(out)
    deep = smoothstep(opts.get("ink_lo", 0.035), opts.get("ink_hi", 0.06), Lout)
    out = mix(np.array(ink_col) * np.ones_like(out), out, deep)
    period = 7.0 * k
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = (xx + yy) / (period * 1.4142)
    v = (xx - yy) / (period * 1.4142)
    du = u - np.round(u)
    dv = v - np.round(v)
    dist = np.sqrt(du * du + dv * dv)
    tone = np.clip((opts.get("tone_hi", 0.34) - Lout) / (opts.get("tone_hi", 0.34) - 0.05), 0, 1)
    radius = 0.5 * np.sqrt(tone) * opts.get("dots", 1.0)
    dots = smoothstep(radius + 0.04, radius - 0.04, dist) * (tone > 0.02)
    out = out * (1 - 0.55 * dots[..., None] * (~bg)[..., None])

    # --- ink lines
    dl = np.log(depth + 0.3)
    e_depth = smoothstep(0.035, 0.07, sobel(np.where(bg, np.log(far), dl)))
    e_norm = np.maximum.reduce([sobel(nor[..., i]) for i in range(3)])
    e_norm = smoothstep(0.22, 0.42, e_norm) * (~bg)
    e_mask = smoothstep(0.2, 0.5, np.maximum.reduce([sobel(msk[..., i]) for i in range(3)]))
    foliage = opts.get("foliage_lines", 0.6)
    near = smoothstep(far * 0.6, far * 0.05, depth)   # far lines fade (atmosphere)
    lines = np.maximum(e_depth * (0.55 + 0.45 * near), e_norm * foliage * (0.4 + 0.6 * near))
    lines = maxf(lines, 3 if k > 0.7 else 1)
    sil = maxf(np.maximum(e_mask, e_depth * figure), max(3, int(5 * k) | 1))
    lines = np.clip(np.maximum(lines, sil), 0, 1)
    lines = blur(lines, 0.6 * k)
    out = mix(out, np.array(ink_col) * np.ones_like(out), np.clip(lines * opts.get("ink", 1.0), 0, 1))

    # --- highlights read as paper white
    hl = smoothstep(0.86, 0.97, lum(out))
    out = mix(out, np.minimum(out * 0 + 0.98, 1), hl * 0.6)
    return out, bg, figure, depth

# ------------------------------------------------------------------ drawn effects
def px(meta, name, W, H):
    a = meta["anchors"].get(name)
    if a is None: return None
    return (a[0] * W, a[1] * H)

def glow(out, x, y, r, color, strength=1.0):
    H, W, _ = out.shape
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    g = np.exp(-((xx - x) ** 2 + (yy - y) ** 2) / (2 * r * r)) * strength
    return np.clip(out + g[..., None] * np.array(color), 0, 1)

def layer(out, draw_fn, blur_r=0.0, mode="over"):
    """Draws on an RGBA overlay with PIL and composites it (over or additive)."""
    H, W, _ = out.shape
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw_fn(ImageDraw.Draw(im), W, H)
    if blur_r > 0: im = im.filter(ImageFilter.GaussianBlur(blur_r))
    a = np.asarray(im, dtype=np.float32) / 255
    if mode == "add": return np.clip(out + a[..., :3] * a[..., 3:4], 0, 1)
    return out * (1 - a[..., 3:4]) + a[..., :3] * a[..., 3:4]

def rgba(c, a=1.0):
    return (int(c[0] * 255), int(c[1] * 255), int(c[2] * 255), int(a * 255))

def sparks(out, x, y, n, length, color, seed=1):
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            a = rng.uniform(-math.pi, math.pi * 0.15) if rng.random() < 0.8 else rng.uniform(0, math.pi)
            l = length * rng.uniform(0.3, 1.0)
            x1, y1 = x + math.cos(a) * l, y + math.sin(a) * l + rng.uniform(0, l * 0.3)
            dr.line([(x, y), (x1, y1)], fill=rgba(color, rng.uniform(0.6, 1)), width=max(2, int(W / 700)))
            dr.ellipse([x1 - 3, y1 - 3, x1 + 3, y1 + 3], fill=rgba((1, 1, 1), 0.9))
    out = layer(out, d, 0, "over")
    out = layer(out, d, 6 * out.shape[1] / 2048, "add")
    return glow(out, x, y, out.shape[1] * 0.035, color, 0.55)

def explosion(out, x, y, size, seed=2):
    """Comic blast: focus lines, inked smoke billows, two spiky fire shapes with ink outlines, a white core, debris."""
    rng = np.random.default_rng(seed)
    W = out.shape[1]
    ink = max(3, int(5 * W / 2048))
    def lines(dr, W, H):
        for _ in range(70):
            a = rng.uniform(0, 2 * math.pi)
            r0 = size * rng.uniform(1.3, 1.7); r1 = size * rng.uniform(2.4, 4.0)
            w = rng.uniform(2, 7) * W / 2048
            dr.line([(x + math.cos(a) * r0, y + math.sin(a) * r0), (x + math.cos(a) * r1, y + math.sin(a) * r1)], fill=(8, 6, 6, 200), width=int(w))
    out = layer(out, lines, 0)
    def smoke(dr, W, H):
        for _ in range(22):
            a = rng.uniform(0, 2 * math.pi); r = size * rng.uniform(0.75, 1.25)
            cx, cy = x + math.cos(a) * r, y + math.sin(a) * r * 0.8 - size * 0.15
            rr = size * rng.uniform(0.28, 0.48)
            g = int(rng.uniform(28, 60))
            dr.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=(g, g - 6, g - 8, 255), outline=(6, 4, 4, 255), width=ink)
    out = layer(out, smoke, 0)
    def fire(dr, W, H):
        for ring, col in ((1.0, (255, 110, 20, 255)), (0.7, (255, 200, 50, 255)), (0.38, (255, 250, 225, 255))):
            pts = []
            n = 22
            for i in range(n):
                a = i / n * 2 * math.pi + rng.uniform(-0.08, 0.08)
                r = size * ring * ((1.15 + 0.35 * rng.random()) if i % 2 == 0 else (0.62 + 0.15 * rng.random()))
                pts.append((x + math.cos(a) * r, y + math.sin(a) * r * 0.9))
            dr.polygon(pts, fill=col)
            if ring > 0.5: dr.line(pts + [pts[0]], fill=(10, 6, 6, 255), width=ink)
    out = layer(out, fire, 0)
    def debris(dr, W, H):
        for _ in range(28):
            a = rng.uniform(0, 2 * math.pi); r = size * rng.uniform(1.2, 2.3)
            cx, cy = x + math.cos(a) * r, y + math.sin(a) * r * 0.85
            s = size * rng.uniform(0.03, 0.08)
            dr.polygon([(cx - s, cy), (cx, cy - s * 0.7), (cx + s * 1.2, cy + s * 0.2), (cx + s * 0.2, cy + s)], fill=(12, 10, 10, 255))
    out = layer(out, debris, 0)
    return glow(out, x, y, size * 1.6, (1.0, 0.55, 0.15), 0.55)

def shards(out, x, y, n, spread, seed=3, tint=(0.85, 0.95, 1.0)):
    rng = np.random.default_rng(seed)
    W = out.shape[1]
    def d(dr, W, H):
        for _ in range(n):
            a = rng.uniform(0, 2 * math.pi); r = spread * rng.uniform(0.1, 1.0) ** 0.7
            cx, cy = x + math.cos(a) * r, y + math.sin(a) * r
            s = spread * rng.uniform(0.02, 0.09) * (0.5 + r / spread)
            ang = rng.uniform(0, 2 * math.pi)
            pts = [(cx + math.cos(ang + t) * s * rng.uniform(0.4, 1.0), cy + math.sin(ang + t) * s * rng.uniform(0.4, 1.0)) for t in (0, 2.1, 3.6, 5.0)]
            dr.polygon(pts, fill=rgba(tint, rng.uniform(0.55, 0.9)), outline=(8, 10, 14, 255))
            # streak behind each shard: it flies outward
            dr.line([(cx, cy), (cx - math.cos(a) * s * 3, cy - math.sin(a) * s * 3)], fill=rgba(tint, 0.35), width=max(1, int(W / 1200)))
    return layer(out, d, 0)

def cracks(out, x, y, size, seed=4, color=(0.9, 0.97, 1.0), width=2):
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for i in range(14):
            a = i / 14 * 2 * math.pi + rng.uniform(-0.2, 0.2)
            cx, cy = x, y
            for s in range(6):
                a += rng.uniform(-0.35, 0.35)
                nx, ny = cx + math.cos(a) * size / 6, cy + math.sin(a) * size / 6
                dr.line([(cx, cy), (nx, ny)], fill=rgba(color, 0.9), width=max(1, int(width * W / 2048 * (1.6 - s * 0.2))))
                cx, cy = nx, ny
    return layer(out, d, 0)

def scorch(out, x, y, size, seed=5, alpha=0.75):
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(16):
            cx = x + rng.normal(0, size * 0.35); cy = y + rng.normal(0, size * 0.25)
            r = size * rng.uniform(0.12, 0.35)
            dr.ellipse([cx - r, cy - r * 0.7, cx + r, cy + r * 0.7], fill=(8, 6, 6, int(alpha * 255 * rng.uniform(0.4, 1))))
    return layer(out, d, size * 0.15)

def soft_noise(H, W, seed, cells=(96, 40, 16), weights=(0.6, 0.3, 0.1)):
    """Smooth cloudy noise 0..1: several octaves of blurred, up-scaled random grids."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((H, W), np.float32)
    for c, w in zip(cells, weights):
        c = max(4, int(c * W / 2048))
        small = rng.uniform(0, 1, (H // c + 2, W // c + 2)).astype(np.float32)
        big = np.asarray(Image.fromarray(np.uint8(small * 255)).resize(((W // c + 2) * c, (H // c + 2) * c), Image.BICUBIC), dtype=np.float32)[:H, :W] / 255
        acc += blur(big, c * 0.45) * w
    return (acc - acc.min()) / (acc.max() - acc.min() + 1e-6)

def mist(out, y0, y1, strength, color=(0.85, 0.9, 1.0), seed=6, x0=0.0, x1=1.0):
    H, W, _ = out.shape
    n = soft_noise(H, W, seed)
    yy = np.linspace(0, 1, H)[:, None]
    xx = np.linspace(0, 1, W)[None, :]
    band = smoothstep(y0 - 0.05, y0 + 0.1, yy) * smoothstep(y1 + 0.05, y1 - 0.1, yy) * smoothstep(x0 - 0.05, x0 + 0.1, xx) * smoothstep(x1 + 0.05, x1 - 0.1, xx)
    a = np.clip(band * (0.25 + 0.75 * smoothstep(0.25, 0.85, n)) * strength, 0, 1)
    return mix(out, np.array(color) * np.ones_like(out), a)

def beam(out, x0, y0, x1, y1, w0, w1, color, strength=0.6):
    def d(dr, W, H):
        ang = math.atan2(y1 - y0, x1 - x0)
        nx, ny = -math.sin(ang), math.cos(ang)
        dr.polygon([(x0 + nx * w0, y0 + ny * w0), (x1 + nx * w1, y1 + ny * w1), (x1 - nx * w1, y1 - ny * w1), (x0 - nx * w0, y0 - ny * w0)], fill=rgba(color, strength))
    return layer(out, d, out.shape[1] * 0.012, "add")

def speed_lines(out, y0, y1, n, color, seed=7, alpha=0.5):
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            y = rng.uniform(y0, y1) * H
            x = rng.uniform(-0.2, 1.0) * W
            l = rng.uniform(0.1, 0.45) * W
            dr.line([(x, y), (x + l, y)], fill=rgba(color, rng.uniform(alpha * 0.4, alpha)), width=max(1, int(rng.uniform(1, 4) * W / 2048)))
    return layer(out, d, 0)

def glass_streaks(out, x0, x1, y0, y1, n=6, seed=8):
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            x = rng.uniform(x0, x1) * W
            w = rng.uniform(0.004, 0.02) * W
            dr.polygon([(x, y0 * H), (x + w, y0 * H), (x + w * 0.6 + W * 0.03, y1 * H), (x + W * 0.03, y1 * H)], fill=(220, 235, 255, int(255 * rng.uniform(0.08, 0.2))))
    return layer(out, d, out.shape[1] * 0.004)

def frost(out, x0, x1, y0, y1, strength=0.25, seed=9):
    H, W, _ = out.shape
    rng = np.random.default_rng(seed)
    n = blur(rng.uniform(0, 1, (H // 3 + 1, W // 3 + 1)).astype(np.float32).repeat(3, 0).repeat(3, 1)[:H, :W], 3.0)
    yy = np.linspace(0, 1, H)[:, None]; xx = np.linspace(0, 1, W)[None, :]
    region = smoothstep(x0, x0 + 0.05, xx) * smoothstep(x1, x1 - 0.05, xx) * smoothstep(y0, y0 + 0.05, yy) * smoothstep(y1, y1 - 0.05, yy)
    edge = np.maximum(smoothstep(0.75, 1.0, yy), smoothstep(0.35, 0.0, yy))   # frost gathers top and bottom
    a = np.clip(region * (0.15 + edge) * smoothstep(0.45, 0.6, n) * strength, 0, 1)
    return mix(out, np.array([0.8, 0.9, 1.0]) * np.ones_like(out), a)

def lightning(out, x0, y0, x1, y1, color=(0.55, 0.88, 1.0), seed=50, width=1.0, branches=2, jag=0.18):
    """An electric arc: a jagged bolt (midpoint displacement) with a blurred glow, a white core and thin side forks."""
    rng = np.random.default_rng(seed)
    W = out.shape[1]
    def bolt(ax, ay, bx, by, depth, rough):
        pts = [(ax, ay), (bx, by)]
        for _ in range(depth):
            nxt = [pts[0]]
            for (px, py), (qx, qy) in zip(pts[:-1], pts[1:]):
                mx, my = (px + qx) / 2, (py + qy) / 2
                l = math.hypot(qx - px, qy - py)
                nx, ny = -(qy - py) / (l + 1e-6), (qx - px) / (l + 1e-6)
                off = rng.normal(0, rough * l)
                nxt += [(mx + nx * off, my + ny * off), (qx, qy)]
            pts = nxt
        return pts
    main = bolt(x0, y0, x1, y1, 6, jag)
    forks = []
    for _ in range(branches):
        i = int(rng.integers(len(main) // 4, max(len(main) // 4 + 1, len(main) - 2)))
        px, py = main[i]
        a = math.atan2(y1 - y0, x1 - x0) + rng.choice([-1, 1]) * rng.uniform(0.4, 1.1)
        l = math.hypot(x1 - x0, y1 - y0) * rng.uniform(0.18, 0.4)
        forks.append(bolt(px, py, px + math.cos(a) * l, py + math.sin(a) * l, 4, jag * 1.2))
    w = max(2, int(5 * width * W / 2048))
    def glow_d(dr, W, H):
        dr.line(main, fill=rgba(color, 0.55), width=w * 3, joint="curve")
        for f in forks: dr.line(f, fill=rgba(color, 0.4), width=w * 2, joint="curve")
    out = layer(out, glow_d, 6 * W / 2048, "add")
    def core_d(dr, W, H):
        dr.line(main, fill=rgba(color, 1.0), width=w * 2, joint="curve")
        dr.line(main, fill=(255, 255, 255, 255), width=w, joint="curve")
        for f in forks: dr.line(f, fill=(235, 250, 255, 230), width=max(1, w // 2), joint="curve")
    return layer(out, core_d, 0)

def dust(out, x0, x1, y0, y1, n, seed=60, color=(0.85, 0.85, 0.8), alpha=0.6, streak=0.0):
    """Specks of dust (or falling grit) in a region given as fractions of the image; streak > 0 draws them falling."""
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            x, y = rng.uniform(x0, x1) * W, rng.uniform(y0, y1) * H
            r = rng.uniform(1.0, 3.2) * W / 2048
            a = rng.uniform(alpha * 0.3, alpha)
            if streak > 0: dr.line([(x, y), (x + rng.uniform(-2, 2), y + streak * H * rng.uniform(0.4, 1.0))], fill=rgba(color, a * 0.7), width=max(1, int(r)))
            dr.ellipse([x - r, y - r, x + r, y + r], fill=rgba(color, a))
    return layer(out, d, 0)

def smoke(out, x, y, size, seed=70, color=(0.82, 0.82, 0.8), alpha=0.85, drift=(1.0, -0.4)):
    """Inked smoke / dust puffs drifting from (x, y)."""
    rng = np.random.default_rng(seed)
    W = out.shape[1]
    ink = max(2, int(3 * W / 2048))
    def d(dr, W, H):
        for i in range(9):
            t = i / 8
            cx = x + drift[0] * size * 2.2 * t + rng.normal(0, size * 0.15)
            cy = y + drift[1] * size * 2.2 * t + rng.normal(0, size * 0.12)
            r = size * (0.35 + 0.55 * t) * rng.uniform(0.8, 1.15)
            g = 1.0 - 0.25 * t
            dr.ellipse([cx - r, cy - r * 0.8, cx + r, cy + r * 0.8], fill=rgba(tuple(c * g for c in color), alpha * (1 - 0.6 * t)), outline=(10, 10, 12, int(200 * (1 - t))), width=ink)
    return layer(out, d, 0)

def rays(out, x, y, n, length, color=(1.0, 0.98, 0.9), seed=80, strength=0.18, spread=math.pi * 2, angle=0.0):
    """Soft light rays fanning out from (x, y)."""
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            a = angle + rng.uniform(-spread / 2, spread / 2)
            l = length * rng.uniform(0.5, 1.0)
            w = rng.uniform(0.015, 0.05) * l
            nx, ny = -math.sin(a), math.cos(a)
            ex, ey = x + math.cos(a) * l, y + math.sin(a) * l
            dr.polygon([(x, y), (ex + nx * w, ey + ny * w), (ex - nx * w, ey - ny * w)], fill=rgba(color, rng.uniform(strength * 0.4, strength)))
    return layer(out, d, out.shape[1] * 0.01, "add")

def focus_lines(out, x, y, n, r0, r1, seed=90, color=(0.02, 0.02, 0.03), alpha=0.7):
    """Manga focus lines converging on (x, y) from the frame edge."""
    rng = np.random.default_rng(seed)
    def d(dr, W, H):
        for _ in range(n):
            a = rng.uniform(0, 2 * math.pi)
            a0 = r0 * rng.uniform(0.9, 1.3); a1 = r1
            w = rng.uniform(2, 9) * W / 2048
            dr.polygon([(x + math.cos(a) * a0, y + math.sin(a) * a0),
                        (x + math.cos(a + w / a1) * a1, y + math.sin(a + w / a1) * a1),
                        (x + math.cos(a - w / a1) * a1, y + math.sin(a - w / a1) * a1)], fill=rgba(color, rng.uniform(alpha * 0.5, alpha)))
    return layer(out, d, 0)

def vignette(out, strength=0.45):
    H, W, _ = out.shape
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    r = np.sqrt(((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2)
    return out * (1 - strength * smoothstep(0.6, 1.45, r))[..., None]

def grain(out, amount=0.035, seed=10):
    rng = np.random.default_rng(seed)
    n = rng.normal(0, amount, out.shape[:2]).astype(np.float32)
    return np.clip(out + n[..., None], 0, 1)

def darken(out, amount):
    return out * amount

# ------------------------------------------------------------------ per-panel recipes
def A(meta, name, W, H, default=(0.5, 0.5)):
    p = px(meta, name, W, H)
    return p if p is not None else (default[0] * W, default[1] * H)

def recipe(pid, meta, out, bg, figure, depth):
    H, W, _ = out.shape
    s = W / 2048
    if pid == "ch01_01_facility":
        out = darken(out, 0.8)
        for n, c in (("red1", (1, 0.1, 0.08)), ("shaft1", (0.6, 0.8, 1))):
            x, y = A(meta, n, W, H)
            out = beam(out, x, y, x + 40 * s, H * 0.98, 12 * s, 180 * s, c, 0.16)
            out = glow(out, x, y, 40 * s, c, 0.9)
        out = mist(out, 0.45, 1.0, 0.25, (0.5, 0.6, 0.75), 11)
    elif pid == "ch01_02_chambers":
        out = darken(out, 0.85)
    elif pid == "ch01_03a_broken_chamber":
        x, y = A(meta, "center", W, H)
        out = scorch(out, x, y + 250 * s, 220 * s, 12, 0.5)
        out = sparks(out, x - 120 * s, y - 380 * s, 10, 160 * s, (0.65, 0.9, 1.0), 13)
    elif pid == "ch01_03b_sparks":
        x, y = A(meta, "sparks", W, H)
        out = scorch(out, x, y, 260 * s, 14, 0.6)
        out = sparks(out, x, y, 40, 460 * s, (0.7, 0.92, 1.0), 15)
        out = sparks(out, x + 30 * s, y - 20 * s, 20, 300 * s, (1.0, 0.85, 0.5), 16)
    elif pid == "ch01_03c_door":
        x, y = A(meta, "door", W, H)
        out = scorch(out, x, y, 420 * s, 17, 0.7)
        out = cracks(out, x, y, 520 * s, 18, (0.05, 0.05, 0.06), 6)
        out = sparks(out, x + 60 * s, y + 220 * s, 8, 140 * s, (1.0, 0.7, 0.35), 19)
    elif pid == "ch01_03d_corridor":
        x, y = A(meta, "farlight", W, H)
        out = glow(out, x, y, 70 * s, (0.7, 0.85, 1.0), 0.9)
        out = scorch(out, W * 0.18, H * 0.55, 260 * s, 20, 0.55)
        out = scorch(out, W * 0.8, H * 0.5, 220 * s, 21, 0.5)
        out = cracks(out, W * 0.84, H * 0.45, 260 * s, 22, (0.02, 0.02, 0.03), 4)
    elif pid == "ch01_04_last_one":
        out = darken(out, 0.75)
        out = frost(out, 0.1, 0.9, 0.0, 1.0, 0.12, 23)
        out = glass_streaks(out, 0.15, 0.85, 0.0, 1.0, 7, 24)
    elif pid == "ch01_05a_monitor":
        x, y = A(meta, "screen", W, H)
        out = glow(out, x, y, 420 * s, (1.0, 0.1, 0.06), 0.35)
    elif pid == "ch01_05b_awakening":
        out = mist(out, 0.7, 1.0, 0.8, (0.85, 0.9, 1.0), 25)
        for n in ("eyeL", "eyeR"):
            p = px(meta, n, W, H)
            if p: out = glow(out, p[0], p[1], 16 * s, (0.85, 0.95, 1.0), 1.0)
    elif pid == "ch01_06_guards":
        out = glass_streaks(out, 0.05, 0.95, 0.0, 1.0, 9, 26)
    elif pid == "ch01_07a_advance":
        out = speed_lines(out, 0.05, 0.95, 60, (1.0, 0.85, 0.85), 28, 0.25)
    elif pid == "ch01_07b_door_slam":
        x, y = A(meta, "impact", W, H)
        out = sparks(out, x - 200 * s, y, 30, 380 * s, (1.0, 0.8, 0.4), 29)
        out = sparks(out, x + 220 * s, y, 30, 380 * s, (1.0, 0.8, 0.4), 30)
    elif pid == "ch01_07c_explosion":
        x, y = A(meta, "blast", W, H)
        out = explosion(out, x, y, 230 * s, 31)
    elif pid == "ch01_07d_glass":
        x, y = A(meta, "impact", W, H)
        out = cracks(out, x, y, 700 * s, 32, (0.9, 0.97, 1.0), 3)
        out = shards(out, x, y, 110, 900 * s, 33)
    elif pid == "ch01_07e_run":
        out = speed_lines(out, 0.0, 1.0, 90, (0.85, 0.9, 1.0), 34, 0.35)
        x, y = A(meta, "beam", W, H)
        out = beam(out, -40 * s, H * 0.42, W * 0.5, H * 0.55, 30 * s, 160 * s, (1.0, 0.95, 0.8), 0.18)
        out = beam(out, -40 * s, H * 0.3, W * 0.55, H * 0.25, 25 * s, 140 * s, (1.0, 0.95, 0.8), 0.12)
    elif pid == "ch01_08_escape":
        x, y = A(meta, "redlight", W, H)
        out = glow(out, x, y, 160 * s, (1.0, 0.1, 0.06), 0.8)
        out = glow(out, W * 0.82, H * 0.1, 40 * s, (0.9, 0.95, 1.0), 1.0)   # moon
        out = glow(out, W * 0.82, H * 0.1, 160 * s, (0.4, 0.5, 0.8), 0.3)
        out = mist(out, 0.65, 1.0, 0.35, (0.35, 0.42, 0.6), 35)
    elif pid == "ch01_09_forest":
        out = mist(out, 0.35, 0.8, 0.35, (0.55, 0.62, 0.62), 36)
    elif pid == "ch01_10a_look_back":
        for n in ("eyeL", "eyeR"):
            p = px(meta, n, W, H)
            if p: out = glow(out, p[0], p[1], 14 * s, (0.85, 0.95, 1.0), 0.9)
    elif pid == "ch01_10b_pursuer":
        out = darken(out, 0.55)
        x, y = A(meta, "eye", W, H)
        x2, y2 = A(meta, "beamEnd", W, H, (0.1, 0.95))
        out = beam(out, x, y, x2, y2, 8 * s, 220 * s, (0.8, 0.9, 1.0), 0.28)
        out = mist(out, 0.2, 0.95, 0.55, (0.3, 0.38, 0.4), 37)
        out = glow(out, x, y, 22 * s, (1.0, 0.1, 0.06), 1.0)
        out = glow(out, x, y, 90 * s, (1.0, 0.15, 0.1), 0.45)
    elif pid in ("ch01_11_remains", "ch01_11e_face"):
        for n, sz in (("torso", 120), ("face", 90)):
            p = px(meta, n, W, H)
            if p: out = scorch(out, p[0], p[1], sz * s * (2.2 if pid.endswith("face") else 1), 38, 0.55)
        p = px(meta, "face", W, H)
        if p: out = cracks(out, p[0], p[1], (520 if pid.endswith("face") else 140) * s, 39, (0.85, 0.9, 0.95), 3)
        out = mist(out, 0.0, 1.0, 0.12, (0.6, 0.75, 0.6), 40)
    elif pid == "ch01_12a_reach":
        out = mist(out, 0.0, 1.0, 0.1, (0.6, 0.75, 0.6), 41)
    elif pid == "ch01_12b_powered":
        out = np.where(figure[..., None], out, out * 0.55)
        x, y = A(meta, "cell", W, H)
        out = glow(out, x, y, 60 * s, (0.4, 0.85, 1.0), 0.45)
    elif pid == "ch01_13_first_shot":
        x, y = A(meta, "muzzle", W, H)
        out = darken(out, 0.85)
        out = glow(out, x, y, 240 * s, (0.35, 0.7, 1.0), 0.75)
        out = glow(out, x, y, 70 * s, (0.85, 0.95, 1.0), 1.0)
    elif pid.startswith("ch02_"):
        out = recipe02(pid, meta, out, s)
        if pid == "ch02_12_hero":
            return vignette(out, 0.15)   # dissolves into the live view: no heavy framing
    return vignette(out, 0.4)

# ------------------------------------------------------------------ Chapter 02: "The Awakening" (2026-12-15)
RED_EYE = (1.0, 0.16, 0.08)
SPARK = (0.55, 0.88, 1.0)
LAMP = (1.0, 0.93, 0.72)

def eyes02(meta, out, W, H, s, size=14, outer=90, strength=1.0):
    for n in ("eyeL", "eyeR"):
        p = px(meta, n, W, H)
        if p:
            out = glow(out, p[0], p[1], outer * s, RED_EYE, 0.55 * strength)
            out = glow(out, p[0], p[1], size * s, (1.0, 0.55, 0.4), 1.0 * strength)
    return out

def recipe02(pid, meta, out, s):
    H, W, _ = out.shape
    if pid == "ch02_01_cave":
        x, y = A(meta, "crack", W, H, (0.5, 0.0))
        gx, gy = A(meta, "giant", W, H)
        out = beam(out, x, y, gx, H * 0.98, 14 * s, 260 * s, (0.8, 0.9, 1.0), 0.2)
        out = glow(out, x, y, 50 * s, (0.85, 0.92, 1.0), 0.8)
        out = dust(out, gx / W - 0.12, gx / W + 0.12, 0.05, 0.9, 140, 61, (0.85, 0.9, 1.0), 0.55)
        out = mist(out, 0.72, 1.0, 0.25, (0.35, 0.42, 0.5), 62)
    elif pid == "ch02_02_dormant":
        out = beam(out, W * 0.38, -20 * s, W * 0.42, H * 0.95, 40 * s, 360 * s, (0.8, 0.9, 1.0), 0.14)
        out = dust(out, 0.15, 0.75, 0.0, 0.9, 170, 63, (0.85, 0.9, 1.0), 0.5)
        out = mist(out, 0.8, 1.0, 0.3, (0.3, 0.36, 0.42), 64)
    elif pid == "ch02_03_contact":
        x, y = A(meta, "touch", W, H)
        out = glow(out, x, y, 120 * s, (0.6, 0.8, 1.0), 0.35)
        out = focus_lines(out, x, y, 46, 260 * s, 1400 * s, 65, (0.02, 0.02, 0.03), 0.45)
        out = dust(out, 0.0, 1.0, 0.0, 1.0, 90, 66, (0.85, 0.9, 1.0), 0.4)
    elif pid == "ch02_04_awaken":
        out = darken(out, 0.85)
        p = px(meta, "eyes", W, H)
        if p: out = focus_lines(out, p[0], p[1], 70, 300 * s, 1800 * s, 67, (0.03, 0.0, 0.0), 0.55)
        out = eyes02(meta, out, W, H, s, 22, 140, 1.2)
        out = dust(out, 0.0, 1.0, 0.0, 0.8, 160, 68, (0.8, 0.72, 0.65), 0.7, 0.05)
    elif pid == "ch02_05_threat":
        out = eyes02(meta, out, W, H, s, 16, 110, 1.1)
        out = dust(out, 0.0, 1.0, 0.0, 0.7, 120, 69, (0.75, 0.6, 0.55), 0.55, 0.03)
        out = mist(out, 0.85, 1.0, 0.25, (0.2, 0.05, 0.05), 70)
    elif pid == "ch02_06_chase":
        out = speed_lines(out, 0.0, 1.0, 110, (1.0, 0.85, 0.8), 71, 0.35)
        out = eyes02(meta, out, W, H, s, 12, 80, 1.0)
        x, y = A(meta, "giantFoot", W, H)
        out = smoke(out, x, y, 70 * s, 72, (0.55, 0.45, 0.42), 0.8, (-1.2, -0.3))
        out = smoke(out, x + 40 * s, y, 60 * s, 73, (0.55, 0.45, 0.42), 0.75, (1.2, -0.35))
    elif pid == "ch02_07_exit":
        x, y = A(meta, "mouth", W, H)
        out = glow(out, x, y, 420 * s, (1.0, 0.98, 0.9), 0.55)
        out = rays(out, x, y, 26, 1500 * s, (1.0, 0.97, 0.88), 74, 0.16)
    elif pid == "ch02_08b_wreck":
        out = dust(out, 0.0, 1.0, 0.0, 1.0, 60, 75, (0.9, 0.88, 0.8), 0.35)
    elif pid in ("ch02_09_spark", "ch02_09b_spark_lit"):
        lit = pid.endswith("lit")
        hx, hy = A(meta, "hand", W, H)
        for i, target in enumerate(("tank", "engine", "lamp", "seat")):
            p = px(meta, target, W, H)
            if p and (lit or i < 3):
                out = lightning(out, hx, hy, p[0], p[1], SPARK, 76 + i + (10 if lit else 0), 0.9 if i else 1.2, 2, 0.2)
        out = glow(out, hx, hy, 90 * s, SPARK, 0.4)
        out = glow(out, hx, hy, 22 * s, (0.9, 0.97, 1.0), 0.9)
        out = sparks(out, hx, hy, 14, 160 * s, SPARK, 81)
        if lit:
            lx, ly = A(meta, "lamp", W, H)
            out = glow(out, lx, ly, 150 * s, LAMP, 0.55)
            out = glow(out, lx, ly, 36 * s, (1.0, 1.0, 0.95), 0.9)
    elif pid == "ch02_10_engine":
        lx, ly = A(meta, "lamp", W, H)
        out = rays(out, lx, ly, 18, 1100 * s, LAMP, 82, 0.2)
        out = glow(out, lx, ly, 340 * s, LAMP, 0.6)
        out = glow(out, lx, ly, 90 * s, (1.0, 1.0, 0.96), 1.0)
        ex, ey = A(meta, "exhaust", W, H, (0.2, 0.8))
        out = smoke(out, ex, ey, 90 * s, 83, (0.75, 0.75, 0.75), 0.8, (-0.6, -0.5))
    elif pid == "ch02_11_mount":
        lx, ly = A(meta, "lamp", W, H)
        out = glow(out, lx, ly, 160 * s, LAMP, 0.55)
    elif pid == "ch02_11b_look_back":
        out = eyes02(meta, out, W, H, s, 12, 80, 1.0)
        out = speed_lines(out, 0.0, 1.0, 60, (1.0, 1.0, 1.0), 84, 0.2)
    elif pid == "ch02_12_hero":
        lx, ly = A(meta, "lamp", W, H)
        out = glow(out, lx, ly, 70 * s, LAMP, 0.5)
        out = eyes02(meta, out, W, H, s, 8, 40, 0.7)
    return out  # no film grain: the halftone already textures the image, and grain doubles the PNG size

OPTS = {
    "ch01_02_chambers": {"silhouette_x": [(0.0, 0.79)]},
    "ch01_04_last_one": {"figure_gain": 0.9},
    "ch01_06_guards": {"rim": (1.0, 0.2, 0.15)},
    "ch01_07a_advance": {"rim": (1.0, 0.25, 0.2)},
    "ch01_10b_pursuer": {"haze": 1.4},
    "ch01_12b_powered": {"haze_start": 1.0},
    "ch02_07_exit": {"silhouette_x": [(0.0, 1.0)], "haze_start": 4.0},
    "ch02_12_hero": {"ink": 0.85, "dots": 0.7},
}

def main(root, ids):
    folder = os.path.join(root, "Library", "StoryRenders")
    if not ids: ids = ["ch01"]
    picked = []
    for a in ids:
        if a in ("ch01", "ch02"):
            picked += sorted(f[:-10] for f in os.listdir(folder) if f.endswith("_meta.json") and f.startswith(a + "_"))
        else:
            picked.append(a)
    for pid in picked:
        chapter = "Chapter02" if pid.startswith("ch02_") else "Chapter01"
        outdir = os.path.join(root, "Assets", "Story", chapter, "Panels")
        os.makedirs(outdir, exist_ok=True)
        meta, col, nor, depth, msk = load(root, pid)
        out, bg, figure, depth = stylize(meta, col, nor, depth, msk, OPTS.get(pid, {}))
        out = recipe(pid, meta, out, bg, figure, depth)
        to_img(out).save(os.path.join(outdir, pid + ".png"), optimize=True)
        print("wrote", pid)

if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2:])
