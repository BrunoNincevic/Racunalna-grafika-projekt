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

def loud(x, level=1.0):
    return x / np.max(np.abs(x)) * level

def save(name, x):
    edge = int(RATE * 0.004)
    x = loud(x, 0.85)
    x[:edge] *= np.linspace(0, 1, edge); x[-edge:] *= np.linspace(1, 0, edge)
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes((x * 32767).astype("<i2").tobytes())

def dust_in_the_air(n, start, crumble, shortest=0.4, longest=1.0):
    """How much dust is on the screen at each moment: the corpse sheds it for `crumble` seconds, and every flake
    fades within 0.4 to 1 s (the numbers in WorldEffects). The sound follows this, so it swells and settles with the picture."""
    t = np.arange(n) / RATE - start
    total = np.zeros(n)
    for born in np.linspace(0, crumble, 40):
        for life in np.linspace(shortest, longest, 7):
            age = (t - born) / life
            total += np.where((age >= 0) & (age < 1), 1 - age ** 2, 0)
    return total / total.max()

def grit(rng, n, speed, depth):
    """Uneven loudness, so plain noise sounds like something falling apart. No tones: those sound like bubbles."""
    rough = np.abs(band(rng.normal(size=n), speed * 0.3, speed))
    return 1 - depth + depth * rough / np.mean(rough)

def falling_noise(rng, n, high, low, seconds):
    """Air whose sound sinks from `high` to `low` (Hz): the dust comes down."""
    noise = rng.normal(size=n); t = np.arange(n) / RATE / seconds
    out = np.zeros(n); centres = np.geomspace(high, low, 7)
    for k, c in enumerate(centres):
        out += loud(band(noise, c * 0.6, c * 1.5)) * np.exp(-((t - k / 6) / 0.28) ** 2)
    return out

def dust(seed, crumble, high, low):
    """A body turning to dust. Bigger bodies take longer and sound deeper."""
    rng = np.random.default_rng(seed); n = int(RATE * (crumble + 1.0))
    amount = dust_in_the_air(n, 0, crumble)
    return falling_noise(rng, n, high, low, crumble + 0.6) * grit(rng, n, 70, 0.45) * amount

def bones(seed):
    """The Bone Caster: first its robe, then the scattered bones (they lie for 0.9 to 1.7 s, then crumble for 0.6 s)."""
    rng = np.random.default_rng(seed); n = int(RATE * 3.0)
    robe = falling_noise(rng, n, 1500, 600, 1.1) * dust_in_the_air(n, 0, 0.5)
    crackle = band(rng.normal(size=n), 1500, 5000) * grit(rng, n, 45, 0.95) ** 2
    return loud(robe * grit(rng, n, 70, 0.45)) * 0.6 + loud(crackle * dust_in_the_air(n, 0.95, 1.2, 0.3, 0.7)) * 0.8

def spirit(seed):
    """A ghost dissolving: air that rises and thins out, with a faint glassy shimmer. Played at 1.35 speed."""
    rng = np.random.default_rng(seed); n = int(RATE * 1.3); t = np.arange(n) / n
    noise = rng.normal(size=n); air = np.zeros(n)
    for k, centre in enumerate(np.geomspace(500, 3200, 7)): # the sound moves up through these bands
        air += loud(band(noise, centre * 0.8, centre * 1.25)) * np.exp(-((t - 0.08 - k * 0.12) / 0.14) ** 2)
    glass = sum(np.sin(2 * np.pi * f * (1 + 0.04 * t) * np.arange(n) / RATE + rng.uniform(0, 6)) * (0.6 + 0.4 * np.sin(2 * np.pi * rng.uniform(4, 8) * t + rng.uniform(0, 6)))
                for f in np.array([880, 1318.5, 1760, 2637]) * rng.uniform(0.99, 1.01, 4))
    return loud(air * swell(n, 0.08, 1.2)) * 0.8 + loud(glass * swell(n, 0.25, 2.0)) * 0.22

for i in (1, 2, 3): save(f"vanish_dust_{i}.wav", dust(i, 0.5, 2400, 700))
for i in (1, 2): save(f"vanish_brute_{i}.wav", dust(30 + i, 0.5, 1500, 380))
save("vanish_elder.wav", dust(40, 0.9, 1100, 240))
for i in (1, 2): save(f"vanish_bones_{i}.wav", bones(10 + i))
for i in (1, 2): save(f"vanish_spirit_{i}.wav", spirit(20 + i))
