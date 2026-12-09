"""Textures for the ForestEscape level.

1. Mask maps for the downloaded Poly Haven materials (CC0): for every <slug> folder with
   <slug>_arm_2k.jpg (R = ambient occlusion, G = roughness, B = metallic) and <slug>_displacement_2k.jpg,
   writes <slug>_mask_2k.png in the URP layout (R = metallic, G = occlusion, B = height, A = smoothness),
   used by URP terrain layers (height-based blending) and by URP Lit (metallic/smoothness + occlusion).
   The arm and displacement sources are deleted afterwards (pass --keep to keep them).
2. Procedural textures (no licence): grass blade cards (lush and with wild flowers), a seamless water normal
   map, rope, chain-link fence, log end grain and waterfall streaks.

Usage: py -3.13 make_forest_textures.py <Assets/Level/Forest/Textures folder> [--keep]
"""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

root = sys.argv[1]
keep = "--keep" in sys.argv
rng = np.random.default_rng(20261209)
gen = os.path.join(root, "Generated")
os.makedirs(gen, exist_ok=True)

# ---------------------------------------------------------------- 1. mask maps
for slug in sorted(os.listdir(root)):
    folder = os.path.join(root, slug)
    arm = os.path.join(folder, f"{slug}_arm_2k.jpg")
    disp = os.path.join(folder, f"{slug}_displacement_2k.jpg")
    if not os.path.isfile(arm):
        continue
    a = np.asarray(Image.open(arm).convert("RGB")).astype(np.float32) / 255.0
    h = np.asarray(Image.open(disp).convert("L").resize(a.shape[1::-1])).astype(np.float32) / 255.0 if os.path.isfile(disp) else np.full(a.shape[:2], 0.5, np.float32)
    mask = np.stack([a[..., 2], a[..., 0], h, 1.0 - a[..., 1]], axis=-1)
    Image.fromarray((np.clip(mask, 0, 1) * 255).astype(np.uint8), "RGBA").save(os.path.join(folder, f"{slug}_mask_2k.png"))
    print("mask", slug)
    if not keep:
        os.remove(arm)
        if os.path.isfile(disp): os.remove(disp)

# ---------------------------------------------------------------- 2. procedural
def save(img, name):
    img.save(os.path.join(gen, name)); print(name, img.size)

def grass_card(name, flowers, size=1024, blades=420):
    """Grass clump card: many tapered, curved blades rooted along the bottom edge, alpha = blade coverage."""
    ss = 2  # supersample
    W = size * ss
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    for i in range(blades):
        x0 = rng.uniform(0.04, 0.96) * W
        height = rng.uniform(0.45, 0.98) * W
        lean = rng.normal(0, 0.12) * W
        width = rng.uniform(0.006, 0.016) * W
        shade = rng.uniform(0.55, 1.0)
        dry = rng.random() < 0.16
        base = np.array([0.20, 0.33, 0.08]) if not dry else np.array([0.42, 0.40, 0.18])
        tip = np.array([0.46, 0.62, 0.20]) if not dry else np.array([0.70, 0.64, 0.36])
        steps = 18
        left, right = [], []
        for s in range(steps + 1):
            t = s / steps
            x = x0 + lean * t * t
            y = W - height * t
            w = width * (1 - t) ** 0.8 + 0.6
            left.append((x - w, y)); right.append((x + w, y))
        poly = left + right[::-1]
        c = (base * (1 - 0.5) + tip * 0.5) * shade
        d.polygon(poly, fill=tuple(int(v * 255) for v in c) + (255,))
        # lighter rim on one side for a hint of shading
        d.line(right, fill=tuple(int(min(1, v * 1.25) * 255) for v in tip * shade) + (255,), width=max(1, int(width * 0.35)))
    if flowers:
        for i in range(46):
            x = rng.uniform(0.06, 0.94) * W
            y = W - rng.uniform(0.45, 0.85) * W
            d.line([(x, W), (x + rng.normal(0, 0.02) * W, y)], fill=(70, 100, 40, 255), width=int(0.004 * W))
            col = [(250, 250, 245), (250, 215, 70), (170, 120, 230), (240, 120, 160)][rng.integers(0, 4)]
            r = rng.uniform(0.008, 0.016) * W
            for p in range(5):
                ang = p / 5 * math.tau + rng.uniform(0, 1)
                px, py = x + math.cos(ang) * r, y + math.sin(ang) * r
                d.ellipse([px - r * 0.8, py - r * 0.8, px + r * 0.8, py + r * 0.8], fill=col + (255,))
            d.ellipse([x - r * 0.5, y - r * 0.5, x + r * 0.5, y + r * 0.5], fill=(230, 180, 40, 255))
    img = img.resize((size, size), Image.LANCZOS)
    # vertical darkening towards the roots (ambient occlusion)
    arr = np.asarray(img).astype(np.float32)
    ramp = np.linspace(1.0, 0.55, size)[:, None] ** 1.0
    arr[..., :3] *= ramp[..., None] ** 0.0 * np.linspace(1.0, 0.6, size)[:, None, None] ** 0 * 1.0
    yy = np.linspace(0, 1, size)[:, None]
    arr[..., :3] *= (0.55 + 0.45 * (1 - yy))[..., None] ** 0.6
    # bleed colour into transparent texels so mip maps don't darken the blade edges
    rgb = Image.fromarray(np.clip(arr[..., :3], 0, 255).astype(np.uint8), "RGB")
    alpha = Image.fromarray(np.clip(arr[..., 3], 0, 255).astype(np.uint8), "L")
    blurred = rgb.filter(ImageFilter.GaussianBlur(6))
    out = Image.composite(rgb, blurred, alpha)
    out.putalpha(alpha)
    save(out, name)

