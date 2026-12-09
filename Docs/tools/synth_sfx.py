"""Procedural sound effects for Platformer3D (robot player, robot walkers, energy barriers, escape ending).
Everything is synthesised from oscillators, noise and simple filters, so the sounds carry no licence.
Usage: py -3.13 synth_sfx.py <output folder>          (all sounds)
       py -3.13 synth_sfx.py <output folder> gun      (only the blaster sounds: laser shot, laser impact, mode switch)
       py -3.13 synth_sfx.py <output folder> bat      (only the bat enemy: flap, screech, swoop, land, bite, hurt, death)
       py -3.13 synth_sfx.py <output folder> turret   (only the cannon turret: lock-on, fire, shell explosion, reload, hurt, death)
       py -3.13 synth_sfx.py <output folder> forest   (ForestEscape ambience: river, wind, distant lab alarm, cave drone, cave ending swell)
"""
import math, os, sys, wave
import numpy as np

SR = 44100
rng = np.random.default_rng(1234)

# ------------------------------------------------------------------ helpers
def t_axis(dur): return np.arange(int(SR * dur)) / SR

def osc_sine(freq):
    """freq: array (Hz per sample) -> sine with continuous phase."""
    return np.sin(2 * np.pi * np.cumsum(freq) / SR)

def osc_saw(freq):
    ph = np.cumsum(freq) / SR
    return 2.0 * (ph - np.floor(ph + 0.5))

def osc_square(freq, duty=0.5):
    ph = np.cumsum(freq) / SR
    return np.where((ph % 1.0) < duty, 1.0, -1.0)

def sweep(f0, f1, n, curve="exp"):
    x = np.linspace(0, 1, n)
    if curve == "exp": return f0 * (f1 / f0) ** x
    return f0 + (f1 - f0) * x

def env_exp(n, tau, attack=0.002):
    t = np.arange(n) / SR
    a = np.clip(t / max(attack, 1e-5), 0, 1)
    return a * np.exp(-t / tau)

def env_ad(n, attack, release_curve=2.0):
    x = np.linspace(0, 1, n)
    a = np.clip(x / max(attack, 1e-5), 0, 1)
    return a * (1 - x) ** release_curve

def one_pole_lp(x, cutoff):
    """cutoff: scalar or per-sample array (Hz)."""
    c = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = np.exp(-2 * np.pi * c / SR)
    y = np.empty_like(x); s = 0.0
    for i in range(len(x)):
        s = (1 - a[i]) * x[i] + a[i] * s
        y[i] = s
    return y

def one_pole_hp(x, cutoff):
    return x - one_pole_lp(x, cutoff)

def bandpass(x, center, q=2.0):
    """RBJ band-pass (constant peak gain); center may vary per sample."""
    c = np.broadcast_to(np.asarray(center, dtype=float), x.shape)
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    for i in range(len(x)):
        w0 = 2 * np.pi * min(c[i], SR * 0.45) / SR
        alpha = math.sin(w0) / (2 * q)
        cw = math.cos(w0)
        b0, b2 = alpha, -alpha
        a0, a1, a2 = 1 + alpha, -2 * cw, 1 - alpha
        yi = (b0 * x[i] + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1 = x1, x[i]
        y2, y1 = y1, yi
        y[i] = yi
    return y

def noise(n): return rng.uniform(-1, 1, n)

def crackle(n, density, decay=0.002):
    """Sparse random clicks (electrical crackle). density: clicks per second (scalar or array)."""
    d = np.broadcast_to(np.asarray(density, dtype=float), (n,))
    out = np.zeros(n)
    k = int(decay * SR * 6)
    shape = np.exp(-np.arange(k) / (decay * SR)) * rng.uniform(-1, 1, k)
    for i in range(n):
        if rng.random() < d[i] / SR:
            end = min(n, i + k)
            out[i:end] += shape[: end - i] * rng.uniform(0.3, 1.0)
    return out

def modal(n, f0, ratios, decays, amps, detune=0.01):
    """Inharmonic struck-metal partials."""
    t = np.arange(n) / SR
    out = np.zeros(n)
    for r, d, a in zip(ratios, decays, amps):
        f = f0 * r * (1 + rng.uniform(-detune, detune))
        out += a * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-t / d)
    return out

PLATE = [1.0, 1.59, 2.14, 2.30, 2.65, 2.92, 3.16, 3.50, 4.06, 4.83]

