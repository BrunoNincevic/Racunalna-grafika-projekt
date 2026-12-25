"""Makes the Ravager move smoothly out of its own frames (Content/sprites/ravager): "stride" is its run with two frames
between every two of the old ones, "leap" goes from take-off to falling, "land" bends its knees, "hang" and "climb" bring it
up onto a ledge. Each picture is cut along the bones of the body and every piece is turned to where the new pose has it.
Run from the repo folder:  python tools/make_ravager_moves.py   (needs numpy)"""
import math, os, shutil
import numpy as np
from pixels import load, save

ROOT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "ravager")
def frame(name, i): return load(os.path.join(ROOT, name, f"frame_{i:03d}.png"))
W, H = 128, 96

# ---- where the joints are: head, shoulder, pelvis, end of the skirt; pale leg, dark leg (knee, ankle, toe);
# ---- empty hand (shoulder, elbow, hand); sword (elbow, hand, point)
NAMES = "H S P K  Lk La Lt  Dk Da Dt  Fs Fe Fh  E W T".split()
def pose(*xy): return {n: np.array(p, float) for n, p in zip(NAMES, xy)}
RUN = [
    pose((31,46),(46,46),(53,61),(54,75), (62,74),(74,81),(76,88), (38,70),(44,83),(40,87), (38,54),(40,61),(41,68), (59,49),(68,60),(92,80)),
    pose((31,45),(46,45),(53,60),(59,69), (55,75),(67,74),(73,78), (44,72),(52,83),(47,87), (38,54),(40,64),(40,77), (59,48),(68,60),(93,80)),
    pose((30,44),(47,44),(53,59),(63,67), (46,71),(59,73),(63,78), (60,77),(62,84),(57,88), (37,52),(36,64),(35,76), (60,46),(68,58),(93,78)),
    pose((31,44),(47,43),(54,60),(65,67), (42,65),(50,77),(48,83), (61,72),(72,81),(70,87), (38,52),(33,62),(29,74), (60,46),(69,57),(95,75)),
    pose((32,45),(48,45),(54,61),(67,64), (46,73),(38,85),(32,83), (62,73),(77,74),(80,80), (38,53),(33,62),(27,73), (61,47),(70,57),(95,75)),
    pose((31,46),(47,46),(54,62),(66,64), (45,73),(47,86),(40,88), (55,75),(69,70),(74,74), (38,54),(33,64),(28,75), (61,48),(69,58),(95,76)),
    pose((31,45),(47,45),(53,60),(65,65), (50,73),(55,85),(49,88), (47,74),(61,72),(66,77), (38,54),(36,64),(33,76), (61,48),(69,58),(94,77)),
    pose((30,44),(46,44),(53,59),(63,67), (57,75),(66,85),(59,88), (40,68),(53,75),(54,80), (38,53),(39,62),(39,76), (59,47),(68,59),(93,78)),
]
# front to back; the last number is how far from the bone its pixels may be
BONES = [("H","S",11), ("S","P",11), ("Fs","Fe",4), ("Fe","Fh",5), ("P","Lk",5), ("Lk","La",4.5), ("La","Lt",4),
         ("E","W",4), ("S","E",4), ("W","T",5), ("P","K",9), ("P","Dk",5), ("Dk","Da",4.5), ("Da","Dt",4)]

def distance(p, a, b):
    d = b - a; t = np.clip(((p - a) @ d) / max(1e-6, d @ d), 0, 1)
    return np.linalg.norm(p - (a + t[..., None] * d), axis=-1)

YX = np.stack(np.meshgrid(np.arange(W), np.arange(H)), -1).astype(float)

def owners(img, at, bones):
    """For each bone the pixels that move with it: those nearest to it, and a little of its neighbours round the joints."""
    far = np.stack([distance(YX, at[a], at[b]) / r for a, b, r in bones])
    # the pale leg is pale, the dark one is dark
    light = img[:, :, :3].sum(2)
    for i, (a, b, _) in enumerate(bones):
        if a in ("Lk", "La") or b == "Lk": far[i] += np.where((light > 60) & (light < 215), 0.35, 0)
        if a in ("Dk", "Da") or b == "Dk": far[i] += np.where(light > 330, 0.35, 0)
    best = far.min(0)
    return [(far[i] <= best + 0.001) | ((far[i] < 0.8) & (far[i] < best + 0.45)) for i in range(len(bones))]

