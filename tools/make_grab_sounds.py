"""Makes the sounds of the Grave Crawler's grab (Content/audio/sfx/grab_*.wav, drag_*.wav) from noise.
Run from the repo folder:  python tools/make_grab_sounds.py   (needs numpy)"""
import os, wave
import numpy as np

RATE = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "Content", "audio", "sfx")

def band(x, lo, hi):
    f = np.fft.rfftfreq(len(x), 1 / RATE)
    return np.fft.irfft(np.fft.rfft(x) / (1 + (lo / np.maximum(f, 1)) ** 4) / (1 + (f / hi) ** 4), len(x))

def save(name, x):
    x = x / np.max(np.abs(x)) * 0.85; edge = int(RATE * 0.003)
    x[:edge] *= np.linspace(0, 1, edge); x[-edge * 4:] *= np.linspace(1, 0, edge * 4)
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((x * 32767).astype("<i2").tobytes())

def catch(seed):
    """Bony fingers close on a boot: a dull thump, four quick dry clicks, cloth."""
    rng = np.random.default_rng(seed); n = int(RATE * 0.32); t = np.arange(n) / RATE
    out = band(rng.normal(size=n), 70, 260) * np.exp(-t * 26) * 3.0
    out += band(rng.normal(size=n), 700, 2600) * np.exp(-((t - 0.05) / 0.05) ** 2) * 0.35
    for k in range(4):
        at = 0.012 + k * 0.021 + rng.uniform(0, 0.008); past = np.maximum(0, t - at)
        out += band(rng.normal(size=n), 900, 2800) * np.exp(-past * 210) * (t >= at) * (1.1 - k * 0.15)
    return out

def drag(seed):
    """A body pulled over stone and earth: rough scraping in two tugs."""
    rng = np.random.default_rng(seed); n = int(RATE * 0.62); t = np.arange(n) / RATE
    rough = np.abs(band(rng.normal(size=n), 8, 42)); rough /= rough.mean()
    tugs = np.exp(-((t - 0.13) / 0.11) ** 2) + 0.85 * np.exp(-((t - 0.40) / 0.12) ** 2)
    return (band(rng.normal(size=n), 260, 1500) + 0.7 * band(rng.normal(size=n), 90, 300)) * (0.35 + 0.65 * rough) * tugs

for i in (1, 2): save(f"grab_{i}.wav", catch(i)); save(f"drag_{i}.wav", drag(10 + i))
