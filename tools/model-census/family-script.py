# Prop families and building interiors: World Builder render scripts + the fact files the vision pass reads.
#   python tools/model-census/family-script.py props     <work dir> [--batch 30]
#   python tools/model-census/family-script.py interiors <work dir> [--batch 40]
#
# props: every world M2 of the census, grouped into FAMILIES (same top folder, path order) and cut into rows the station
#   shows as one numbered picture: at most 6 members (4 when they are under a yard), no member more than 3x the size of the first, row under 160 yd.
#   Output <work>/render.txt, <work>/families.json (family id -> member census indexes in number order),
#   <work>/batches/NN.facts.json (per family: members with path, size, placements, zones).
# interiors: every building with an interior viewpoint (census "inside"), four directions per furnishing set
#   (the default set and up to 3 named ones). Output <work>/render.txt, <work>/batches/NN.facts.json.
# After the run: python tools/model-census/sheets.py <work>/shots <work>/sheets --delete-shots
import json, os, sys

mode, work = sys.argv[1], os.path.abspath(sys.argv[2]).replace("\\", "/")
per = int(sys.argv[sys.argv.index("--batch") + 1]) if "--batch" in sys.argv else (30 if mode == "props" else 40)
root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
census = json.load(open(os.path.join(root, "MSUIClient", "Data", "model-index", "census.json"), encoding="utf-8"))
os.makedirs(work + "/batches", exist_ok=True)
head = ["map 1 -5850 -3550 -40", "wait 6", "goto -5850 -3550 ground", "hour 12", "panel none", "tag-origin"]
shots = work + "/shots"

def write_batches(items):
    for b in range(0, len(items), per):
        json.dump(dict(items[b:b + per]), open(f"{work}/batches/{b // per:02d}.facts.json", "w", encoding="utf-8", newline="\n"), indent=1)
    return (len(items) + per - 1) // per

if mode == "props":
    folders = {}
    for i, m in enumerate(census):
        if m["kind"] == "m2" and not m["missing"]:
            folders.setdefault(chr(92).join(m["path"].split(chr(92))[:3]).lower(), []).append((i, m))
    families = []
    for folder in sorted(folders):
        # Smallest first, so a row holds props of one scale and every one of them is readable in the picture.
        row, width = [], 0.0
        for i, m in sorted(folders[folder], key=lambda im: (max(im[1]["reach"], 0.3), im[1]["path"].lower())):
            size = max(m["reach"], 0.3)
            e, top = m["size"], m["top"]
            ups = [x for x in e if abs(x - top) <= max(0.15 * top, 0.15)]
            foot = max(sorted(e, key=lambda x: x != max(ups))[1:]) if ups else min(2 * m["reach"], max(e) * 1.4)
            cell = max(1.15 * foot, 0.6) + 0.5
            first = max(row[0][1]["reach"], 0.3) if row else size
            limit = 4 if first < 1.0 else 6          # the smaller the props, the fewer share a picture
            if row and (len(row) >= limit or width + cell > 160 or size > 3 * first):
                families.append(row)
                row, width = [], 0.0
            row.append((i, m))
            width += cell
        if row:
            families.append(row)
    lines, index, facts = list(head), {}, []
    for fam in families:
        fid = f"{fam[0][0]:04d}"
        index[fid] = [i for i, _ in fam]
        lines += ["tag-family " + ",".join(str(i) for i, _ in fam), "wait 2.5", f"tag-snap {shots}"]
        facts.append((fid, {"folder": chr(92).join(fam[0][1]["path"].split(chr(92))[:3]), "members": [
            {"number": n + 1, "index": i, "file": chr(92).join(m["path"].split(chr(92))[3:]), "sizeYards": m["size"],
             "stockPlacements": m["placements"], "zonesUsedIn": m["zones"]} for n, (i, m) in enumerate(fam)]}))
    lines.append("quit")
    open(work + "/render.txt", "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
    json.dump(index, open(work + "/families.json", "w", encoding="utf-8", newline="\n"))
    print(f"{sum(len(f) for f in families)} prop(s) in {len(families)} family row(s), {write_batches(facts)} batch(es); script {work}/render.txt")
else:
    lines, facts = list(head), []
    for i, m in enumerate(census):
        if m["kind"] != "wmo" or m["missing"] or not m.get("inside"):
            continue
        sets = list(range(min(len(m["doodadSets"]), 4))) or [0]
        lines += [f"tag-show {i}", "wait 1.0"]
        for s in sets:
            if s > 0:
                lines.append(f"tag-set {s}")
            for side in range(4):
                lines += [f"tag-inside {side}", f"tag-snap {shots}"]
            facts.append((f"{i:04d}-{s}", {"index": i, "path": m["path"], "furnishingSet": m["doodadSets"][s] if s < len(m["doodadSets"]) else "",
                                         "allFurnishingSets": m["doodadSets"], "roomsYards": m.get("rooms"), "blizzardNames": m["areaNames"],
                                         "sizeYards": m["size"], "zonesUsedIn": m["zones"]}))
    lines.append("quit")
    open(work + "/render.txt", "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
    print(f"{len(facts)} interior sheet(s) over {len(set(f[1]['index'] for f in facts))} building(s), {write_batches(facts)} batch(es); script {work}/render.txt")
