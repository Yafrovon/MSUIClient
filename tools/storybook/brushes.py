"""Cuts brushwork out of a painted picture and quilts it into seamless tiles for Storybook.

    python tools/storybook/brushes.py <picture> <out.png>

A tile holds how a dab differs from the paint around it, per colour channel, as sqrt(ratio / 4).
The shader multiplies the scene's own light with it. Two rows: how a material looks in light, and
in shade, where few dabs catch any. Quilting after Efros and Freeman, "Image Quilting" (2001).
"""
import sys
import numpy as np
from PIL import Image, ImageFilter

TILE = 128
WIDE, FINE = (40, 8), (20, 4)      # patch and overlap. Narrow walls and posts only have room for small ones
# Rectangles in the 1448x1086 study, clear of its people and windows: light, then shade.
SOURCES = [
    ("grass", WIDE, [(478, 640, 645, 738), (1085, 690, 1185, 745), (800, 545, 880, 600), (560, 480, 610, 520)],
                    [(1040, 575, 1095, 640), (300, 505, 400, 540), (870, 610, 985, 650), (1000, 600, 1040, 640)]),
    ("earth", WIDE, [(560, 845, 700, 955), (780, 800, 960, 950), (700, 540, 800, 600)],
                    [(440, 850, 560, 950), (960, 790, 1040, 900)]),
    ("leaves", WIDE, [(1015, 335, 1180, 395), (525, 330, 610, 385)], [(1000, 405, 1180, 490), (530, 385, 620, 430)]),
    ("stone", FINE, [(752, 262, 773, 372), (822, 262, 842, 370), (908, 290, 930, 372), (650, 335, 690, 362)],
                    [(792, 330, 822, 372), (848, 372, 890, 394), (700, 345, 726, 400), (884, 300, 905, 372)]),
    ("slate", FINE, [(825, 236, 895, 258), (655, 304, 705, 326)], [(825, 236, 895, 258), (655, 304, 705, 326)]),
    ("wood", FINE, [(1324, 640, 1348, 725), (94, 255, 120, 330)], [(94, 350, 120, 535), (1108, 525, 1138, 585)]),
    ("thatch", WIDE, [(268, 342, 410, 390)], [(268, 342, 410, 390)]),
    ("rock", WIDE, [(500, 262, 610, 302), (350, 265, 440, 305)], [(440, 280, 520, 320), (380, 278, 480, 318)]),
]


def flat(rect):
    """Dabs relative to the paint around them, so a bright corner of a sample does not stay a bright corner."""
    x0, y0, x1, y1 = rect
    big = picture.crop((x0 - 24, y0 - 24, x1 + 24, y1 + 24))
    low = np.asarray(big.filter(ImageFilter.GaussianBlur(9)), np.float32)[24:-24, 24:-24] + 6
    return (np.asarray(big, np.float32)[24:-24, 24:-24] + 6) / low


def cut(err):
    """The path from top to bottom of an overlap along which two patches differ least."""
    cost = err.copy()
    for i in range(1, len(cost)):
        p = np.pad(cost[i - 1], 1, constant_values=np.inf)
        cost[i] += np.minimum(np.minimum(p[:-2], p[1:-1]), p[2:])
    at = np.zeros(len(cost), int)
    at[-1] = cost[-1].argmin()
    for i in range(len(cost) - 2, -1, -1):
        lo = max(0, at[i + 1] - 1)
        at[i] = lo + cost[i, lo:at[i + 1] + 2].argmin()
    return at


def quilt(samples, seed, BLOCK, LAP):
    dice = np.random.default_rng(seed)
    step = BLOCK - LAP
    small = [np.pad(s, ((0, max(0, BLOCK - s.shape[0])), (0, max(0, BLOCK - s.shape[1])), (0, 0)), mode="reflect") for s in samples]
    area = np.array([s.shape[0] * s.shape[1] for s in small], float)
    pool = []
    for _ in range(900):
        s = small[dice.choice(len(small), p=area / area.sum())]
        y, x = dice.integers(0, s.shape[0] - BLOCK + 1), dice.integers(0, s.shape[1] - BLOCK + 1)
        q = s[y:y + BLOCK, x:x + BLOCK]
        pool.append(q)
    pool = np.stack(pool)
    out, done = np.ones((TILE, TILE, 3), np.float32), np.zeros((TILE, TILE), bool)
    for y in range(0, TILE, step):
        for x in range(0, TILE, step):
            iy, ix = np.ix_((y + np.arange(BLOCK)) % TILE, (x + np.arange(BLOCK)) % TILE)
            here, known = out[iy, ix], done[iy, ix]
            gap = ((pool - here) ** 2).sum(-1) * known
            score = gap.sum((1, 2))
            pick = dice.choice(np.argsort(score)[:6])
            e, keep = gap[pick], np.zeros((BLOCK, BLOCK), bool)       # keep = what lies there already
            for side in range(4):
                r = np.rot90(e, side), np.rot90(known, side), np.rot90(keep, side)
                if not r[1][:, :LAP].all(): continue
                path = cut(r[0][:, :LAP])
                r[2][:, :LAP] |= np.arange(LAP)[None] < path[:, None]
            keep &= known
            out[iy, ix] = np.where(keep[..., None], here, pool[pick])
            done[iy, ix] = True
    return out / out.mean((0, 1))


picture = Image.open(sys.argv[1]).convert("RGB")
sheet = np.zeros((TILE * 2, TILE * len(SOURCES), 3), np.float32)
for i, (name, size, light, shade) in enumerate(SOURCES):
    for j, rects in enumerate((light, shade)):
        t = quilt([flat(r) for r in rects], i * 7 + j, *size)
        sheet[j * TILE:(j + 1) * TILE, i * TILE:(i + 1) * TILE] = t
        paint = np.concatenate([np.asarray(picture.crop(r), float).reshape(-1, 3) for r in rects]).mean(0) / 255
        print(f"{name:7}{'shade' if j else 'light'}  colour {paint.round(3)}  spread {t.std((0, 1)).round(2)}")
Image.fromarray((np.sqrt(sheet.clip(0, 4) / 4) * 255 + .5).astype(np.uint8)).save(sys.argv[2], optimize=True)
