"""Title-screen monitor images: robot schematics (half plating, half machinery) and lab readouts.

Reads the passes rendered by Unity (menu Platformer3D > Title > 1. Render Schematic Passes):
    Library/StoryRenders/title_<view>_<shell|frame>_<color|mask|normal>.png and title_<view>_shell_meta.json
and writes the monitor images to Assets/Level/Title/Screens:
    title_screen_front.png    front view, left half plating / right half endoskeleton, callouts
    title_screen_quarter.png  three-quarter view, same split
    title_screen_head.png     head close-up, same split
    title_screen_roster.png   units 01-06: five lost, the sixth active
    title_screen_data.png     chamber 06 containment readout, log and graphs

Fonts: Anton (SIL OFL, Assets/Story/Shared/Fonts) and Liberation Sans (SIL OFL, TextMesh Pro).
Usage:  py -3.13 make_title_schematics.py <project root>
"""
import json, math, os, random, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1] if len(sys.argv) > 1 else os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
REN = os.path.join(ROOT, "Library", "StoryRenders")
OUT = os.path.join(ROOT, "Assets", "Level", "Title", "Screens")
HEAD_FONT = os.path.join(ROOT, "Assets", "Story", "Shared", "Fonts", "Anton-Regular.ttf")
BODY_FONT = os.path.join(ROOT, "Assets", "TextMesh Pro", "Fonts", "LiberationSans.ttf")

BG = (5, 12, 20)
GRID = (16, 52, 68)
GRID_MAJOR = (26, 84, 104)
CYAN = (90, 228, 255)
CYAN_DIM = (52, 140, 168)
ORANGE = (255, 142, 40)
RED = (255, 76, 72)
TEXT = (196, 240, 255)


def font(path, size):
    return ImageFont.truetype(path, int(size))


def load(name, mode="RGB"):
    return Image.open(os.path.join(REN, name)).convert(mode)


def arr(img):
    return np.asarray(img).astype(np.float32) / 255.0


def to_img(a):
    return Image.fromarray(np.clip(a * 255.0 + 0.5, 0, 255).astype(np.uint8))


def mask_of(name):
    m = arr(load(name))[..., 0] > 0.5
    soft = Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    return arr(soft.convert("L"))


def edges(a, threshold):
    """Edge strength of an image (float HxWxC or HxW), 0..1."""
    if a.ndim == 3:
        a = a[..., :3]
    gx = np.zeros(a.shape[:2], np.float32)
    gy = np.zeros(a.shape[:2], np.float32)
    d = a[:, 1:] - a[:, :-1]
    gx[:, 1:] = np.sqrt((d * d).sum(-1)) if d.ndim == 3 else np.abs(d)
    d = a[1:, :] - a[:-1, :]
    gy[1:, :] = np.sqrt((d * d).sum(-1)) if d.ndim == 3 else np.abs(d)
    e = np.maximum(gx, gy)
    return np.clip((e - threshold) / max(1e-4, threshold), 0, 1)


def background(w, h, cell):
    img = Image.new("RGB", (w, h), BG)
    d = ImageDraw.Draw(img)
    for i, x in enumerate(range(0, w, cell)):
        d.line([(x, 0), (x, h)], fill=GRID_MAJOR if i % 5 == 0 else GRID, width=1)
    for i, y in enumerate(range(0, h, cell)):
        d.line([(0, y), (w, y)], fill=GRID_MAJOR if i % 5 == 0 else GRID, width=1)
    # Soft vignette and a faint central glow.
    a = arr(img)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2)
    a *= np.clip(1.15 - 0.45 * r, 0.35, 1.0)[..., None]
    a += (np.clip(1.0 - r, 0, 1) ** 2 * 0.06)[..., None] * np.array([0.3, 0.8, 1.0], np.float32)
    return a


