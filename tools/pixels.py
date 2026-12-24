"""Reads and writes small PNG pictures as numpy arrays (height, width, RGBA). Used by the make_*.py art scripts."""
import os, struct, zlib
import numpy as np

def load(path):
    data = open(path, "rb").read(); at = 8; packed = b""; palette = None; clear = b""
    while at < len(data):
        n, = struct.unpack(">I", data[at:at + 4]); kind = data[at + 4:at + 8]; body = data[at + 8:at + 8 + n]; at += 12 + n
        if kind == b"IHDR": w, h, depth, colour, _, _, laced = struct.unpack(">IIBBBBB", body)
        elif kind == b"IDAT": packed += body
        elif kind == b"PLTE": palette = body
        elif kind == b"tRNS": clear = body
    if depth != 8 or laced: raise ValueError(f"{path}: only plain 8-bit PNGs")
    ch = {6: 4, 2: 3, 3: 1, 0: 1, 4: 2}[colour]
    raw = zlib.decompress(packed); row = w * ch; out = np.zeros((h, row), int); above = np.zeros(row, int)
    for y in range(h):
        start = y * (row + 1); how = raw[start]; line = np.frombuffer(raw[start + 1:start + 1 + row], np.uint8).astype(int); now = np.zeros(row, int)
        for x in range(row):
            a = now[x - ch] if x >= ch else 0; b = above[x]; c = above[x - ch] if x >= ch else 0
            if how == 4:
                p = a + b - c; pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                add = a if pa <= pb and pa <= pc else b if pb <= pc else c
            else: add = (0, a, b, (a + b) // 2)[how]
            now[x] = (line[x] + add) & 255
        out[y] = above = now
    out = out.reshape(h, w, ch)
    if colour == 3:
        colours = np.frombuffer(palette, np.uint8).reshape(-1, 3); alpha = np.full(len(colours), 255); alpha[:len(clear)] = list(clear)
        return np.dstack([colours[out[:, :, 0]], alpha[out[:, :, 0]]]).astype(int)
    if ch == 4: return out
    if ch == 3: return np.dstack([out, np.full((h, w), 255)])
    raise ValueError(f"{path}: grey pictures are not used here")

def save(path, img):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w = img.shape[:2]
    raw = b"".join(b"\0" + img[y].astype(np.uint8).tobytes() for y in range(h))
    def chunk(kind, body): return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))