def thump(n, f0, f1, tau):
    return osc_sine(sweep(f0, f1, n)) * env_exp(n, tau, 0.001)

def pad(x, total_n):
    out = np.zeros(total_n); out[: len(x)] = x[:total_n]; return out

def fade(x, fade_in=0.002, fade_out=0.01):
    n = len(x); a = int(fade_in * SR); b = int(fade_out * SR)
    if a > 0: x[:a] *= np.linspace(0, 1, a)
    if b > 0: x[n - b:] *= np.linspace(1, 0, b)
    return x

def finish(x, peak_db=-1.0, drive=1.0, fade_out=0.01):
    if drive != 1.0: x = np.tanh(x * drive) / np.tanh(drive)
    x = x - np.mean(x)
    m = np.max(np.abs(x)) or 1.0
    x = x / m * (10 ** (peak_db / 20))
    return fade(x, 0.001, fade_out)

def loopify(x, loop_n, xfade_n):
    """x has loop_n + xfade_n samples; crossfade the tail into the head for a seamless loop."""
    head = x[:xfade_n].copy(); tail = x[loop_n: loop_n + xfade_n]
    w = np.linspace(0, 1, xfade_n)
    out = x[:loop_n].copy()
    out[:xfade_n] = head * w + tail * (1 - w)
    return out

def room(x, mix=0.15, size=0.035):
    """Tiny feedback-comb room so impacts sit in a metal hall."""
    out = x.copy()
    for d, g in [(size, 0.5), (size * 1.37, 0.4), (size * 1.77, 0.3)]:
        k = int(d * SR); buf = np.zeros(len(x) + k * 8); buf[: len(x)] = x
        for rep in range(1, 8):
            buf[k * rep: k * rep + len(x)] += x * (g ** rep)
        out += mix * buf[: len(x)]
    return out

def write(folder, name, x):
    path = os.path.join(folder, name + ".wav")
    data = np.int16(np.clip(x, -1, 1) * 32767)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes(data.tobytes())
    print(f"{name}.wav  {len(x) / SR:.2f}s")

# ------------------------------------------------------------------ sounds
def jump(v):
    n = int(0.22 * SR)
    servo = osc_saw(sweep(150 + 15 * v, 430 + 30 * v, n)) * env_ad(n, 0.05, 3)
    servo = bandpass(servo, sweep(500, 1400, n), 1.5) * 0.8
    puff = one_pole_hp(noise(n), 900) * env_exp(n, 0.05, 0.003) * 0.6
    return finish(servo + puff + thump(n, 180, 90, 0.04) * 0.4, -3)

def swing(step):
    dur = [0.2, 0.24, 0.3][step]
    n = int(dur * SR)
    lo, hi = [(700, 2600), (500, 2200), (300, 1600)][step]
    x = np.linspace(0, 1, n)
    centre = lo + (hi - lo) * np.sin(np.pi * np.clip(x * 1.1, 0, 1))
    whoosh = bandpass(noise(n), centre, 1.2) * np.sin(np.pi * x) ** 1.5
    whine = osc_saw(sweep(260 - 40 * step, 520 - 80 * step, n)) * env_ad(n, 0.2, 2) * 0.12
    whine = one_pole_lp(whine, 2500)
    return finish(whoosh + whine, -4)

def hit(weight, v):
    """weight 0 light, 1 medium, 2 heavy."""
    dur = [0.28, 0.42, 0.7][weight]
    n = int(dur * SR)
    f0 = [950, 620, 360][weight] * (1 + 0.05 * (v - 0.5))
    decays = [d * [0.10, 0.16, 0.30][weight] for d in [1.0, 0.8, 0.6, 0.55, 0.45, 0.4, 0.35, 0.3, 0.25, 0.2]]
    amps = [1.0, 0.7, 0.6, 0.5, 0.45, 0.35, 0.3, 0.25, 0.2, 0.15]
    metal = modal(n, f0, PLATE, decays, amps)
    click = one_pole_hp(noise(n), 2500) * env_exp(n, 0.004, 0.0005) * 1.2
    body = thump(n, [220, 160, 110][weight], [120, 80, 45][weight], [0.03, 0.06, 0.12][weight]) * [0.6, 1.0, 1.6][weight]
    crunch = one_pole_lp(noise(n), 3000) * env_exp(n, [0.01, 0.02, 0.05][weight]) * [0.3, 0.5, 0.9][weight]
    x = metal * 0.55 + click + body + crunch
    if weight == 2: x = room(x, 0.12)
    return finish(x, -1, drive=[1.0, 1.5, 2.2][weight])

