"""Draws the stones the Husks shake loose (Content/sprites/effects/rock_*, rock_chips, floor_slabs): tumbling blocks of
broken masonry, already turned frame by frame, so the light always comes from above and no pixel is ever drawn askew.
Run from the repo folder:  python tools/make_rocks.py   (needs numpy)"""
import os, struct, zlib
import numpy as np

OUT = os.path.join(os.path.dirname(__file__), "..", "Content", "sprites", "effects")
# the dark, dirty stone of the ruined walls, darkest first
STONE = np.array([(26, 25, 28), (42, 41, 43), (60, 58, 58), (82, 79, 75), (108, 104, 95), (138, 133, 118)])
EDGE = (10, 9, 12)
MOSS = [(38, 46, 28), (56, 66, 36)]
LIGHT = np.array([-0.45, -0.8, 0.45]); LIGHT /= np.linalg.norm(LIGHT)

def save(folder, i, img):
    path = os.path.join(OUT, folder); os.makedirs(path, exist_ok=True)
    h, w = img.shape[:2]
    raw = b"".join(b"\0" + img[y].astype(np.uint8).tobytes() for y in range(h))
    def chunk(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(os.path.join(path, f"{i:02d}.png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))

def block(rng, size, cuts):
    """A stone as planes (normal, distance): a box with its corners and edges knocked off."""
    planes = [(np.array(n, float), d) for n, d in (((1, 0, 0), size[0]), ((-1, 0, 0), size[0]), ((0, 1, 0), size[1]), ((0, -1, 0), size[1]), ((0, 0, 1), size[2]), ((0, 0, -1), size[2]))]
    planes = [((n + rng.normal(0, .13, 3)), d) for n, d in planes]
    for _ in range(cuts):
        n = rng.choice([-1, 1], 3) * rng.uniform(.35, 1, 3)
        planes.append((n / np.linalg.norm(n), np.dot(np.abs(n / np.linalg.norm(n)), size) * rng.uniform(.62, .84)))
    return [(n / np.linalg.norm(n), d) for n, d in planes]

def turn(a, tilt):
    c, s, u, v = np.cos(a), np.sin(a), np.cos(tilt), np.sin(tilt)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]]) @ np.array([[u, 0, v], [0, 1, 0], [-v, 0, u]])

def draw(planes, rot, side, seed, moss=0.0):
    """Looks straight at the stone: for every pixel the nearest plane, lit in a few flat steps, with chips, cracks and a dark outline."""
    img = np.zeros((side, side, 4)); face = -np.ones((side, side), int); level = np.zeros((side, side))
    normals = [rot @ n for n, _ in planes]
    noise = np.random.default_rng(seed)
    grain = [noise.random((64, 64)) for _ in planes]; crack = [(noise.uniform(-4, 4), noise.uniform(-1, 1), noise.uniform(0, 6)) for _ in planes]
    for y in range(side):
        for x in range(side):
            px, py = x + .5 - side / 2, y + .5 - side / 2
            near, far, hit = -99., 99., -1
            for i, (n, (_, d)) in enumerate(zip(normals, planes)): # the ray comes towards -z
                rest = d - n[0] * px - n[1] * py
                if abs(n[2]) < 1e-6:
                    if rest < 0: near, far = 1, 0
                elif n[2] > 0:
                    if rest / n[2] < far: far, hit = rest / n[2], i
                else: near = max(near, rest / n[2])
            if near >= far: continue
            face[y, x] = hit
            p = rot.T @ np.array([px, py, far]) # the spot on the stone itself, so that marks turn with it
            u, v = p[(np.argmax(np.abs(planes[hit][0])) + 1) % 3], p[(np.argmax(np.abs(planes[hit][0])) + 2) % 3]
            l = 1.2 + 3.4 * max(0, normals[hit] @ LIGHT)
            g = grain[hit][int(u / 1.6) % 64, int(v / 1.6) % 64]
            l += .8 if g > .9 else -.9 if g < .16 else 0
            c, k, ph = crack[hit]
            if abs(u - c - k * v - 1.1 * np.sin(v * .9 + ph)) < .5 and hit % 2 == 0: l -= 1.7
            level[y, x] = l
            img[y, x, 3] = 255
            if g < moss and normals[hit][1] < .3: level[y, x] = 100 + (l > 3)
    solid = face >= 0
    for y in range(side):
        for x in range(side):
            if not solid[y, x]: continue
            def at(dx, dy):
                yy, xx = y + dy, x + dx
                return face[yy, xx] if 0 <= yy < side and 0 <= xx < side else -1
            around = [at(1, 0), at(-1, 0), at(0, 1), at(0, -1)]
            if -1 in around: img[y, x, :3] = EDGE; continue
            l = level[y, x]
            if l >= 100: img[y, x, :3] = MOSS[int(l - 100)]; continue
            if at(1, 0) != face[y, x] or at(0, 1) != face[y, x]: l += .9 # worn, bright edges between the faces
            img[y, x, :3] = STONE[int(np.clip(round(l), 0, 5))]
    return img

def main():
    rng = np.random.default_rng(11)
    for k, (size, cuts, moss) in enumerate([((9.5, 7, 7), 5, .1), ((8, 8, 7), 7, 0), ((10.5, 6, 6.5), 4, .06)]):
        planes = block(rng, np.array(size, float), cuts); tilt = rng.uniform(.4, .7)
        for i in range(12): save(f"rock_{k + 1}", i, draw(planes, turn(i / 12 * 2 * np.pi, tilt), 30, 40 + k, moss))
    for k in range(6): # splinters
        s = rng.uniform(2.1, 4, 3)
        save("rock_chips", k, draw(block(rng, s, 4), turn(rng.uniform(0, 6), rng.uniform(.2, .9)), 12, 70 + k))
    for k in range(5): # pieces of floor that are thrust up: tall blocks, leaning; the game shows only what is above the floor
        img = draw(block(rng, np.array([rng.uniform(3.6, 5.2), rng.uniform(12, 15), 4.]), 4), turn(rng.uniform(-.38, .38), rng.uniform(-.5, .5)), 34, 90 + k)
        save("floor_slabs", k, img[:, 7:27])

main()
