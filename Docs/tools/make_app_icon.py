"""App icon for UNIT 06 (2026-12-15), made from the game's own robot.

Input : the comic studio's render passes of the robot's head and shoulders (Library/StoryRenders/icon_robot_*),
        made by AppIconSetup (Unity menu Platformer3D > Build > 1. Render App Icon Robot).
Output: Assets/Level/Icon/
          AppIcon_Foreground.png  1024 x 1024 RGBA  adaptive icon foreground (robot cut out, ink outline, "06" tag)
          AppIcon_Background.png  1024 x 1024 RGB   adaptive icon background (pod glow, halftone)
          AppIcon_Legacy.png      1024 x 1024 RGBA  rounded square (older launchers, other platforms)
          AppIcon_Round.png       1024 x 1024 RGBA  circle (round launcher icons)
        and a preview sheet in the scratch folder given as the third argument (optional).

The robot is inked and toned by comic_stylize.py (the same look as the story comics). Android adaptive icons are
108 dp layers of which the launcher shows the middle 72 dp (any mask shape) and guarantees a 66 dp circle: the head
and the tag stay inside that circle (radius 313 px of 1024), the body runs off the bottom where the mask cuts it.

Usage: py -3.13 make_app_icon.py <project root> [preview folder]
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import comic_stylize as cs

S = 1024
SAFE_R = S * 33 / 108          # guaranteed-visible circle radius
VIEW = S * 72 / 108            # visible square of the layer


def rgba(img_f, alpha):
    a = np.clip(alpha, 0, 1)
    return Image.fromarray(np.uint8(np.dstack([np.clip(img_f, 0, 1), a]) * 255), "RGBA")


def robot_cutout(root):
    meta, col, nor, depth, msk = cs.load(root, "icon_robot")
    out, bg, figure, depth = cs.stylize(meta, col, nor, depth, msk, {"palette": "lab", "figure_gain": 1.08, "dots": 0.55, "ink": 1.0})
    H, W, _ = out.shape
    k = W / 2048
    # The visor eyes glow (cyan-white), as in the game.
    for n in ("eyeL", "eyeR"):
        p = cs.px(meta, n, W, H)
        if p:
            out = cs.glow(out, p[0], p[1], 70 * k * 2, (0.35, 0.85, 1.0), 0.35)
            out = cs.glow(out, p[0], p[1], 22 * k * 2, (0.85, 0.97, 1.0), 0.35)
    alpha = (msk[..., 0] > 0.5).astype(np.float32)
    alpha = cs.blur(alpha, 1.0)
    # Sticker outline: a dark ink stroke around the silhouette.
    stroke = cs.maxf(alpha, 25)
    ink = np.array([0.02, 0.025, 0.04])
    img = out * alpha[..., None] + ink * (1 - alpha[..., None])
    a = np.maximum(alpha, stroke)
    return rgba(img, a), meta


def tag06(size):
    """A tilted red '06' tag (the pod number), ink-outlined."""
    font_path = os.path.join(ROOT, "Assets", "Story", "Shared", "Fonts", "Anton-Regular.ttf")
    w, h = int(size * 1.55), size
    im = Image.new("RGBA", (w + 40, h + 40), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([20, 20, 20 + w, 20 + h], radius=int(h * 0.18), fill=(10, 12, 18, 255))
    d.rounded_rectangle([20 + 10, 20 + 10, 20 + w - 10, 20 + h - 10], radius=int(h * 0.14), fill=(214, 30, 36, 255))
    font = ImageFont.truetype(font_path, int(h * 0.78))
    tw = d.textlength("06", font=font)
    d.text((20 + (w - tw) / 2, 20 + h * 0.02), "06", font=font, fill=(250, 248, 245, 255), stroke_width=int(h * 0.03), stroke_fill=(10, 12, 18, 255))
    return im.rotate(-9, resample=Image.BICUBIC, expand=True)


def background():
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    cx, cy = S * 0.5, S * 0.52
    r = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2) / (S * 0.5)
    deep = np.array([0.015, 0.025, 0.05]); mid = np.array([0.05, 0.14, 0.22]); core = np.array([0.12, 0.36, 0.48])
    t = np.clip(r, 0, 1)[..., None]
    img = core * (1 - t) ** 2 + mid * 2 * t * (1 - t) + deep * t ** 2
    # The pod's glowing ring behind the robot.
    ring = np.exp(-((r - 0.62) ** 2) / (2 * 0.03 ** 2))
    img = img + ring[..., None] * np.array([0.25, 0.75, 1.0]) * 0.55
    glow = np.exp(-((r - 0.62) ** 2) / (2 * 0.1 ** 2))
    img = img + glow[..., None] * np.array([0.1, 0.35, 0.5]) * 0.35
    # Halftone dots, fading outwards (the comics' page texture).
    period = 22.0
    u = (xx + yy) / (period * 1.414); v = (xx - yy) / (period * 1.414)
    dist = np.sqrt((u - np.round(u)) ** 2 + (v - np.round(v)) ** 2)
    dots = (dist < 0.22 * np.clip(1.2 - r, 0, 1)).astype(np.float32)
    img = img * (1 - 0.18 * dots[..., None])
    return Image.fromarray(np.uint8(np.clip(img, 0, 1) * 255), "RGB")


def foreground(robot):
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    scale = 0.8
    rs = robot.resize((int(S * scale), int(S * scale)), Image.LANCZOS)
    # Bottom of the render on the bottom of the layer (its cut edge stays outside the visible area).
    x = (S - rs.width) // 2 + int(S * 0.01)
    y = S - rs.height
    fg.alpha_composite(rs, (x, y))
    tag = tag06(int(S * 0.105))
    fg.alpha_composite(tag, (int(S * 0.548), int(S * 0.275)))  # inside the guaranteed circle, over the head's corner
    return fg


def mask_shape(img, shape):
    m = Image.new("L", img.size, 0)
    d = ImageDraw.Draw(m)
    if shape == "circle":
        d.ellipse([0, 0, img.width - 1, img.height - 1], fill=255)
    else:
        d.rounded_rectangle([0, 0, img.width - 1, img.height - 1], radius=int(img.width * 0.2), fill=255)
    out = img.convert("RGBA")
    a = np.asarray(out.getchannel("A"), dtype=np.float32) * (np.asarray(m, dtype=np.float32) / 255)
    out.putalpha(Image.fromarray(np.uint8(a)))
    return out


def visible(full):
    """The part of a 108 dp composite a launcher shows (the middle 72 dp), scaled back to full size."""
    o = int((S - VIEW) / 2)
    return full.crop((o, o, o + int(VIEW), o + int(VIEW))).resize((S, S), Image.LANCZOS)


def main(root, preview_dir=None):
    global ROOT
    ROOT = root
    outdir = os.path.join(root, "Assets", "Level", "Icon")
    os.makedirs(outdir, exist_ok=True)
    robot, meta = robot_cutout(root)
    bg = background()
    fg = foreground(robot)
    bg.save(os.path.join(outdir, "AppIcon_Background.png"))
    fg.save(os.path.join(outdir, "AppIcon_Foreground.png"))
    full = bg.convert("RGBA"); full.alpha_composite(fg)
    view = visible(full)
    mask_shape(view, "rounded").save(os.path.join(outdir, "AppIcon_Legacy.png"))
    mask_shape(view, "circle").save(os.path.join(outdir, "AppIcon_Round.png"))
    print("wrote", outdir)
    if preview_dir:
        sheet = Image.new("RGB", (4 * 270 + 20, 270 + 140), (235, 236, 240))
        for i, (shape, src) in enumerate((("circle", view), ("rounded", view), ("squircle", view), ("layers", full))):
            im = src.copy()
            if shape == "squircle": im = mask_shape(im, "rounded")
            elif shape == "circle": im = mask_shape(im, "circle")
            elif shape == "rounded": im = mask_shape(im.resize((S, S)), "rounded")
            if shape == "layers":
                d = ImageDraw.Draw(im)
                o = (S - VIEW) / 2
                d.rectangle([o, o, o + VIEW, o + VIEW], outline=(255, 255, 0, 255), width=6)
                d.ellipse([S / 2 - SAFE_R, S / 2 - SAFE_R, S / 2 + SAFE_R, S / 2 + SAFE_R], outline=(255, 0, 255, 255), width=6)
            sheet.paste(im.resize((256, 256), Image.LANCZOS), (10 + i * 270, 10), im.resize((256, 256), Image.LANCZOS))
        for j, sz in enumerate((96, 72, 48, 36)):
            small = mask_shape(view, "circle").resize((sz, sz), Image.LANCZOS)
            sheet.paste(small, (20 + j * 130, 280), small)
        sheet.save(os.path.join(preview_dir, "icon_sheet.png"))
        print("preview", os.path.join(preview_dir, "icon_sheet.png"))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None)
