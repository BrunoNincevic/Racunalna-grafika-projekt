"""Makes the Ravager's climb onto a ledge (Content/sprites/ravager/climb) out of its own frames: it hangs by both hands with
the sword at its hip, then pulls itself up until the edge is at its chest.
Run from the repo folder:  python tools/make_ravager_climb.py   (needs numpy)"""
import os
import numpy as np
from pixels import load, save

ROOT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "ravager")
def frame(name, i): return load(os.path.join(ROOT, name, f"frame_{i:03d}.png"))
W, H = 128, 96

def put(out, img, x=0, y=0):
    for r, c in zip(*np.nonzero(img[:, :, 3])):
        if 0 <= r + y < H and 0 <= c + x < W: out[r + y, c + x] = img[r, c]

def part(img, x0, x1, y0, y1):
    out = np.zeros_like(img); out[y0:y1, x0:x1] = img[y0:y1, x0:x1]
    return out

heavy, run2 = frame("attack_heavy", 3), frame("run", 2)

# the body with both arms up, without the sword in its hands and without the wide stance
body = part(heavy, 40, 76, 20, 73)
body[:23, :] = 0; body[:27, 52:] = 0; body[23:31, :46] = 0
for r in range(23, 27): body[r, 51:] = 0
body[59:, :54] = 0; body[59:, 67:] = 0
arms = part(body, 44, 54, 23, 41)
trunk = body.copy(); trunk[:41, :54] = 0

tucked = part(run2, 44, 67, 60, 90)   # one knee up, the other leg hanging
sword = part(run2, 66, 96, 54, 82)

def limb(out, a, b):
    """A thin arm from a to b, lit from the left like the rest of it."""
    n = int(max(abs(b[0] - a[0]), abs(b[1] - a[1])))
    at = [(round(a[0] + (b[0] - a[0]) * i / n), round(a[1] + (b[1] - a[1]) * i / n)) for i in range(n + 1)]
    for x, y in at: out[y - 1:y + 2, x - 2:x + 3] = (5, 6, 17, 255)
    for x, y in at: out[y, x - 1:x + 2] = [(157, 170, 150, 255), (128, 141, 124, 255), (72, 82, 80, 255)]

def hang():
    out = np.zeros((H, W, 4), int)
    put(out, sword, -6, -2); put(out, tucked, 3, 0); put(out, body)
    return out

def pull():
    """The hands stay where they are, the body has come up to them: they are at its chest now."""
    out = np.zeros((H, W, 4), int)
    put(out, sword, -6, -2); put(out, tucked, 3, 0); put(out, trunk)
    limb(out, (57, 42), (49, 53))
    fore = part(arms, 44, 54, 23, 37); put(out, fore, -1, 18)
    return out

for i, img in enumerate([hang(), pull()]):
    save(os.path.join(ROOT, "climb", f"frame_{i:03d}.png"), img)