def player_damage(v):
    n = int(0.4 * SR)
    clang = modal(n, 520 + 40 * v, PLATE, [0.12 * d for d in [1, .8, .6, .5, .4, .35, .3, .25, .2, .15]], [1, .6, .5, .4, .35, .3, .25, .2, .15, .1]) * 0.5
    f = np.where(np.arange(n) < int(0.12 * SR), 560.0, 280.0)
    buzz = osc_square(f, 0.4) * env_ad(n, 0.01, 1.5) * 0.35
    buzz = one_pole_lp(buzz, 2200)
    return finish(clang + buzz + thump(n, 200, 90, 0.05) * 0.6, -2, drive=1.4)

def player_death():
    n = int(1.3 * SR)
    f = sweep(320, 35, n)
    tone = one_pole_lp(osc_saw(f), sweep(3000, 200, n)) * env_ad(n, 0.02, 1.2)
    spark = bandpass(crackle(n, sweep(60, 5, n)), 3000, 1.0) * 0.6
    clunk = pad(np.zeros(int(1.0 * SR)), n)
    k = int(0.35 * SR); clunk[int(1.0 * SR) - 1:] = 0
    tail = np.zeros(n); start = int(0.95 * SR)
    tail[start:] = (modal(n - start, 180, PLATE[:6], [0.12] * 6, [1, .6, .5, .4, .3, .2]) + thump(n - start, 110, 50, 0.1)) * 0.7
    return finish(tone + spark + tail, -2, drive=1.3, fade_out=0.05)

def land(hard, v):
    dur = 0.5 if hard else 0.2
    n = int(dur * SR)
    if hard:
        x = thump(n, 95, 38, 0.16) * 1.6 + modal(n, 300 + 30 * v, PLATE, [0.25 * d for d in [1, .8, .6, .5, .4, .35, .3, .25, .2, .15]], [1, .7, .6, .5, .4, .35, .3, .25, .2, .15]) * 0.45
        x += one_pole_lp(noise(n), 1500) * env_exp(n, 0.06) * 0.7
        x = room(x, 0.1)
        return finish(x, -1, drive=2.0)
    x = thump(n, 140, 70, 0.05) + modal(n, 1300 + 100 * v, PLATE[:6], [0.03] * 6, [1, .6, .5, .4, .3, .2]) * 0.3
    x += one_pole_hp(noise(n), 1200) * env_exp(n, 0.02) * 0.25
    return finish(x, -4)

def hover_loop():
    loop_s, xf = 2.0, 0.25
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    hum = one_pole_lp(osc_saw(np.full(n, 82.5)), 500) * 0.35
    hum += np.sin(2 * np.pi * 165 * t) * 0.12
    lfo = 0.75 + 0.25 * np.sin(2 * np.pi * 4.0 * t)
    air = bandpass(noise(n), 900, 0.8) * lfo * 0.9
    air += one_pole_hp(noise(n), 3500) * 0.05
    x = loopify(hum + air, int(loop_s * SR), int(xf * SR))
    x = x / np.max(np.abs(x)) * 10 ** (-3 / 20)
    return x

def enemy_step(v):
    n = int(0.09 * SR)
    tick = modal(n, 1700 + 250 * v, PLATE[:6], [0.02, 0.016, 0.012, 0.01, 0.008, 0.006], [1, .6, .5, .4, .3, .2])
    knock = thump(n, 240, 140, 0.02) * 0.6
    servo = bandpass(noise(n), 2500, 3) * env_exp(n, 0.015) * 0.3
    return finish(tick * 0.6 + knock + servo, -6)

def enemy_attack(v):
    n = int(0.26 * SR)
    x = np.linspace(0, 1, n)
    carrier = osc_saw(sweep(190 + 30 * v, 90, n))
    gate = (np.sin(2 * np.pi * 55 * np.arange(n) / SR) > 0).astype(float) * 0.6 + 0.4
    zap = bandpass(carrier * gate + noise(n) * 0.5, sweep(2200, 900, n), 1.2) * env_ad(n, 0.01, 1.3)
    bite = modal(n, 1100 + 100 * v, PLATE[:5], [0.04] * 5, [1, .6, .5, .4, .3]) * 0.35
    return finish(zap + bite + crackle(n, 120) * 0.25, -2, drive=1.6)

