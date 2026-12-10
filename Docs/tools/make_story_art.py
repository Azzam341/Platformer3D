"""Procedural art for the Platformer3D story comics (no licence: everything is drawn here).

Usage:  py -3.13 make_story_art.py <project root> fx           effect textures -> Assets/Story/Shared/Textures
        py -3.13 make_story_art.py <project root> placeholders  labelled placeholder panels for every entry of
                                                                Assets/Story/Chapter01/Panels/panels_manifest.json whose
                                                                status is not 'generated' (never overwrites real art)
        py -3.13 make_story_art.py <project root> refsheets     character / blaster reference sheets for the AI
                                                                generator, from the renders in Chapter01/References
"""
import json, math, os, sys, textwrap
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

rng = np.random.default_rng(7)

# ------------------------------------------------------------------ helpers
def save_rgba(arr, path):
    """arr: float HxWx4 in 0..1."""
    Image.fromarray(np.uint8(np.clip(arr, 0, 1) * 255), "RGBA").save(path)
    print("wrote", os.path.relpath(path))

def white_alpha(alpha):
    h, w = alpha.shape
    out = np.ones((h, w, 4))
    out[..., 3] = np.clip(alpha, 0, 1)
    return out

def grid(n, m=None):
    m = m or n
    y, x = np.mgrid[0:m, 0:n]
    return (x + 0.5) / n * 2 - 1, (y + 0.5) / m * 2 - 1

# ------------------------------------------------------------------ effect textures
def fx_glow(n=256):
    x, y = grid(n)
    r = np.sqrt(x * x + y * y)
    return white_alpha(np.exp(-(r / 0.42) ** 2) * (r < 1))

def fx_eye_glow(n=256):
    """Glow for the robot's tall rounded-rectangle eyes: a bright core shape and a soft halo."""
    x, y = grid(n)
    # signed distance to a rounded rectangle (half size 0.22 x 0.42, corner 0.18)
    qx, qy = np.abs(x) - 0.22 + 0.18, np.abs(y) - 0.42 + 0.18
    d = np.sqrt(np.maximum(qx, 0) ** 2 + np.maximum(qy, 0) ** 2) + np.minimum(np.maximum(qx, qy), 0) - 0.18
    core = np.clip(1 - d / 0.02, 0, 1)
    halo = np.exp(-np.maximum(d, 0) / 0.16) * 0.75
    return white_alpha(np.maximum(core, halo) * (1 - np.clip((np.sqrt(x * x + y * y) - 0.92) / 0.08, 0, 1)))

def fx_burst(n=512):
    """Muzzle-flash star: hot core, uneven spikes, soft bloom."""
    x, y = grid(n)
    r = np.sqrt(x * x + y * y) + 1e-6
    a = np.arctan2(y, x)
    spikes = np.zeros_like(r)
    for k in range(14):
        ang = k / 14 * 2 * math.pi + rng.uniform(-0.12, 0.12)
        length = rng.uniform(0.55, 1.0) if k % 2 == 0 else rng.uniform(0.3, 0.55)
        width = rng.uniform(0.05, 0.1)
        da = np.angle(np.exp(1j * (a - ang)))
        spikes = np.maximum(spikes, np.exp(-(da / (width * (1.2 - r))) ** 2) * np.clip(1 - r / length, 0, 1))
    core = np.exp(-(r / 0.16) ** 2)
    bloom = np.exp(-(r / 0.45) ** 2) * 0.45
    return white_alpha(np.clip(core * 1.2 + spikes + bloom, 0, 1) * (r < 1))

def fx_focus_lines(n=1024):
    """Manga concentration lines radiating from an empty centre (tint black or white in the layer)."""
    x, y = grid(n)
    r = np.sqrt(x * x + y * y)
    a = np.arctan2(y, x)
    alpha = np.zeros_like(r)
    for _ in range(220):
        ang = rng.uniform(-math.pi, math.pi)
        width = rng.uniform(0.002, 0.009)
        start = rng.uniform(0.45, 0.8)
        da = np.abs(np.angle(np.exp(1j * (a - ang))))
        line = np.clip(1 - da / (width * (0.4 + r)), 0, 1) * np.clip((r - start) / 0.25, 0, 1)
        alpha = np.maximum(alpha, line)
    return white_alpha(alpha * np.clip((1.45 - r) / 0.1, 0, 1))

def fx_speed_lines(w=1024, h=256):
    """Horizontal speed streaks, tileable left-right."""
    alpha = np.zeros((h, w))
    xs = np.arange(w)
    for _ in range(90):
        row = rng.integers(0, h)
        thick = rng.integers(1, 4)
        start = rng.uniform(0, w)
        length = rng.uniform(w * 0.15, w * 0.6)
        strength = rng.uniform(0.25, 0.9)
        d = (xs - start) % w
        prof = np.clip(1 - d / length, 0, 1) * (d < length)
        prof = prof ** 0.6 * np.clip(d / 20, 0, 1)
        for t in range(thick):
            rr = (row + t) % h
            alpha[rr] = np.maximum(alpha[rr], prof * strength * (1 - t / (thick + 1)))
    return white_alpha(alpha)

