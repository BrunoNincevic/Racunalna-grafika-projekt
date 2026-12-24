"""Makes the Ashen Duelist's climb onto a ledge (Content/sprites/ashen_duelist/mantle) out of his own frames, after the Hollow's:
he hangs by one hand, pulls himself up on it, crouches on the edge and stands up.
Run from the repo folder:  python tools/make_duelist_mantle.py   (needs numpy)"""
import os
import numpy as np
from pixels import load, save

ROOT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "ashen_duelist")
def frame(name, i): return load(os.path.join(ROOT, name, f"frame_{i:03d}.png"))
W, H = 100, 124 # taller than his other frames: the legs hang under the feet of the standing pose
EDGE, TOP = 52, 85 # where the corner of the ledge is in these frames

def put(out, img, x, y):
    """Lays a picture over another one, its corner at x, y."""
    for r, c in zip(*np.nonzero(img[:, :, 3])):
        if 0 <= r + y < H and 0 <= c + x < W: out[r + y, c + x] = img[r, c]

def part(img, x0, x1, y0, y1):
    out = np.zeros_like(img); out[y0:y1, x0:x1] = img[y0:y1, x0:x1]
    return out

reach, rise, leap = frame("land_hard", 1), frame("land_hard", 8), frame("jump_rise", 1)
boot = part(leap, 45, 55, 73, 84)                                  # toes down, off the ground
far = boot.copy(); far[:, :, :3] = far[:, :, :3] * 6 // 10         # the other one, in the shade

def scarf(img, low):
    """The end of the scarf sinks as he comes to a stop."""
    out = img.copy(); tail = part(img, 40, 51, 43, 52); out[43:52, 40:51] = 0
    for x in range(40, 51): out[:, x] = np.where(np.roll(tail[:, x], round((51 - x) * low), 0)[:, 3:] > 0, np.roll(tail[:, x], round((51 - x) * low), 0), out[:, x])
    return out

def beside(out):
    """Nothing of him lies over the stone under the edge."""
    out[TOP:, EDGE:] = 0
    return out

def hang(low, legs, x=-7, y=20):
    out = np.zeros((H, W, 4), int)
    body = scarf(reach, low); thigh = part(body, 48, 60, 66, 77); body[66:, 48:60] = 0
    arm = part(body, 60, 72, 57, 72); body[57:72, 60:72] = 0
    put(out, arm, x, TOP - 1 - 69) # the hand lies on the edge
    put(out, far, x + 6, y + legs - 3)
    put(out, thigh, x, y + legs); put(out, thigh, x, y)
    put(out, boot, x + 1, y + legs + 1)
    put(out, body, x, y)
    return beside(out)

def pull(x, y, dangling):
    """The body goes up, the hand stays on the edge: the arm gets longer."""
    out = np.zeros((H, W, 4), int)
    tail = scarf(reach, 0.6); tail = part(tail, 38, 51, 43, 60) * (tail[:, :, :1] > tail[:, :, 1:2] * 2); put(out, tail, x, y + 5)
    longer = TOP - 1 - 76 - y
    body = rise.copy(); arm = part(body, 59, 68, 66, 80); body[66:80, 59:68] = 0
    if dangling: thigh = part(body, 48, 59, 66, 77); body[66:, 48:59] = 0; put(out, far, x + 6, y + 1); put(out, boot, x + 1, y + 3); put(out, thigh, x, y)
    for i in range(longer): put(out, part(rise, 59, 68, 65, 66), x, y + 1 + i)
    put(out, arm, x, y + longer); put(out, body, x, y)
    return beside(out)

def on_top(img, x):
    out = np.zeros((H, W, 4), int); put(out, img, x, 0)
    return out

frames = [hang(0, 6), hang(0.3, 7), hang(0.7, 7), hang(1, 6), pull(-7, 3, True), pull(-4, -3, False),
          on_top(frame("land_hard", 2), -3), on_top(frame("land_hard", 3), -2), on_top(frame("land_hard", 4), -1),
          on_top(frame("land_hard", 7), -1), on_top(rise, 0), on_top(frame("idle", 0), 0)]
for i, img in enumerate(frames): save(os.path.join(ROOT, "mantle", f"frame_{i:03d}.png"), img)