def bend(img, at, to, bones=BONES):
    """The picture with its joints moved from `at` to `to`."""
    mine = owners(img, at, bones); out = np.zeros((H, W, 4), int)
    for sure in (True, False):
        for (a, b, _), own in zip(bones, mine):
            s, d = at[b] - at[a], to[b] - to[a]
            ls, ld = max(1.0, np.linalg.norm(s)), max(1.0, np.linalg.norm(d))
            us, ud = s / ls, d / ld
            q = YX - to[a]
            along = q @ ud; side = q @ np.array([-ud[1], ud[0]])
            k = ls / ld if 0.6 < ls / ld < 1.7 else 1.0
            inside = np.clip(along, 0, ld); along = inside * k + (along - inside)
            p = at[a] + along[..., None] * us + side[..., None] * np.array([-us[1], us[0]])
            x, y = np.rint(p[..., 0]).astype(int), np.rint(p[..., 1]).astype(int)
            ok = (x >= 0) & (x < W) & (y >= 0) & (y < H)
            x, y = np.clip(x, 0, W - 1), np.clip(y, 0, H - 1)
            ok &= own[y, x] & (img[y, x, 3] > 128) & (out[:, :, 3] == 0)
            if sure: ok &= img[y, x, :3].sum(-1) > 45 # what has colour goes over the outlines of other pieces
            out[ok] = img[y, x][ok]
    return clean(out)

def clean(img):
    """No holes and no single dots."""
    out = img.copy(); a = img[:, :, 3] > 0
    n = sum(np.roll(a, s, ax).astype(int) for s, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1)))
    out[a & (n == 0)] = 0
    for y, x in zip(*np.nonzero(~a & (n >= 3))):
        near = [img[y + dy, x + dx] for dy, dx in ((-1, 0), (0, -1), (0, 1), (1, 0)) if 0 <= y + dy < H and 0 <= x + dx < W and img[y + dy, x + dx, 3]]
        out[y, x] = sorted(near, key=lambda c: c[:3].sum())[len(near) // 2]
    return out

def mix(a, b, t): return {n: a[n] + (b[n] - a[n]) * t for n in a}
def curve(p0, p1, p2, p3, t):
    return {n: 0.5 * (2 * p1[n] + (p2[n] - p0[n]) * t + (2 * p0[n] - 5 * p1[n] + 4 * p2[n] - p3[n]) * t * t + (3 * p1[n] - p0[n] - 3 * p2[n] + p3[n]) * t ** 3) for n in p1}
def turn(p, about, degrees, names):
    c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees)); out = dict(p)
    for n in names: d = p[n] - about; out[n] = about + np.array([d[0] * c - d[1] * s, d[0] * s + d[1] * c])
    return out
def changed(p, **to): return {**p, **{n: np.array(v, float) for n, v in to.items()}}
def write(name, frames):
    shutil.rmtree(os.path.join(ROOT, name), ignore_errors=True)
    for i, f in enumerate(frames): save(os.path.join(ROOT, name, f"frame_{i:03d}.png"), f)
def keys(poses, n):
    """n poses gliding through these."""
    out = []
    for i in range(n):
        t = i / (n - 1) * (len(poses) - 1); k = min(int(t), len(poses) - 2)
        out.append(curve(poses[max(0, k - 1)], poses[k], poses[k + 1], poses[min(len(poses) - 1, k + 2)], t - k))
    return out

# ---- the run
pictures = [frame("run", i) for i in range(8)]
stride = []
for i in range(8):
    p = [RUN[(i + k) % 8] for k in (-1, 0, 1, 2)]
    stride.append(pictures[i])
    stride.append(bend(pictures[i], RUN[i], curve(*p, 1 / 3)))
    stride.append(bend(pictures[(i + 1) % 8], RUN[(i + 1) % 8], curve(*p, 2 / 3)))
write("stride", stride)

# ---- in the air: from pushing off, over the top, to reaching for the ground
UP = ("H", "S", "Fs", "Fe", "Fh", "E", "W", "T")
r = RUN[3]
push = changed(turn(r, r["P"], 12, UP), Lk=(43,68), La=(50,80), Lt=(46,86), Dk=(61,74), Da=(68,85), Dt=(67,91), T=(88,91), Fh=(33,79))
rise = changed(turn(r, r["P"], 8, UP), Lk=(42,66), La=(51,77), Lt=(48,83), Dk=(62,72), Da=(73,80), Dt=(73,86), T=(92,84))
top = changed(r, Lk=(42,66), La=(50,76), Lt=(46,82), Dk=(62,71), Da=(74,75), Dt=(76,81), T=(97,70), Fe=(32,60), Fh=(26,70))
fall = changed(turn(r, r["P"], -4, UP), Lk=(43,69), La=(45,81), Lt=(38,84), Dk=(62,71), Da=(75,72), Dt=(79,77), W=(71,53), T=(97,62), Fe=(31,59), Fh=(23,66))
down = changed(turn(r, r["P"], -5, UP), Lk=(45,72), La=(45,85), Lt=(38,87), Dk=(61,73), Da=(73,76), Dt=(76,82), W=(71,50), T=(95,54), Fe=(31,57), Fh=(23,62))
write("leap", [bend(pictures[3], r, p) for p in keys([push, rise, top, fall, down], 11)])