def enemy_death():
    n = int(1.0 * SR)
    whine = osc_saw(sweep(900, 80, n)) * env_ad(n, 0.01, 1.4)
    whine = one_pole_lp(whine, sweep(4000, 300, n)) * 0.6
    spark = bandpass(crackle(n, sweep(200, 10, n)), 3500, 1.0) * 0.7
    boom = one_pole_lp(noise(n), 800) * env_exp(n, 0.12, 0.002) * 0.8 + thump(n, 120, 40, 0.15) * 0.9
    return finish(whine + spark + boom, -1, drive=1.5, fade_out=0.05)

def barrier_raise():
    n = int(0.95 * SR)
    f = sweep(90, 700, n)
    rise = one_pole_lp(osc_saw(f), sweep(600, 5000, n)) * env_ad(n, 0.6, 0.6) * 0.5
    riser = bandpass(noise(n), sweep(300, 4000, n), 2.0) * np.linspace(0.1, 1, n) ** 2 * 0.6
    t = np.arange(n) / SR
    shimmer = (np.sin(2 * np.pi * 2400 * t) + np.sin(2 * np.pi * 3100 * t)) * 0.08 * (0.5 + 0.5 * np.sin(2 * np.pi * 22 * t)) * np.linspace(0, 1, n)
    end = np.zeros(n); s = int(0.7 * SR)
    end[s:] = thump(n - s, 160, 70, 0.1) * 0.9
    return finish(rise + riser + shimmer + end, -2, drive=1.2, fade_out=0.04)

def barrier_hum():
    loop_s, xf = 2.0, 0.25
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    x = 0.5 * np.sin(2 * np.pi * 75 * t) + 0.3 * np.sin(2 * np.pi * 150.5 * t) + 0.18 * np.sin(2 * np.pi * 225 * t)
    x += 0.1 * one_pole_lp(osc_saw(np.full(n, 75.0)), 900)
    x *= 0.85 + 0.15 * np.sin(2 * np.pi * 1.0 * t)
    x += np.sin(2 * np.pi * 1500 * t) * 0.03 * (0.5 + 0.5 * np.sin(2 * np.pi * 2.0 * t))
    x += bandpass(crackle(n, 6), 3000, 1.0) * 0.12
    x = loopify(x, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-3 / 20)

def barrier_dissipate():
    n = int(1.15 * SR)
    fall = one_pole_lp(osc_saw(sweep(700, 55, n)), sweep(5000, 300, n)) * env_ad(n, 0.01, 1.2) * 0.5
    sp = bandpass(crackle(n, sweep(400, 8, n)), 3200, 1.0) * 0.8
    whoosh = bandpass(noise(n), sweep(3000, 300, n), 1.5) * env_ad(n, 0.05, 1.5) * 0.6
    return finish(fall + sp + whoosh, -2, drive=1.2, fade_out=0.06)

PAD = [220.0, 277.25, 329.5, 440.0, 554.5]

def escape_loop():
    loop_s, xf = 4.0, 0.4
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    x = np.zeros(n)
    for i, f in enumerate(PAD):
        x += np.sin(2 * np.pi * f * t) * (0.25 / (1 + i * 0.4)) * (0.8 + 0.2 * np.sin(2 * np.pi * 0.25 * (i + 1) * t))
    wind = bandpass(noise(n), 2500, 0.7) * 0.25 * (0.7 + 0.3 * np.sin(2 * np.pi * 0.5 * t))
    x = loopify(x + wind, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-4 / 20)

def escape_swell():
    n = int(3.0 * SR)
    t = np.arange(n) / SR
    rise = np.linspace(0, 1, n) ** 2.2
    x = np.zeros(n)
    for i, f in enumerate(PAD + [880.0, 1108.75, 1318.5, 1760.0]):
        x += np.sin(2 * np.pi * f * t) * (0.3 / (1 + i * 0.3))
    x *= rise
    x += bandpass(noise(n), sweep(400, 6000, n), 1.0) * rise * 0.6
    return finish(x, -1, fade_out=0.3)

