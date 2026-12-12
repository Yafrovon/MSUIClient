# Tagging-station renders -> one small sheet per subject for the vision pass.
#   python tools/model-census/sheets.py <shots dir> <out dir> [--delete-shots]
# Inputs (written by the script commands tag-shots / tag-snap):
#   gameplay-tag-<census index>-<side>-<stamp>.png       outside views      -> <index>.jpg (views side by side)
#   gameplay-tagin-<census index>-<set>-<side>-<stamp>.png  inside views    -> <index>-<set>.jpg (four directions, 2x2)
#   gameplay-tagfam-<first index>-<stamp>.png            a numbered family  -> <first index>.jpg (one wide picture)
# The top bar of the Creator UI is cropped away.
import glob, os, re, sys
from PIL import Image

shots, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
subjects = {}
for path in sorted(glob.glob(os.path.join(shots, "gameplay-tag*.png"))):
    name = os.path.basename(path)
    if m := re.match(r"gameplay-tag-(\d+)-(\d)-", name):
        subjects.setdefault((m.group(1), "out"), {})[m.group(2)] = path
    elif m := re.match(r"gameplay-tagin-(\d+)-(\d+)-(\d)-", name):
        subjects.setdefault((f"{m.group(1)}-{m.group(2)}", "in"), {})[m.group(3)] = path
    elif m := re.match(r"gameplay-tagfam-(\d+)-", name):
        subjects.setdefault((m.group(1), "fam"), {})["0"] = path

for (key, kind), views in sorted(subjects.items()):
    tiles = []
    for side in sorted(views):
        im = Image.open(views[side]).convert("RGB")
        w, h = im.size
        if kind == "out":
            im = im.crop((int(w * 0.12), int(h * 0.06), int(w * 0.88), int(h * 0.90)))   # drop the UI bar and the nearest foreground
            im.thumbnail((800, 800))
        elif kind == "in":
            im = im.crop((0, int(h * 0.06), w, h))
            im.thumbnail((800, 800))
        else:
            im = im.crop((0, int(h * 0.06), w, int(h * 0.86)))
            im.thumbnail((1600, 1600))
        tiles.append(im)
    cols = 2 if kind == "in" else len(tiles)
    rows = (len(tiles) + cols - 1) // cols
    tw, th = max(t.width for t in tiles), max(t.height for t in tiles)
    sheet = Image.new("RGB", (cols * tw + 8 * (cols - 1), rows * th + 8 * (rows - 1)), "black")
    for n, t in enumerate(tiles):
        sheet.paste(t, ((n % cols) * (tw + 8), (n // cols) * (th + 8)))
    sheet.save(os.path.join(out, f"{key}.jpg"), quality=85)
print(f"{len(subjects)} sheet(s) in {out}")
if "--delete-shots" in sys.argv:
    for f in glob.glob(os.path.join(shots, "gameplay-tag*")):
        os.remove(f)
