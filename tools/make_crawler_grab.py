"""Makes the Grave Crawler's grab and pull (Content/sprites/grave_crawler/grab, pull) out of its own frames: the outstretched
arm of its last crawling frame gets longer and shorter. Run from the repo folder:  python tools/make_crawler_grab.py   (needs numpy)"""
import glob, os
import numpy as np
from pixels import load, save

ROOT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "grave_crawler")
def frames(name): return [load(p) for p in sorted(glob.glob(os.path.join(ROOT, name, "*.png")))]
attack, walk = frames("attack"), frames("walk")

ARM, CUT = 53, 59 # the forearm lies in the rows below ARM; its columns from CUT on (wrist and hand) move away
def reach(by):
    """Arm out along the floor, longer by this many pixels."""
    img = walk[7].copy()
    if by:
        low = img[ARM:].copy()
        img[ARM:, CUT + by:] = low[:, CUT:-by]
        for i in range(by): img[ARM:, CUT + i] = low[:, CUT - 1 + i % 2]
    return img

def moved(img, x, y=0):
    out = np.zeros_like(img); h, w = img.shape[:2]
    out[max(0, y):h + min(0, y), max(0, x):w + min(0, x)] = img[max(0, -y):h - max(0, y), max(0, -x):w - max(0, x)]
    return out

# rears up with its hand in the air, holds it there (the warning), then throws the arm out
grab = [attack[1], moved(attack[2], -1), moved(attack[3], -2), moved(attack[4], -2), reach(5), reach(11), reach(11), reach(7), reach(2), attack[0]]
# from the full reach back to itself, then the jaws
pull = [reach(11), reach(9), reach(7), reach(5), reach(3), reach(1), attack[7], attack[4], attack[2], attack[1]]
for name, set_ in (("grab", grab), ("pull", pull)):
    for i, img in enumerate(set_): save(os.path.join(ROOT, name, f"frame_{i:03d}.png"), img)