def ui_prompt():
    n = int(0.16 * SR)
    f = np.where(np.arange(n) < int(0.06 * SR), 880.0, 1320.0)
    x = osc_sine(f) * env_ad(n, 0.02, 2.5)
    return finish(x, -9)

def laser_shot(v):
    """Short bright 'pew': a fast downward square/saw chirp with a zap of noise, no long tail."""
    n = int(0.16 * SR)
    f = sweep(2400 + 300 * v, 520 + 60 * v, n)
    tone = (osc_square(f, 0.35) * 0.6 + osc_saw(f * 1.5) * 0.4) * env_exp(n, 0.045, 0.001)
    tone = one_pole_lp(tone, 6000)
    zap = one_pole_hp(noise(n), 4000) * env_exp(n, 0.012, 0.0005) * 0.5
    body = thump(n, 300, 120, 0.02) * 0.35
    return finish(tone + zap + body, -4)

def laser_impact(v):
    """Small electric crack where a bolt hits: crackle + short high ring."""
    n = int(0.22 * SR)
    crack = crackle(n, 900, 0.0015) * env_exp(n, 0.05) * 0.9
    ring = osc_sine(sweep(1900 + 200 * v, 1300, n)) * env_exp(n, 0.04, 0.001) * 0.35
    pop = thump(n, 260, 90, 0.025) * 0.5
    return finish(crack + ring + pop, -5)

def mode_switch(to_gun):
    """Mechanical click + rising (gun) or falling (punch) servo blip."""
    n = int(0.2 * SR)
    click = one_pole_hp(noise(n), 3000) * env_exp(n, 0.006, 0.0005)
    f = sweep(500, 1100, n) if to_gun else sweep(900, 450, n)
    servo = bandpass(osc_saw(f), 1200, 1.5) * env_ad(n, 0.1, 3) * 0.6
    return finish(click + servo, -8)

# ------------------------------------------------------------------ bat enemy
def chirp(n, f0, f1, vibrato=0.0, rate=40.0):
    """One bat chirp: a falling sine with its 2nd harmonic, optional fast vibrato, raspy edge."""
    f = sweep(f0, f1, n)
    if vibrato: f = f * (1 + vibrato * np.sin(2 * np.pi * rate * np.arange(n) / SR))
    tone = osc_sine(f) + 0.35 * osc_sine(f * 2) + 0.12 * osc_sine(f * 3)
    rasp = bandpass(noise(n), f, 6) * 0.5
    return (tone + rasp) * env_ad(n, 0.08, 1.6)

def bat_flap(v):
    """Leathery wing beat: a short band of noise with a soft low push."""
    n = int(0.15 * SR)
    air = bandpass(noise(n), 620 + 160 * v, 1.1) * env_ad(n, 0.12, 2.2)
    leather = bandpass(noise(n), 2300 + 300 * v, 3) * env_exp(n, 0.012, 0.004) * 0.25
    push = thump(n, 110, 70, 0.04) * 0.35
    return finish(air + leather + push, -6)

def bat_screech(v):
    """Three quick chirps then a longer warbling screech: the 'about to dive' warning."""
    gap = np.zeros(int(0.025 * SR))
    parts = []
    for k in range(3):
        n = int((0.06 + 0.01 * k) * SR)
        parts += [chirp(n, 6200 - 300 * k - 200 * v, 3600 - 200 * v), gap]
    parts.append(chirp(int(0.2 * SR), 5400 - 250 * v, 2900 - 150 * v, vibrato=0.06, rate=38 + 6 * v))
    return finish(np.concatenate(parts), -5, drive=1.3, fade_out=0.02)

def bat_swoop():
    """Diving whoosh: noise whose band rises and swells as the bat drops, then falls away."""
    n = int(0.75 * SR)
    x = np.linspace(0, 1, n)
    centre = 300 + 1500 * np.sin(np.pi * np.clip(x * 1.2, 0, 1)) ** 1.5
    whoosh = bandpass(noise(n), centre, 1.4) * np.sin(np.pi * x) ** 1.4
    flutter = (0.75 + 0.25 * np.sin(2 * np.pi * 22 * x * 0.75)) # wing flutter in the glide
    return finish(whoosh * flutter, -6, fade_out=0.05)