def fx_halftone(n=128, dots=8):
    """Tileable staggered dot screen."""
    y, x = np.mgrid[0:n, 0:n] + 0.5
    cell = n / dots
    alpha = np.zeros((n, n))
    for oy in (0.0, 0.5):
        cx = ((x / cell + oy) % 1) - 0.5
        cy = ((y / cell + oy) % 1) - 0.5
        alpha = np.maximum(alpha, np.clip(1 - (np.sqrt(cx * cx + cy * cy) - 0.16) / 0.06, 0, 1))
    return white_alpha(alpha)

def fx_crack(n=1024):
    """Shattered-glass cracks radiating from an impact point, with a few rings."""
    img = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(img)
    c = n * 0.5
    for k in range(16):
        ang = k / 16 * 2 * math.pi + rng.uniform(-0.15, 0.15)
        px, py = c, c
        length = rng.uniform(0.35, 0.5) * n
        steps = 7
        for s in range(steps):
            ang += rng.uniform(-0.25, 0.25)
            nx, ny = px + math.cos(ang) * length / steps, py + math.sin(ang) * length / steps
            d.line([(px, py), (nx, ny)], fill=255, width=max(1, int(4 - s * 0.5)))
            if rng.random() < 0.35:
                ba = ang + rng.choice([-1, 1]) * rng.uniform(0.4, 0.9)
                d.line([(nx, ny), (nx + math.cos(ba) * n * 0.06, ny + math.sin(ba) * n * 0.06)], fill=200, width=1)
            px, py = nx, ny
    for rr in (0.07, 0.16, 0.27):
        pts = []
        for k in range(48):
            a = k / 48 * 2 * math.pi
            rad = rr * n * rng.uniform(0.85, 1.15)
            pts.append((c + math.cos(a) * rad, c + math.sin(a) * rad))
        for k in range(48):
            if rng.random() < 0.7:
                d.line([pts[k], pts[(k + 1) % 48]], fill=170, width=1)
    a = np.asarray(img.filter(ImageFilter.GaussianBlur(0.6)), dtype=float) / 255
    return white_alpha(a)

def fx_ferns(w=2048, h=640):
    """Foreground undergrowth silhouette (fern fronds and grass blades) along the bottom edge, for parallax layers."""
    img = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(img)
    for _ in range(46):  # fern fronds
        bx = rng.uniform(-100, w + 100)
        by = h + rng.uniform(0, 40)
        ang = math.radians(rng.uniform(-150, -30))
        length = rng.uniform(h * 0.45, h * 1.05)
        curl = rng.uniform(-0.8, 0.8)
        steps = 28
        px, py = bx, by
        for s in range(steps):
            t = s / steps
            a = ang + curl * t
            nx, ny = px + math.cos(a) * length / steps, py + math.sin(a) * length / steps
            d.line([(px, py), (nx, ny)], fill=255, width=max(2, int(7 * (1 - t))))
            leaf = length * 0.22 * (1 - t) ** 0.8
            for side in (-1, 1):
                la = a + side * math.radians(70)
                lx, ly = nx + math.cos(la) * leaf, ny + math.sin(la) * leaf
                d.polygon([(nx, ny), (lx, ly), (nx + math.cos(a) * 10, ny + math.sin(a) * 10)], fill=255)
            px, py = nx, ny
    for _ in range(260):  # grass blades
        bx = rng.uniform(0, w)
        hgt = rng.uniform(h * 0.15, h * 0.55)
        lean = rng.uniform(-0.35, 0.35)
        d.polygon([(bx - 6, h), (bx + 6, h), (bx + lean * hgt, h - hgt)], fill=255)
    a = np.asarray(img.filter(ImageFilter.GaussianBlur(1.0)), dtype=float) / 255
    out = np.zeros((h, w, 4))
    out[..., 0], out[..., 1], out[..., 2] = 0.02, 0.05, 0.03
    out[..., 3] = a
    return out

