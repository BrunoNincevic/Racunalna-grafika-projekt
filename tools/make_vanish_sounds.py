"""Makes the sounds of enemies falling to dust (Content/audio/sfx/vanish_*.wav) from noise.
Run from the repo folder:  python tools/make_vanish_sounds.py   (needs numpy)"""
import os, wave
import numpy as np

RATE = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "Content", "audio", "sfx")

def band(x, lo, hi):
    """Keeps the frequencies between lo and hi, with soft edges."""
    f = np.fft.rfftfreq(len(x), 1 / RATE)
    gain = 1 / (1 + (lo / np.maximum(f, 1)) ** 4) / (1 + (f / hi) ** 4)
    return np.fft.irfft(np.fft.rfft(x) * gain, len(x))

def swell(n, attack, power):
    """Rises quickly, then trickles out to nothing."""
    t = np.arange(n) / n
    return np.minimum(t / attack, 1) * (1 - t) ** power

def grains(rng, n, count, where, lo, hi, length):
    """Many tiny clicks of noise: single grains of sand or chips of bone. where = random times, 0..1."""
    out = np.zeros(n)
    for at in where(count):
        size = int(RATE * rng.uniform(*length))
        i = int(np.clip(at, 0, 1) * (n - size - 1))
        t = np.arange(size) / size
        out[i:i + size] += np.sin(2 * np.pi * rng.uniform(lo, hi) * np.arange(size) / RATE + rng.uniform(0, 6)) * np.exp(-6 * t) * rng.uniform(0.1, 1) ** 2
    return out

def loud(x, level=1.0):
    return x / np.max(np.abs(x)) * level

def save(name, x):
    edge = int(RATE * 0.004)
    x = loud(x, 0.85)
    x[:edge] *= np.linspace(0, 1, edge); x[-edge:] *= np.linspace(1, 0, edge)
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes((x * 32767).astype("<i2").tobytes())

def dust(seed):
    """A body turning to dust: a soft fall of sand with a low breath under it."""
    rng = np.random.default_rng(seed); n = int(RATE * 1.0)
    sand = grains(rng, n, 1500, lambda c: rng.beta(1.5, 2.8, c), 1400, 6500, (0.002, 0.009))
    hiss = band(rng.normal(size=n), 1800, 6500) * swell(n, 0.12, 2.2)
    breath = band(rng.normal(size=n), 120, 480) * swell(n, 0.10, 2.8)
    return loud(sand) * 0.55 + loud(hiss) * 0.4 + loud(breath) * 0.6

def bones(seed):
    """Bones: a few knocks as the heap comes apart, then they crumble. Played at 0.8 speed (see sounds.json)."""
    rng = np.random.default_rng(seed); n = int(RATE * 1.7)
    knocks = grains(rng, n, 16, lambda c: rng.beta(1.2, 6, c) * 0.8, 700, 2100, (0.02, 0.05))
    sand = grains(rng, n, 1100, lambda c: rng.normal(0.58, 0.16, c), 1800, 7000, (0.002, 0.007))
    t = np.arange(n) / n
    hiss = band(rng.normal(size=n), 2200, 7000) * np.exp(-((t - 0.58) / 0.2) ** 2)
    return loud(knocks) * 0.7 + loud(sand) * 0.45 + loud(hiss) * 0.22

def spirit(seed):
    """A ghost dissolving: air that rises and thins out, with a faint glassy shimmer. Played at 1.35 speed."""
    rng = np.random.default_rng(seed); n = int(RATE * 1.3); t = np.arange(n) / n
    noise = rng.normal(size=n); air = np.zeros(n)
    for k, centre in enumerate(np.geomspace(500, 3200, 7)): # the sound moves up through these bands
        air += loud(band(noise, centre * 0.8, centre * 1.25)) * np.exp(-((t - 0.08 - k * 0.12) / 0.14) ** 2)
    glass = sum(np.sin(2 * np.pi * f * (1 + 0.04 * t) * np.arange(n) / RATE + rng.uniform(0, 6)) * (0.6 + 0.4 * np.sin(2 * np.pi * rng.uniform(4, 8) * t + rng.uniform(0, 6)))
                for f in np.array([880, 1318.5, 1760, 2637]) * rng.uniform(0.99, 1.01, 4))
    return loud(air * swell(n, 0.08, 1.2)) * 0.8 + loud(glass * swell(n, 0.25, 2.0)) * 0.22

for i in (1, 2, 3): save(f"vanish_dust_{i}.wav", dust(i))
for i in (1, 2): save(f"vanish_bones_{i}.wav", bones(10 + i))
for i in (1, 2): save(f"vanish_spirit_{i}.wav", spirit(20 + i))