grass_card("GrassBlades.png", flowers=False)
grass_card("GrassFlowers.png", flowers=True, blades=300)

def tile_noise(n, octaves, persistence=0.5, seed=0):
    """Seamless fractal noise via summed random-phase sine waves on the torus."""
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n] / n
    out = np.zeros((n, n), np.float32)
    amp = 1.0
    for o in range(octaves):
        freq = 2 ** o
        for k in range(6):
            fx, fy = r.integers(-freq * 2, freq * 2 + 1, size=2)
            if fx == 0 and fy == 0: fx = 1
            ph = r.uniform(0, math.tau)
            out += amp * np.sin(math.tau * (fx * x + fy * y) + ph)
        amp *= persistence
    return out

# seamless water normal map: layered directional waves + fine ripples
n = 1024
h = tile_noise(n, 6, 0.55, seed=3) * 1.0 + tile_noise(n, 3, 0.5, seed=7) * 0.6
h = (h - h.min()) / (h.max() - h.min())
gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 3.2
gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 3.2
nz = np.ones_like(h)
l = np.sqrt(gx * gx + gy * gy + nz * nz)
nm = np.stack([-gx / l, gy / l, nz / l], -1) * 0.5 + 0.5
save(Image.fromarray((nm * 255).astype(np.uint8), "RGB"), "WaterNormal.png")

# rope: twisted strands (tileable along U)
W, H = 512, 128
y, x = np.mgrid[0:H, 0:W]
strand = np.sin((x / W * 8 + y / H * 1.0) * math.tau) * 0.5 + 0.5
fiber = tile_noise(512, 5, 0.6, seed=11)[:H, :W]
v = 0.55 + 0.35 * strand ** 1.5 + 0.06 * fiber
rope = np.stack([v * 0.62, v * 0.50, v * 0.33], -1)
rope *= (0.75 + 0.25 * np.sin(y / H * math.pi))[..., None]
save(Image.fromarray(np.clip(rope * 255, 0, 255).astype(np.uint8), "RGB"), "Rope.png")

# chain-link fence: diamond wire mesh with alpha (tileable)
S = 512
img = Image.new("RGBA", (S * 2, S * 2), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
cell = S * 2 // 8
for i in range(-8, 17):
    o = i * cell
    d.line([(o, 0), (o + S * 2, S * 2)], fill=(170, 175, 178, 255), width=7)
    d.line([(o, S * 2), (o + S * 2, 0)], fill=(150, 155, 160, 255), width=7)
img = img.resize((S, S), Image.LANCZOS)
save(img, "ChainLink.png")

# log end grain: growth rings, radial cracks, bark rim
S = 512
y, x = (np.mgrid[0:S, 0:S] - S / 2) / (S / 2)
r = np.sqrt(x * x + y * y)
ang = np.arctan2(y, x)
wob = r + 0.025 * np.sin(ang * 5 + r * 9) + 0.01 * tile_noise(S, 4, 0.5, seed=5) * 0.3
rings = 0.5 + 0.5 * np.sin(wob * 70)
base = np.stack([0.70 - 0.12 * rings, 0.55 - 0.10 * rings, 0.36 - 0.07 * rings], -1)
base *= (1 - 0.25 * r ** 2)[..., None]
crack = (np.abs(np.sin(ang * 3 + 0.4)) < 0.02) & (r > 0.15) & (r < 0.9)
base[crack] *= 0.45
rim = r > 0.9
base[rim] = np.array([0.26, 0.19, 0.13])
save(Image.fromarray(np.clip(base * 255, 0, 255).astype(np.uint8), "RGB"), "LogEndGrain.png")

# waterfall streaks: vertical foam streaks with alpha (tileable vertically)
W, H = 512, 1024
streaks = np.zeros((H, W), np.float32)
for i in range(180):
    cx = rng.uniform(0, W)
    width = rng.uniform(1.5, 9)
    xs = np.arange(W)
    dx = np.minimum(np.abs(xs - cx), W - np.abs(xs - cx))
    prof = np.exp(-(dx / width) ** 2) * rng.uniform(0.3, 1.0)
    phase = rng.uniform(0, math.tau)
    along = 0.6 + 0.4 * np.sin(np.arange(H) / H * math.tau * rng.integers(1, 4) + phase)
    streaks += prof[None, :] * along[:, None]
streaks = np.clip(streaks / streaks.max() * 1.4, 0, 1)
alpha = np.clip(0.35 + 0.65 * streaks, 0, 1)
col = np.stack([0.82 + 0.18 * streaks, 0.90 + 0.10 * streaks, 0.95 + 0.05 * streaks], -1)
rgba = np.concatenate([col, alpha[..., None]], -1)
save(Image.fromarray((rgba * 255).astype(np.uint8), "RGBA"), "WaterfallStreaks.png")