def fx_mist(w=1024, h=512):
    """Soft rolling mist (chamber vapour)."""
    def layer(cells, blur):
        small = rng.uniform(0, 1, (max(2, h // cells), max(2, w // cells)))
        im = Image.fromarray(np.uint8(small * 255)).resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(blur))
        return np.asarray(im, dtype=float) / 255
    n = layer(96, 40) * 0.6 + layer(40, 18) * 0.3 + layer(16, 6) * 0.1
    n = (n - n.min()) / (n.max() - n.min() + 1e-6)
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(-1, 1, w)[None, :]
    a = (0.35 + 0.65 * n) * np.clip(y * 1.4, 0, 1) ** 1.5 * np.clip(1 - np.abs(x) ** 4, 0, 1)
    return white_alpha(np.clip(a * 0.85, 0, 1))

FX = {
    "fx_glow": fx_glow, "fx_eye_glow": fx_eye_glow, "fx_burst": fx_burst, "fx_focus_lines": fx_focus_lines,
    "fx_speed_lines": fx_speed_lines, "fx_halftone": fx_halftone, "fx_crack": fx_crack, "fx_ferns": fx_ferns, "fx_mist": fx_mist,
}

# ------------------------------------------------------------------ placeholder panels
PALETTES = {
    "lab": ((0.03, 0.05, 0.09), (0.16, 0.24, 0.34), (0.55, 0.75, 0.95)),
    "alert": ((0.06, 0.02, 0.03), (0.32, 0.05, 0.07), (1.0, 0.45, 0.4)),
    "forest": ((0.02, 0.05, 0.03), (0.12, 0.2, 0.12), (0.55, 0.9, 0.7)),
}

def load_font(size):
    for name in ("Anton-Regular.ttf",):
        p = os.path.join(ROOT, "Assets", "Story", "Shared", "Fonts", name)
        if os.path.exists(p): return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def placeholder(entry, path):
    w, h = entry["size"]
    dark, mid, accent = PALETTES[entry.get("palette", "lab")]
    y = np.linspace(0, 1, h)[:, None, None]
    x = np.linspace(0, 1, w)[None, :, None]
    base = np.array(dark) * (1 - y) + np.array(mid) * y * 0.8 + np.array(mid) * 0.25 * (1 - np.abs(x - 0.5) * 2)
    img = Image.fromarray(np.uint8(np.clip(base, 0, 1) * 255).repeat(1, axis=0), "RGB")
    d = ImageDraw.Draw(img)
    # diagonal hatching so the panel reads as "not final"
    for k in range(-h, w, 48):
        d.line([(k, 0), (k + h, h)], fill=tuple(int(c * 255 * 0.5) for c in mid), width=3)
    ac = tuple(int(c * 255) for c in accent)
    # marked regions (crop targets and glow positions used by the storyboard)
    for name, (rx, ry) in entry.get("regions", {}).items():
        cx, cy = rx * w, ry * h
        r = min(w, h) * 0.07
        d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=ac, width=6)
        d.text((cx + r + 10, cy - 30), name.upper(), font=load_font(48), fill=ac)
    d.rectangle([24, 24, w - 24, h - 24], outline=ac, width=6)
    d.text((60, 50), entry["id"].upper(), font=load_font(max(40, h // 14)), fill=ac)
    d.text((60, 50 + max(40, h // 14) + 20), entry.get("title", "").upper(), font=load_font(max(56, h // 9)), fill=(235, 240, 248))
    body = textwrap.fill(entry.get("scene", ""), width=max(30, int(w / 26)))
    d.text((60, h * 0.42), body, font=load_font(max(30, h // 30)), fill=(200, 210, 225))
    d.text((60, h - 110), "PLACEHOLDER - AI ILLUSTRATION PENDING", font=load_font(52), fill=ac)
    img.save(path)
    print("wrote", os.path.relpath(path))

# ------------------------------------------------------------------ reference sheets
def ref_sheet(names, path, cell=768, bg=(140, 143, 148)):
    ims = [Image.open(n).convert("RGB") for n in names]
    sheet = Image.new("RGB", (cell * len(ims), cell), bg)
    for i, im in enumerate(ims):
        sheet.paste(im.resize((cell, cell), Image.LANCZOS), (i * cell, 0))
    sheet.save(path)
    print("wrote", os.path.relpath(path))

if __name__ == "__main__":
    ROOT = sys.argv[1]
    what = sys.argv[2] if len(sys.argv) > 2 else "fx"
    if what == "fx":
        out = os.path.join(ROOT, "Assets", "Story", "Shared", "Textures")
        os.makedirs(out, exist_ok=True)
        for name, fn in FX.items(): save_rgba(fn(), os.path.join(out, name + ".png"))
    elif what == "placeholders":
        folder = os.path.join(ROOT, "Assets", "Story", "Chapter01", "Panels")
        manifest = json.load(open(os.path.join(folder, "panels_manifest.json"), encoding="utf-8"))
        for e in manifest["panels"]:
            if e.get("status") == "generated": continue
            placeholder(e, os.path.join(folder, e["id"] + ".png"))
    elif what == "refsheets":
        ref = os.path.join(ROOT, "Assets", "Story", "Chapter01", "References")
        j = lambda n: os.path.join(ref, n + ".png")
        ref_sheet([j("ref_protagonist_front"), j("ref_protagonist_threequarter"), j("ref_protagonist_side"), j("ref_protagonist_back"), j("ref_protagonist_head")], j("sheet_protagonist"))
        ref_sheet([j("ref_companion_front"), j("ref_companion_threequarter"), j("ref_companion_side"), j("ref_companion_head")], j("sheet_companion"))
        ref_sheet([j("ref_blaster_side"), j("ref_blaster_threequarter")], j("sheet_blaster"))
