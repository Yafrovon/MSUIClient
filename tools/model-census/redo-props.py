# Second pass for props: the rows that still need a (better) picture.
#   python tools/model-census/redo-props.py <first work dir> <new work dir> [--batch 30] [--wide <render log> <yards>]
# --wide: a row whose members all have a tag is redone only if that log shows its camera stood farther than <yards>
# (the rows a camera fix can improve; an invisible effect stays low however often it is rendered).
# Takes every row of <first work>/families.json that has a member with no agent tag, with a low-confidence tag, or
# with a note about framing (cut off, out of frame, too close, no number tag), and writes <new work>/render.txt and
# <new work>/batches/NN.facts.json for them (same row ids, same member numbers).
import json, os, re, sys

first, work = os.path.abspath(sys.argv[1]).replace("\\", "/"), os.path.abspath(sys.argv[2]).replace("\\", "/")
per = int(sys.argv[sys.argv.index("--batch") + 1]) if "--batch" in sys.argv else 30
root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
index = os.path.join(root, "MSUIClient", "Data", "model-index")
census = json.load(open(os.path.join(index, "census.json"), encoding="utf-8"))
tags = json.load(open(os.path.join(index, "agent-tags.json"), encoding="utf-8"))
families = json.load(open(first + "/families.json"))
far = None
if "--wide" in sys.argv:
    k = sys.argv.index("--wide")
    far, limit = {}, float(sys.argv[k + 2])
    for line in open(sys.argv[k + 1], encoding="utf-8", errors="ignore"):
        m = re.search(r"family of \d+: (\d+)[\d,]* row \d+ yd, camera (\d+) yd", line)
        if m: far[m.group(1).zfill(4)] = float(m.group(2))
framing = re.compile(r"camera|only (a|the|part)|partly|partial|cut off|cut at|out of frame|off-frame|off the (left|right)|too close|no number|not in (frame|view)|outside the (picture|frame)|cropped|sliver", re.I)

def needs(i):
    t = tags.get(census[i]["path"])
    return t is None or t["confidence"] == "low" or framing.search(t.get("note", "")) is not None

os.makedirs(work + "/batches", exist_ok=True)
shots = work + "/shots"
lines = ["map 1 -5850 -3550 -40", "wait 6", "goto -5850 -3550 ground", "hour 12", "panel none", "tag-origin"]
facts, untagged, low = [], 0, 0
for fid, members in families.items():
    if not any(needs(i) for i in members):
        continue
    if far is not None and all(census[i]["path"] in tags for i in members) and far.get(fid, 0.0) <= limit:
        continue
    untagged += sum(census[i]["path"] not in tags for i in members)
    low += sum(census[i]["path"] in tags and needs(i) for i in members)
    lines += ["tag-family " + ",".join(map(str, members)), "wait 2.5", f"tag-snap {shots}"]
    first_m = census[members[0]]
    facts.append((fid, {"folder": chr(92).join(first_m["path"].split(chr(92))[:3]), "members": [
        {"number": n + 1, "index": i, "file": chr(92).join(census[i]["path"].split(chr(92))[3:]), "sizeYards": census[i]["size"],
         "stockPlacements": census[i]["placements"], "zonesUsedIn": census[i]["zones"],
         "earlierGuess": (tags.get(census[i]["path"]) or {}).get("caption")} for n, i in enumerate(members)]}))
lines.append("quit")
open(work + "/render.txt", "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
for b in range(0, len(facts), per):
    json.dump(dict(facts[b:b + per]), open(f"{work}/batches/{b // per:02d}.facts.json", "w", encoding="utf-8", newline="\n"), indent=1)
print(f"{len(facts)} row(s) to redo ({untagged} untagged prop(s), {low} low or mis-framed), {(len(facts) + per - 1) // per} batch(es); script {work}/render.txt")