def corner_brackets(d, w, h, m, l, color, width=3):
    for (x, y, sx, sy) in [(m, m, 1, 1), (w - m, m, -1, 1), (m, h - m, 1, -1), (w - m, h - m, -1, -1)]:
        d.line([(x, y), (x + sx * l, y)], fill=color, width=width)
        d.line([(x, y), (x, y + sy * l)], fill=color, width=width)


def meter(d, x, y, w, h, value, color, segments=12):
    gap = 3
    sw = (w - gap * (segments - 1)) / segments
    for i in range(segments):
        x0 = x + i * (sw + gap)
        on = (i + 0.5) / segments <= value
        d.rectangle([x0, y, x0 + sw, y + h], fill=color if on else (20, 44, 56))


def glow_layer(img, radius, strength):
    """Adds a soft bloom of the bright parts (lines and text) so the screen reads as light."""
    a = arr(img)
    bright = np.clip((a - 0.45) * 1.8, 0, 1)
    blur = arr(to_img(bright).filter(ImageFilter.GaussianBlur(radius)))
    return to_img(np.clip(a + blur * strength, 0, 1))


# ------------------------------------------------------------------------------------------- split views

def split_view(view, size, divider_anchor, labels, header, sub, scale_note, seed):
    """labels: list of (side 'L'/'R', [anchor candidates], title, code)."""
    random.seed(seed)
    meta = json.load(open(os.path.join(REN, f"title_{view}_shell_meta.json")))
    W, H = meta["width"], meta["height"]
    anchors = {k: (v[0] * W, v[1] * H) for k, v in meta["anchors"].items()}

    shell = arr(load(f"title_{view}_shell_color.png"))
    frame = arr(load(f"title_{view}_frame_color.png"))
    shell_n = arr(load(f"title_{view}_shell_normal.png"))
    sm = mask_of(f"title_{view}_shell_mask.png")
    fm = mask_of(f"title_{view}_frame_mask.png")

    cell = max(24, H // 36)
    out = background(W, H, cell)
    div = int(anchors[divider_anchor][0])
    left = np.zeros((H, W), np.float32)
    left[:, :div] = 1.0
    right = 1.0 - left

    cyan = np.array(CYAN, np.float32) / 255.0
    # Exterior half: the robot as it looks, with a cyan rim along its outline.
    outline = edges(sm, 0.08)
    out = out * (1 - sm[..., None] * left[..., None]) + shell * (sm * left)[..., None]
    out += (outline * left * 0.5)[..., None] * cyan

    # Interior half: ghost of the shell (fill, outline, panel lines), then the machinery on top.
    panel = edges(shell_n, 0.12) * sm
    out += (sm * right * 0.07)[..., None] * cyan
    out += (panel * right * 0.32)[..., None] * cyan
    out += (outline * right * 0.95)[..., None] * cyan
    cool = frame * np.array([0.92, 1.0, 1.06], np.float32)
    out = out * (1 - (fm * right)[..., None]) + cool * (fm * right)[..., None]
    out = np.clip(out, 0, 1)

    img = to_img(out)
    d = ImageDraw.Draw(img)
    u = H / 1152.0
    fh = font(HEAD_FONT, 44 * u)
    fb = font(BODY_FONT, 22 * u)
    fs = font(BODY_FONT, 17 * u)
    fl = font(HEAD_FONT, 26 * u)

    # Divider: the cut between plating and machinery.
    ys, xs = np.nonzero(sm > 0.5)
    top, bottom = (int(ys.min()), int(ys.max())) if len(ys) else (int(H * 0.1), int(H * 0.9))
    d.line([(div, top - 60 * u), (div, bottom + 40 * u)], fill=CYAN, width=max(2, int(3 * u)))
    for yy in range(int(top - 60 * u), int(bottom + 40 * u), int(24 * u)):
        d.line([(div - 6 * u, yy), (div + 6 * u, yy)], fill=CYAN_DIM, width=1)
    d.text((div - 14 * u, top - 70 * u), "EXTERIOR", font=fl, fill=TEXT, anchor="rs")
    d.text((div + 14 * u, top - 70 * u), "INTERIOR", font=fl, fill=CYAN, anchor="ls")

    # Height dimension from the ground anchor to the top of the shell.
    if "ground" in anchors and "bone_HeadTop_End" in anchors:
        gy = anchors["ground"][1]
        ppm = (gy - anchors["bone_HeadTop_End"][1]) / 1.468  # HeadTop_End stands 1.468 m above the feet
        if ppm > 1 and gy < H:
            x = W * 0.035
            d.line([(x, top), (x, gy)], fill=CYAN_DIM, width=2)
            for yy in (top, gy):
                d.line([(x - 12 * u, yy), (x + 12 * u, yy)], fill=CYAN_DIM, width=2)
            d.text((x, gy + 12 * u), f"H {(gy - top) / ppm:.2f} m", font=fs, fill=TEXT, anchor="lt")

    # Callouts.
    placed = {"L": [], "R": []}
    for side, candidates, title, code in labels:
        point = None
        for c in candidates:
            if c in anchors:
                x, y = anchors[c]
                if (side == "L" and x < div - 8) or (side == "R" and x > div + 8):
                    point = (x, y)
                    break
        if point is None:
            continue
        x, y = point
        col_x = W * (0.065 if side == "L" else 0.95)
        ly = y
        for py in placed[side]:
            if abs(ly - py) < 70 * u:
                ly = py + 70 * u
        placed[side].append(ly)
        sgn = -1 if side == "L" else 1
        kink = (x + sgn * 40 * u, ly)
        d.ellipse([x - 9 * u, y - 9 * u, x + 9 * u, y + 9 * u], outline=ORANGE if side == "R" else CYAN, width=max(2, int(2 * u)))
        d.ellipse([x - 3 * u, y - 3 * u, x + 3 * u, y + 3 * u], fill=ORANGE if side == "R" else CYAN)
        anchor = "ls" if side == "L" else "rs"
        tx = col_x
        # A dark plate behind the text keeps it legible where it crosses the robot.
        b1 = d.textbbox((tx, ly - 6 * u), title, font=fb, anchor=anchor)
        b2 = d.textbbox((tx, ly + 6 * u), code, font=fs, anchor="lt" if side == "L" else "rt")
        pad = 6 * u
        plate = [min(b1[0], b2[0]) - pad, b1[1] - pad, max(b1[2], b2[2]) + pad, b2[3] + pad]
        end_x = plate[2] if side == "L" else plate[0]
        d.line([(x, y), kink, (end_x, ly)], fill=CYAN_DIM, width=max(1, int(2 * u)))
        d.rectangle(plate, fill=BG, outline=(30, 70, 86))
        d.text((tx, ly - 6 * u), title, font=fb, fill=TEXT, anchor=anchor)
        d.text((tx, ly + 6 * u), code, font=fs, fill=CYAN_DIM, anchor="lt" if side == "L" else "rt")

    # Header, footer, frame.
    m = int(28 * u)
    corner_brackets(d, W, H, m, int(60 * u), CYAN, max(2, int(3 * u)))
    d.text((m + 20 * u, m + 14 * u), header, font=fh, fill=TEXT, anchor="lt")
    d.text((m + 22 * u, m + 70 * u), sub, font=fb, fill=CYAN_DIM, anchor="lt")
    d.text((W - m - 20 * u, m + 20 * u), scale_note, font=fb, fill=CYAN_DIM, anchor="rt")
    d.text((W - m - 20 * u, m + 50 * u), f"REF {random.randint(1000, 9999)}-{random.choice('ABCDEFG')}{random.randint(10, 99)}", font=fs, fill=CYAN_DIM, anchor="rt")
    fy = H - m - 44 * u
    d.text((m + 20 * u, fy - 4 * u), "PLATING INTEGRITY", font=fs, fill=CYAN_DIM, anchor="lb")
    meter(d, m + 20 * u, fy, 260 * u, 16 * u, 0.82, CYAN)
    d.text((m + 300 * u, fy - 4 * u), "CORE OUTPUT", font=fs, fill=CYAN_DIM, anchor="lb")
    meter(d, m + 300 * u, fy, 200 * u, 16 * u, 0.64, ORANGE)
    d.text((W - m - 20 * u, fy + 16 * u), "STATUS: ACTIVE", font=fl, fill=ORANGE, anchor="rb")
    return glow_layer(img, 3 * u, 0.55)


# ------------------------------------------------------------------------------------------- roster

def roster(size):
    W, H = size
    out = background(W, H, max(24, H // 36))
    sm = mask_of("title_front_shell_mask.png")
    ys, xs = np.nonzero(sm > 0.5)
    crop = sm[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    sil = Image.fromarray((crop * 255).astype(np.uint8))
    img = to_img(out)
    d = ImageDraw.Draw(img)
    u = H / 1152.0
    fh, fb, fs, fl = font(HEAD_FONT, 48 * u), font(BODY_FONT, 24 * u), font(BODY_FONT, 18 * u), font(HEAD_FONT, 34 * u)
    m = int(28 * u)
    corner_brackets(d, W, H, m, int(60 * u), CYAN, max(2, int(3 * u)))
    d.text((m + 20 * u, m + 14 * u), "UNITS 01 - 06", font=fh, fill=TEXT, anchor="lt")
    d.text((m + 22 * u, m + 76 * u), "CONTAINMENT ROSTER  //  LAST SYNC 02:14:11", font=fb, fill=CYAN_DIM, anchor="lt")

    cw, ch = (W - 2 * m - 80 * u) / 3, (H - 260 * u) / 2
    sh = int(ch * 0.62)
    sw = int(sil.width * sh / sil.height)
    if sw > cw * 0.9:
        sw = int(cw * 0.9)
        sh = int(sil.height * sw / sil.width)
    small = sil.resize((sw, sh), Image.LANCZOS)
    small_edge = small.filter(ImageFilter.FIND_EDGES).point(lambda v: 255 if v > 40 else 0)
    for i in range(6):
        cx = m + 40 * u + cw * (i % 3) + cw / 2
        cy = 170 * u + ch * (i // 3)
        box = [cx - cw / 2 + 12 * u, cy, cx + cw / 2 - 12 * u, cy + ch - 20 * u]
        active = i == 5
        d.rectangle(box, outline=CYAN if active else (40, 72, 86), width=max(2, int(3 * u if active else 2 * u)))
        px, py = int(cx - sw / 2), int(cy + 26 * u)
        if active:
            fill = Image.new("RGB", small.size, (40, 150, 190))
            img.paste(fill, (px, py), small)
            img.paste(Image.new("RGB", small.size, CYAN), (px, py), small_edge)
        else:
            img.paste(Image.new("RGB", small.size, (60, 88, 100)), (px, py), small_edge)
            d.line([(px, py + sh), (px + sw, py)], fill=RED, width=max(2, int(3 * u)))
        d.text((box[0] + 14 * u, box[3] - 44 * u), f"UNIT {i + 1:02d}", font=fl, fill=TEXT if active else (120, 150, 160), anchor="ls")
        d.text((box[0] + 14 * u, box[3] - 14 * u), "ACTIVE - POD BREACHED" if active else "SIGNAL LOST", font=fs,
               fill=ORANGE if active else RED, anchor="ls")
    return glow_layer(img, 3 * u, 0.5)


# ------------------------------------------------------------------------------------------- data

def readout(size, seed):
    random.seed(seed)
    W, H = size
    img = to_img(background(W, H, max(24, H // 36)))
    d = ImageDraw.Draw(img)
    u = H / 1152.0
    fh, fb, fs, fl = font(HEAD_FONT, 48 * u), font(BODY_FONT, 26 * u), font(BODY_FONT, 20 * u), font(HEAD_FONT, 64 * u)
    m = int(28 * u)
    corner_brackets(d, W, H, m, int(60 * u), RED, max(2, int(3 * u)))
    d.text((m + 20 * u, m + 14 * u), "CHAMBER 06", font=fh, fill=TEXT, anchor="lt")
    d.text((m + 22 * u, m + 76 * u), "LIFE-SUPPORT POD  //  SECTOR C", font=fb, fill=CYAN_DIM, anchor="lt")

    # Pod diagram (top view): a ring with the broken arc in red.
    cx, cy, r = W * 0.25, H * 0.48, H * 0.2
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=CYAN_DIM, width=max(2, int(3 * u)))
    d.arc([cx - r, cy - r, cx + r, cy + r], 200, 290, fill=RED, width=max(4, int(8 * u)))
    d.ellipse([cx - r * 0.55, cy - r * 0.55, cx + r * 0.55, cy + r * 0.55], outline=(40, 72, 86), width=2)
    for k in range(7):
        a = math.radians(205 + k * 13 + random.uniform(-4, 4))
        p0 = (cx + math.cos(a) * r, cy + math.sin(a) * r)
        p1 = (cx + math.cos(a) * (r + random.uniform(20, 60) * u), cy + math.sin(a) * (r + random.uniform(20, 60) * u))
        d.line([p0, p1], fill=RED, width=max(1, int(2 * u)))
    d.text((cx, cy), "EMPTY", font=fb, fill=RED, anchor="mm")
    d.text((cx, cy + r + 50 * u), "SEAL INTEGRITY  0%", font=fl, fill=RED, anchor="mt")

    # Graphs: pressure collapse and a flat-lined containment field.
    gx, gw = W * 0.5, W * 0.44
    for gi, (title, fn, col) in enumerate([
        ("POD PRESSURE", lambda t: 0.75 - (0.7 if t > 0.62 else 0) * min(1, (t - 0.62) * 8 if t > 0.62 else 0) + 0.03 * math.sin(t * 60), CYAN),
        ("FIELD STRENGTH", lambda t: (0.55 + 0.25 * math.sin(t * 25) * math.exp(-t * 2)) * (1 if t < 0.6 else 0.05), ORANGE),
    ]):
        gy, gh = H * (0.2 + gi * 0.3), H * 0.2
        d.rectangle([gx, gy, gx + gw, gy + gh], outline=(40, 72, 86), width=2)
        for k in range(1, 4):
            d.line([(gx, gy + gh * k / 4), (gx + gw, gy + gh * k / 4)], fill=GRID, width=1)
        pts = [(gx + gw * t / 200, gy + gh * (1 - fn(t / 200))) for t in range(201)]
        d.line(pts, fill=col, width=max(2, int(3 * u)))
        d.text((gx, gy - 8 * u), title, font=fs, fill=CYAN_DIM, anchor="lb")

    # Event log.
    log = [("02:14:07", "POD 06 PRESSURE DROP", CYAN), ("02:14:09", "GLASS FAILURE DETECTED", ORANGE),
           ("02:14:09", "UNAUTHORIZED MOVEMENT", ORANGE), ("02:14:11", "CONTAINMENT FAILURE", RED),
           ("02:14:12", "SECURITY DISPATCHED", RED), ("02:14:40", "SIGNAL: UNIT 06 MOVING", CYAN)]
    ly = H * 0.8
    for i, (t, msg, col) in enumerate(log):
        y = ly + i * 30 * u - 60 * u
        d.text((gx, y), f"> {t}", font=fs, fill=CYAN_DIM, anchor="ls")
        d.text((gx + 130 * u, y), msg, font=fs, fill=col, anchor="ls")
    d.rectangle([m + 20 * u, H - m - 70 * u, W * 0.45, H - m - 20 * u], fill=(90, 16, 18))
    d.text(((m + 20 * u + W * 0.45) / 2, H - m - 45 * u), "CONTAINMENT FAILURE", font=fb, fill=(255, 210, 200), anchor="mm")
    return glow_layer(img, 3 * u, 0.5)


def main():
    os.makedirs(OUT, exist_ok=True)
    jobs = {
        "title_screen_front.png": lambda: split_view(
            "front", None, "bone_Hips",
            [("L", ["bone_LeftEar", "bone_RightEar"], "ANTENNA", "A-01  RECEIVER"),
             ("L", ["visor"], "OPTIC VISOR", "A-02  POLYMER"),
             ("L", ["bone_RightArm", "bone_LeftArm"], "SHOULDER PLATE", "A-03  ALLOY"),
             ("L", ["bone_RightHand", "bone_LeftHand"], "MANIPULATOR", "A-04  3-DIGIT"),
             ("L", ["bone_RightFoot", "bone_LeftFoot"], "STABILISER", "A-05"),
             ("R", ["eyeL", "eyeR"], "OPTIC BOARD", "B-01  DUAL SENSOR"),
             ("R", ["core"], "POWER CORE", "B-02  SEALED CELL"),
             ("R", ["bone_LeftForeArm", "bone_RightForeArm"], "ELBOW SERVO", "B-03  12 NM"),
             ("R", ["bone_LeftLeg", "bone_RightLeg"], "KNEE ACTUATOR", "B-04  HYDRAULIC"),
             ("R", ["bone_LeftFoot", "bone_RightFoot"], "ANKLE SERVO", "B-05")],
            "UNIT 06  //  STRUCTURAL SCAN", "FRONT ELEVATION  -  EXTERIOR / INTERIOR", "SCALE 1:8", 6),
        "title_screen_quarter.png": lambda: split_view(
            "quarter", None, "bone_Hips",
            [("L", ["visor"], "VISOR HOUSING", "A-11"),
             ("L", ["bone_RightArm", "bone_LeftArm"], "ALLOY SHELL", "A-12  2.4 MM"),
             ("L", ["bone_RightUpLeg", "bone_LeftUpLeg"], "HIP COWLING", "A-13"),
             ("R", ["bone_Spine1"], "SPINAL COLUMN", "B-11  8 SEGMENTS"),
             ("R", ["core"], "POWER CORE", "B-12"),
             ("R", ["bone_LeftArm", "bone_RightArm"], "SHOULDER SERVO", "B-13"),
             ("R", ["bone_LeftUpLeg", "bone_RightUpLeg"], "HIP DRIVE", "B-14  TWIN MOTOR")],
            "UNIT 06  //  STRUCTURAL SCAN", "THREE-QUARTER VIEW", "SCALE 1:8", 7),
        "title_screen_head.png": lambda: split_view(
            "head", None, "visor",
            [("L", ["bone_RightEar", "bone_LeftEar"], "ANTENNA HOUSING", "C-01"),
             ("L", ["eyeR", "eyeL"], "VISOR GLASS", "C-02  SHATTERPROOF"),
             ("L", ["bone_Neck"], "COLLAR", "C-03"),
             ("R", ["eyeL", "eyeR"], "OPTIC ARRAY", "D-01  LOW-LIGHT"),
             ("R", ["bone_LeftEar", "bone_RightEar"], "ANTENNA SERVO", "D-02"),
             ("R", ["bone_Head"], "LOGIC CORE", "D-03"),
             ("R", ["bone_Neck"], "NECK ACTUATOR", "D-04")],
            "UNIT 06  //  CRANIAL SCAN", "HEAD ASSEMBLY", "SCALE 1:3", 8),
        "title_screen_roster.png": lambda: roster((1536, 1152)),
        "title_screen_data.png": lambda: readout((1536, 1152), 9),
    }
    only = set(sys.argv[2:])
    for name, job in jobs.items():
        if only and name not in only:
            continue
        img = job()
        img.save(os.path.join(OUT, name))
        print(f"wrote {name} {img.size[0]}x{img.size[1]}")


if __name__ == "__main__":
    main()
