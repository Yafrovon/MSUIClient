# Write a World Builder script that renders census models for the vision pass, and the batch fact files the pass reads.
#   python tools/model-census/render-script.py <work dir> [--kind wmo|m2] [--min 15] [--max 60] [--batch 40] [--only-untagged]
# Output: <work>/render.txt (run with tools/worldpack/launch-wb.ps1), <work>/batches/NN.facts.json.
# After the run: python tools/model-census/sheets.py <work>/shots <work>/sheets --delete-shots
import json, os, sys

def arg(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default

work = os.path.abspath(sys.argv[1]).replace("\\", "/")
kind, lo, hi, per = arg("--kind", "wmo"), float(arg("--min", 15)), float(arg("--max", 60)), int(arg("--batch", 40))
root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
index_dir = os.path.join(root, "MSUIClient", "Data", "model-index")
census = json.load(open(os.path.join(index_dir, "census.json"), encoding="utf-8"))
tagged = json.load(open(os.path.join(index_dir, "agent-tags.json"), encoding="utf-8")) if "--only-untagged" in sys.argv else {}

picked = []
for i, m in enumerate(census):
    if m["missing"] or m["kind"] != kind or m["path"] in tagged:
        continue
    side = max(m["size"][0], m["size"][1]) if kind == "wmo" else max(m["size"])
    if lo <= side < hi:
        picked.append((i, m))

os.makedirs(work + "/batches", exist_ok=True)
lines = ["map 1 -5850 -3550 -40", "wait 6", "goto -5850 -3550 ground", "hour 12", "panel none", "tag-origin"]
for i, m in picked:
    lines += [f"tag-show {i}", "wait 1.5", f"tag-shots {work}/shots"]
lines.append("quit")
open(work + "/render.txt", "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
for b in range(0, len(picked), per):
    facts = {str(i): {"path": m["path"], "sizeYards": m["size"], "hasInterior": m["interiorGroups"] > 0,
                      "doorwaysOrOpenings": m["portals"], "furnishingSets": m["doodadSets"][1:], "blizzardNames": m["areaNames"],
                      "stockPlacements": m["placements"], "zonesUsedIn": m["zones"]} for i, m in picked[b:b + per]}
    json.dump(facts, open(f"{work}/batches/{b // per:02d}.facts.json", "w", encoding="utf-8", newline="\n"), indent=1)
print(f"{len(picked)} model(s), {(len(picked) + per - 1) // per} batch(es); script {work}/render.txt")