def bat_land():
    """Soft thump on the ground with a short leathery flutter."""
    n = int(0.32 * SR)
    x = np.arange(n) / SR
    thud = thump(n, 150, 60, 0.05) * 0.9 + one_pole_lp(noise(n), 500) * env_exp(n, 0.03) * 0.5
    gate = (np.sin(2 * np.pi * 26 * x) > 0.2).astype(float)
    flutter = bandpass(noise(n), 900, 1.2) * gate * env_exp(n, 0.09, 0.02) * 0.45
    return finish(thud + flutter, -6)

def bat_bite():
    """Snap of teeth: a sharp click and a short squeak."""
    n = int(0.18 * SR)
    click = one_pole_hp(noise(n), 2500) * env_exp(n, 0.005, 0.0003)
    snap = modal(n, 2100, PLATE[:4], [0.015] * 4, [1, .6, .4, .3]) * 0.4
    squeak = chirp(n, 3400, 4300) * env_exp(n, 0.05) * 0.5
    return finish(click + snap + squeak, -4)

def bat_hurt(v):
    """Pained squeak: up then down, with a little vibrato."""
    n = int(0.17 * SR)
    x = np.linspace(0, 1, n)
    f = (2700 + 300 * v) + 1500 * np.sin(np.pi * x) * (1 + 0.05 * np.sin(2 * np.pi * 45 * x * 0.17))
    tone = osc_sine(f) + 0.3 * osc_sine(f * 2)
    rasp = bandpass(noise(n), f, 5) * 0.4
    return finish((tone + rasp) * env_ad(n, 0.1, 1.5), -5)

def bat_death():
    """Falling squeal that trails off, then a soft thud."""
    n = int(0.75 * SR)
    squeal = chirp(int(0.55 * SR), 4400, 900, vibrato=0.08, rate=30)
    thud = thump(int(0.2 * SR), 130, 55, 0.05) * 0.7
    x = np.zeros(n)
    x[: len(squeal)] += squeal
    x[int(0.52 * SR): int(0.52 * SR) + len(thud)] += thud
    return finish(x, -4, fade_out=0.04)

# ------------------------------------------------------------------ cannon turret
def turret_lock():
    """Target acquired: two quick rising beeps over a short servo whine."""
    n = int(0.32 * SR)
    beeps = np.zeros(n)
    for k, (start, f) in enumerate([(0.0, 1320.0), (0.12, 1760.0)]):
        m = int(0.09 * SR); a = int(start * SR)
        beeps[a:a + m] += (osc_square(np.full(m, f), 0.3) * 0.5 + osc_sine(np.full(m, f)) * 0.5) * env_ad(m, 0.05, 1.5)
    servo = bandpass(osc_saw(sweep(180, 420, n)), 900, 1.4) * env_ad(n, 0.2, 2.5) * 0.35
    return finish(one_pole_lp(beeps, 7000) + servo, -9)

def turret_fire(v):
    """Cannon shot: a deep boom, a sharp crack and a short metallic ring of the barrel."""
    n = int(0.6 * SR)
    boom = thump(n, 95 + 10 * v, 38, 0.16) * 1.0
    crack = one_pole_lp(noise(n), 3500) * env_exp(n, 0.035, 0.0005) * 0.9
    body = one_pole_lp(noise(n), 600) * env_exp(n, 0.12, 0.002) * 0.6
    ring = modal(n, 620 + 60 * v, PLATE[:6], [0.25, 0.2, 0.15, 0.12, 0.1, 0.08], [1, .6, .45, .35, .25, .2]) * 0.18
    return finish(room(boom + crack + body + ring, 0.12, 0.03), -1.5, drive=1.8, fade_out=0.05)

def shell_explode(v):
    """Shell bursting on impact: noisy blast, low rumble and scattered debris crackle."""
    n = int(0.75 * SR)
    blast = one_pole_lp(noise(n), sweep(5000, 400, n)) * env_exp(n, 0.13, 0.002)
    rumble = thump(n, 70 + 8 * v, 30, 0.25) * 0.9
    debris = bandpass(crackle(n, sweep(400, 20, n), 0.003), 2800, 0.8) * 0.5
    return finish(room(blast + rumble + debris, 0.1, 0.04), -1.5, drive=2.0, fade_out=0.08)

