"""Draws the Tomb Mite (Content/sprites/tomb_mite): a grave spider that wears a human skull as its shell.
Run from the repo folder:  python tools/make_tomb_mite.py   (needs numpy)"""
import os
import numpy as np
from pixels import save

ROOT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "tomb_mite")
W, H, FLOOR = 30, 20, 18 # FLOOR: the row its feet stand on
INK = {"k": (10, 9, 14), "d": (34, 34, 38), "s": (62, 62, 60), "m": (98, 97, 88), "l": (142, 139, 122), "h": (188, 184, 162), "t": (28, 96, 100), "T": (110, 226, 216)}
# the colours of the crawler and the Spitting Skull: dirty bone, black outline, cold light in the eye
SKULL = ["....kkkkkkk....",
         "..kkmllhhllkk..",
         ".ksmlllhhhllmk.",
         "ksmmllllhhlllmk",
         "ksmmlldllllllmk",
         "kssmmdllmkkkmkk",
         "kdsmmsdmkkkkkdk",
         "kdssmmsmkkTkmkk",
         ".kdssmmskkkklmk",
         ".kkddssmmllmkk.",
         "...kkkdkmkmkmk.",
         "......kkkkkkk.."]

def line(img, a, b, c):
    n = int(max(abs(b[0] - a[0]), abs(b[1] - a[1]), 1))
    for i in range(n + 1):
        x, y = round(a[0] + (b[0] - a[0]) * i / n), round(a[1] + (b[1] - a[1]) * i / n)
        if 0 <= x < W and 0 <= y < H: img[y, x] = (*INK[c], 255)

def leg(img, hip, knee, foot, colour):
    for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)): # outline first
        line(img, (hip[0] + dx, hip[1] + dy), (knee[0] + dx, knee[1] + dy), "k")
        line(img, (knee[0] + dx, knee[1] + dy), (foot[0] + dx, min(foot[1] + dy, FLOOR)), "k")
    line(img, hip, knee, colour); line(img, knee, foot, colour)
    x, y = round(knee[0]), round(knee[1])
    if 0 <= x < W and 0 <= y < H: img[y, x] = (*INK["h" if colour == "l" else "m"], 255) # the joint

def skull(img, x, y, eye="T", part=None):
    for r, row in enumerate(SKULL):
        for c, k in enumerate(row):
            if k == "." or part and not part(c, r): continue
            if k == "T": k = eye
            if 0 <= y + r < H and 0 <= x + c < W: img[y + r, x + c] = (*INK[k], 255)

LEGS = [(10, 4, 1), (12, 8, 6), (17, 21, 22), (19, 25, 28)] # hip, knee, foot (columns), back to front
def mite(step=None, bob=0, eye="T", spread=0, lift=0):
    img = np.zeros((H, W, 4), int)
    for far in (True, False): # the legs on its other side are darker, a little higher and half a step behind
        for i, (hip, knee, foot) in enumerate(LEGS):
            swing = up = 0
            if step is not None:
                a = 2 * np.pi * (step / 6 + (i % 2) * 0.5 + far * 0.5)
                swing = 2 * np.cos(a); up = 2.4 * max(0, np.sin(a))
            side = -1 if i < 2 else 1
            x = foot + swing + side * spread + (2 if far else 0) * -side
            leg(img, (hip, 13 + bob), (knee + swing * 0.5 + side * spread * 0.6 - (far * 2) * side, 8 + bob - lift + far + (i in (1, 2)) * 2), (x, FLOOR - up - far), "s" if far else "l")
    skull(img, 7, 3 + bob, eye)
    return img

def out(name, set_):
    for i, img in enumerate(set_): save(os.path.join(ROOT, name, f"frame_{i:03d}.png"), img)

out("walk", [mite(i, bob=(0, 0, 1, 0, 0, 1)[i]) for i in range(6)])
out("idle", [mite(bob=b, eye=e) for b, e in ((0, "T"), (0, "T"), (1, "T"), (1, "t"))])
out("hurt", [mite(bob=-1, spread=1, lift=2, eye="t"), mite(bob=1, spread=1, eye="t")])

def dying(i):
    """The eye goes out, the legs give way, the skull drops and breaks in two."""
    if i == 0: return mite(bob=-1, spread=1, lift=1, eye="t")
    if i == 1: return mite(bob=2, spread=1, lift=-2, eye="k")
    img = np.zeros((H, W, 4), int)
    drop, apart, curl = (5, 0, 0) if i == 2 else (6, 1, 1) if i == 3 else (7, 2, 2)
    for hip, knee, foot in LEGS: # curled up round it
        side = -1 if hip < 15 else 1
        leg(img, (hip, 16), (knee + side, 14 + curl), (foot - side * (3 + curl * 2), FLOOR), "m")
    crack = lambda c, r: c + (r % 3 == 1) - (r % 4 == 2)
    if apart == 0: skull(img, 7, drop, "k")
    else:
        skull(img, 7 - apart, drop, "k", lambda c, r: crack(c, r) < 7 and drop + r <= FLOOR)
        skull(img, 7 + apart, drop + (apart > 1), "k", lambda c, r: crack(c, r) >= 7 and drop + r <= FLOOR)
    return img
out("death", [dying(i) for i in range(5)])