# ---- down again: into the knees and up
def low(p, y): return changed({n: v + (0, y) if n in ("H","S","P","K","Fs","Fe","E","W") else v for n, v in p.items()}, Lk=p["Lk"] + (3, y * 0.6), Dk=p["Dk"] + (-3, y * 0.5))
write("land", [bend(pictures[0], RUN[0], low(RUN[0], y)) for y in (5, 8, 7, 5, 3, 1)])

# ---- a ledge: hanging by both hands, the sword at its hip. The upright body comes from the heavy blow
heavy = frame("attack_heavy", 3)
heavy[:23] = 0; heavy[:27, 51:] = 0; heavy[23:31, :46] = 0
UPRIGHT = pose((58,33),(62,42),(60,60),(59,72), (50,71),(46,84),(39,87), (69,73),(76,83),(77,88), (62,42),(49,38),(48,25), (62,42),(62,44),(62,46))
HANGS = [("Fe","Fh",5), ("Fs","Fe",4.5), ("H","S",13), ("S","P",9), ("P","K",10), ("P","Lk",5), ("Lk","La",4.5), ("La","Lt",4), ("P","Dk",5), ("Dk","Da",4.5), ("Da","Dt",4)]
slung = np.zeros_like(heavy); slung[54:82, 66:96] = pictures[2][54:82, 66:96]

def elbow(s, h, a=14.5, b=13.5):
    """Where the elbow is between that shoulder and that hand: bent downwards, away from the body."""
    d = h - s; l = min(np.linalg.norm(d), a + b - 0.5); u = d / max(1e-6, np.linalg.norm(d))
    along = (a * a - b * b + l * l) / (2 * l); off = math.sqrt(max(0, a * a - along * along))
    side = np.array([-u[1], u[0]]); one, two = s + u * along + side * off, s + u * along - side * off
    return one if one[1] > two[1] else two

def hanging(edge, lean, legs, sway=0.0):
    """edge: how far its feet are under the ledge. The hands stay on it wherever the body is."""
    p = changed(UPRIGHT, **legs)
    p = turn(p, p["P"], lean, ("H", "S", "Fs"))
    p = turn(p, p["P"], sway, ("K", "Lk", "La", "Lt", "Dk", "Da", "Dt"))
    hand = np.array([47.0, 90.0 - edge]); p["Fh"] = hand; p["Fe"] = elbow(p["Fs"], hand)
    out = bend(heavy, UPRIGHT, p, HANGS); body = out[:, :, 3] > 0
    piece = np.roll(slung, (-2, -6), (0, 1)); piece[body] = 0
    return out + piece
loose = dict(Lk=(54,74), La=(59,86), Lt=(55,91), Dk=(64,74), Da=(68,86), Dt=(65,91))
knee = dict(Lk=(48,70), La=(56,79), Lt=(52,85), Dk=(63,74), Da=(67,86), Dt=(64,91))
write("hang", [hanging(62, 0, loose, s) for s in (-16, -10, -3, 3, 5, 2, 0)]) # swings in and comes to rest

def onto(edge, lean, legs):
    """Bent over the edge already, one hand on it."""
    p = changed(RUN[1], **legs); p = turn(p, p["P"], lean, UP)
    hand = np.array([39.0, min(90.0 - edge, 80.0)]); p["Fh"] = hand; p["Fe"] = elbow(p["Fs"], hand, 12, 12)
    return np.roll(bend(pictures[1], RUN[1], p), round(edge * 0.35), 1) # still behind the edge at first, like the upright body
def between(a, b, t): return {n: tuple(np.array(a[n]) * (1 - t) + np.array(b[n]) * t) for n in a}
up1 = dict(Lk=(55,75), La=(62,81), Lt=(65,87), Dk=(44,69), Da=(51,79), Dt=(46,83))
up2 = dict(Lk=(55,75), La=(66,75), Lt=(72,79), Dk=(44,72), Da=(52,83), Dt=(47,87))
climb = [hanging(e, l, between(loose, knee, t)) for e, l, t in ((62, 0, 0), (57, 0, .2), (52, -2, .5), (47, -5, .8), (42, -10, 1), (37, -16, 1))]
climb += [onto(e, l, between(up1, up2, t)) for e, l, t in ((31, 22, 0), (26, 17, .2), (21, 12, .4), (16, 8, .6), (11, 4, .8), (5, 1, 1), (0, 0, 1))]
write("climb", climb)