def turret_reload():
    """Breech clunk and a short pneumatic hiss: the burst is over."""
    n = int(0.55 * SR)
    clunk = modal(n, 260, PLATE[:6], [0.06, 0.05, 0.04, 0.03, 0.03, 0.02], [1, .7, .5, .4, .3, .2]) * 0.8 + thump(n, 160, 80, 0.03) * 0.6
    hiss = pad(one_pole_hp(noise(int(0.32 * SR)), 2500) * env_ad(int(0.32 * SR), 0.1, 1.2) * 0.35, n)
    hiss = np.roll(hiss, int(0.12 * SR))
    return finish(clunk + hiss, -7)

def turret_hurt(v):
    """Metal clang when the turret is hit."""
    n = int(0.4 * SR)
    clang = modal(n, 900 + 140 * v, PLATE[:8], [0.18, 0.15, 0.12, 0.1, 0.08, 0.07, 0.06, 0.05], [1, .8, .6, .5, .4, .35, .3, .25])
    hit = one_pole_hp(noise(n), 1500) * env_exp(n, 0.01, 0.0005) * 0.8
    return finish(clang * 0.7 + hit, -4)

def turret_death():
    """Explosion with a falling power-down whine and crackling sparks."""
    n = int(1.3 * SR)
    blast = one_pole_lp(noise(n), sweep(6000, 250, n)) * env_exp(n, 0.2, 0.002)
    boom = thump(n, 80, 28, 0.35)
    whine = one_pole_lp(osc_saw(sweep(1400, 60, n)), sweep(5000, 300, n)) * env_ad(n, 0.02, 1.2) * 0.35
    spark = bandpass(crackle(n, sweep(300, 5, n)), 3500, 1.0) * 0.6
    return finish(room(blast + boom + whine + spark, 0.1, 0.04), -1, drive=1.8, fade_out=0.1)

# ------------------------------------------------------------------ forest escape level ambience
def river_loop():
    """Flowing water: low rushing noise + band-passed babble, slowly modulated. Seamless 6 s loop."""
    loop_s, xf = 6.0, 0.6
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    rush = one_pole_lp(noise(n), 700) * 1.4
    babble = bandpass(noise(n), 1400 + 500 * np.sin(2 * np.pi * 0.37 * t) + 300 * np.sin(2 * np.pi * 1.9 * t), 1.6)
    babble *= 0.55 + 0.45 * np.abs(np.sin(2 * np.pi * 0.83 * t + 0.4 * np.sin(2 * np.pi * 3.1 * t)))
    hiss = one_pole_hp(noise(n), 3000) * 0.08
    x = rush * (0.85 + 0.15 * np.sin(2 * np.pi * 0.16 * t)) + babble * 0.9 + hiss
    x = loopify(x, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-3 / 20)

def forest_wind_loop():
    """Soft wind through trees: low-passed noise swelling slowly, a leafy rustle on top. Seamless 8 s loop."""
    loop_s, xf = 8.0, 1.0
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    gust = 0.55 + 0.45 * np.sin(2 * np.pi * 0.125 * t) * np.sin(2 * np.pi * 0.071 * t + 0.6)
    wind = one_pole_lp(noise(n), 380 + 220 * gust) * gust * 1.6
    rustle = bandpass(noise(n), 4200, 0.9) * (0.25 + 0.75 * gust ** 2) * 0.18
    x = loopify(wind + rustle, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-5 / 20)

def lab_alarm_loop():
    """Distant facility siren: two-tone wail, muffled as if heard through the hillside. Seamless 2.4 s loop."""
    loop_s, xf = 2.4, 0.2
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    f = 620 + 180 * np.sin(2 * np.pi * (1 / 2.4) * t)
    x = osc_square(f, 0.5) * 0.4 + osc_sine(f * 2) * 0.3
    x = one_pole_lp(x, 1200)
    x = room(x, mix=0.35, size=0.06)
    x = loopify(x, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-6 / 20)

def cave_drone_loop():
    """Cave breath: deep rumble, a hollow resonance and slow air movement. Seamless 7 s loop."""
    loop_s, xf = 7.0, 0.8
    n = int((loop_s + xf) * SR)
    t = np.arange(n) / SR
    rumble = one_pole_lp(noise(n), 120) * 3.0
    hollow = bandpass(noise(n), 210 + 25 * np.sin(2 * np.pi * 0.14 * t), 6.0) * 0.9
    air = bandpass(noise(n), 900, 0.8) * (0.3 + 0.7 * (0.5 + 0.5 * np.sin(2 * np.pi * 0.143 * t))) * 0.25
    tone = (np.sin(2 * np.pi * 55 * t) * 0.25 + np.sin(2 * np.pi * 82.5 * t) * 0.12) * (0.6 + 0.4 * np.sin(2 * np.pi * 0.0714 * t))
    x = loopify(rumble + hollow + air + tone, int(loop_s * SR), int(xf * SR))
    return x / np.max(np.abs(x)) * 10 ** (-4 / 20)

