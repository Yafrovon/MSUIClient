# Ground textures -> numbered contact sheets + fact files for the vision pass.
#   dotnet run -c Release --project tools/model-census -- --ground --thumbs <work>/thumbs
#   python tools/model-census/ground-sheets.py <work> [--batch 9]
# Reads MSUIClient/Data/model-index/ground.json and <work>/thumbs/<index>.bmp; writes <work>/sheets/NN.jpg (12 textures,
# 4 x 3, each with its ground.json index painted on it) and <work>/batches/NN.facts.json (--batch sheets per file,
# keyed by ground.json index). Deletes the thumbs.
import json, os, sys, shutil
from PIL import Image, ImageDraw, ImageFont

work = os.path.abspath(sys.argv[1])
per = int(sys.argv[sys.argv.index("--batch") + 1]) if "--batch" in sys.argv else 9
root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
ground = json.load(open(os.path.join(root, "MSUIClient", "Data", "model-index", "ground.json"), encoding="utf-8"))
os.makedirs(work + "/sheets", exist_ok=True)
os.makedirs(work + "/batches", exist_ok=True)
try:
    font = ImageFont.truetype("arialbd.ttf", 34)
except OSError:
    font = ImageFont.load_default()
ids = [i for i, g in enumerate(ground) if not g["missing"] and os.path.exists(f"{work}/thumbs/{i:04d}.bmp")]
sheets = [ids[n:n + 12] for n in range(0, len(ids), 12)]
for s, members in enumerate(sheets):
    sheet = Image.new("RGB", (4 * 392 + 8, 3 * 392 + 8), "black")
    for n, i in enumerate(members):
        # 384 px tile showing the texture tiled 1.5 times, so its repeat and seams are visible.
        t = Image.open(f"{work}/thumbs/{i:04d}.bmp").convert("RGB").resize((256, 256))
        tile = Image.new("RGB", (384, 384))
        for x in (0, 256):
            for y in (0, 256):
                tile.paste(t, (x, y))
        d = ImageDraw.Draw(tile)
        d.rectangle((0, 0, 92, 44), fill="black")
        d.text((6, 3), str(i), fill=(255, 224, 64), font=font)
        sheet.paste(tile, (8 + (n % 4) * 392, 8 + (n // 4) * 392))
    sheet.save(f"{work}/sheets/{s:02d}.jpg", quality=88)
for b in range(0, len(sheets), per):
    facts = {}
    for s in range(b, min(b + per, len(sheets))):
        for i in sheets[s]:
            g = ground[i]
            facts[str(i)] = {"sheet": f"{s:02d}.jpg", "path": g["path"], "averageColourRGB": g["averageColour"],
                             "chunksPainted": g["chunks"], "asBaseLayer": g["baseChunks"], "zonesUsedIn": g["zones"]}
    json.dump(facts, open(f"{work}/batches/{b // per:02d}.facts.json", "w", encoding="utf-8", newline="\n"), indent=1)
shutil.rmtree(work + "/thumbs")
print(f"{len(ids)} texture(s) on {len(sheets)} sheet(s), {(len(sheets) + per - 1) // per} batch(es)")