def cave_swell():
    """Ending sting: a dark low swell that fades into the cave (pairs with the fade to black)."""
    n = int(3.2 * SR)
    t = np.arange(n) / SR
    rise = np.linspace(0, 1, n) ** 1.6
    x = np.zeros(n)
    for i, f in enumerate([55.0, 82.41, 110.0, 130.81, 164.81]):
        x += np.sin(2 * np.pi * f * t * (1 + 0.004 * i * t)) * (0.35 / (1 + i * 0.5))
    x += one_pole_lp(noise(n), sweep(200, 900, n)) * 0.5
    x *= rise * (1 - np.linspace(0, 1, n) ** 6)
    return finish(room(x, mix=0.3, size=0.09), -2, fade_out=0.4)

if __name__ == "__main__":
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    if len(sys.argv) > 2 and sys.argv[2] == "forest":
        write(out, "river_loop", river_loop())
        write(out, "forest_wind_loop", forest_wind_loop())
        write(out, "lab_alarm_loop", lab_alarm_loop())
        write(out, "cave_drone_loop", cave_drone_loop())
        write(out, "cave_swell", cave_swell())
        sys.exit(0)
    if len(sys.argv) > 2 and sys.argv[2] == "turret":
        write(out, "turret_lock", turret_lock())
        for v in range(2): write(out, f"turret_fire_{v + 1:02d}", turret_fire(v))
        for v in range(2): write(out, f"shell_explode_{v + 1:02d}", shell_explode(v))
        write(out, "turret_reload", turret_reload())
        for v in range(2): write(out, f"turret_hurt_{v + 1:02d}", turret_hurt(v))
        write(out, "turret_death", turret_death())
        sys.exit(0)
    if len(sys.argv) > 2 and sys.argv[2] == "bat":
        for v in range(3): write(out, f"bat_flap_{v + 1:02d}", bat_flap(v))
        for v in range(2): write(out, f"bat_screech_{v + 1:02d}", bat_screech(v))
        write(out, "bat_swoop", bat_swoop())
        write(out, "bat_land", bat_land())
        write(out, "bat_bite", bat_bite())
        for v in range(2): write(out, f"bat_hurt_{v + 1:02d}", bat_hurt(v))
        write(out, "bat_death", bat_death())
        sys.exit(0)
    if len(sys.argv) > 2 and sys.argv[2] == "gun":
        for v in range(2): write(out, f"laser_shot_{v + 1:02d}", laser_shot(v))
        for v in range(2): write(out, f"laser_impact_{v + 1:02d}", laser_impact(v))
        write(out, "mode_switch_gun", mode_switch(True))
        write(out, "mode_switch_punch", mode_switch(False))
        sys.exit(0)
    for i in range(2): write(out, f"player_jump_{i + 1:02d}", jump(i))
    for s in range(3): write(out, f"player_swing_{s + 1:02d}", swing(s))
    for w, label in enumerate(["light", "medium", "heavy"]):
        for v in range(2): write(out, f"hit_{label}_{v + 1:02d}", hit(w, v))
    for v in range(2): write(out, f"player_damage_{v + 1:02d}", player_damage(v))
    write(out, "player_death", player_death())
    for v in range(2): write(out, f"player_land_soft_{v + 1:02d}", land(False, v))
    write(out, "player_land_hard", land(True, 0))
    write(out, "player_hover_loop", hover_loop())
    for v in range(3): write(out, f"enemy_step_{v + 1:02d}", enemy_step(v / 2))
    for v in range(2): write(out, f"enemy_attack_{v + 1:02d}", enemy_attack(v))
    write(out, "enemy_death", enemy_death())
    write(out, "barrier_raise", barrier_raise())
    write(out, "barrier_hum_loop", barrier_hum())
    write(out, "barrier_dissipate", barrier_dissipate())
    write(out, "escape_light_loop", escape_loop())
    write(out, "escape_swell", escape_swell())
    write(out, "ui_prompt", ui_prompt())
