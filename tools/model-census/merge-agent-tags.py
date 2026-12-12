# Merge vision-pass batch results into MSUIClient/Data/model-index/ (every file sorted by model path).
#   python tools/model-census/merge-agent-tags.py <batch.json> [...]               -> agent-tags.json
#   python tools/model-census/merge-agent-tags.py --interiors <batch.json> [...]   -> interior-tags.json
# Outside batches: { "<census index>": { function[], race, condition, size, look[], features[], caption, confidence, note? } }.
# Interior batches: { "<census index>-<set>": { usable, function[], furnishings[], furnished, look[], caption, confidence, note? } }
#   stored as path -> { "<furnishing set name>": entry }.
#   python tools/model-census/merge-agent-tags.py --ground <batch.json> [...]      -> ground-tags.json
# Ground batches: { "<ground.json index>": { surface, words[], colour[], mood, made, detail[], caption, confidence, note? } }.
# Entries that fail validation are reported and skipped; existing entries for other models are kept.
import json, os, sys

root = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
index_dir = os.path.join(root, "MSUIClient", "Data", "model-index")
census = json.load(open(os.path.join(index_dir, "census.json"), encoding="utf-8"))
interiors, ground = "--interiors" in sys.argv, "--ground" in sys.argv
if ground:
    census = json.load(open(os.path.join(index_dir, "ground.json"), encoding="utf-8"))
out_path = os.path.join(index_dir, "ground-tags.json" if ground else "interior-tags.json" if interiors else "agent-tags.json")
store = json.load(open(out_path, encoding="utf-8")) if os.path.exists(out_path) else {}
MOODS = {"lush", "dry", "dead", "corrupted", "frozen", "scorched", "wet", "neutral"}
SIZES, CONF, FURNISHED = {"tiny", "small", "medium", "large", "huge"}, {"high", "medium", "low"}, {"furnished", "sparse", "empty", "wrecked"}

def lists(tags, *names):
    for f in names:
        assert isinstance(tags.get(f), list) and all(isinstance(x, str) for x in tags[f]), f + " must be a list of strings"

def texts(tags, *names):
    for f in names:
        assert isinstance(tags.get(f), str) and tags[f].strip(), f + " must be text"

merged, bad = 0, []
for batch in [a for a in sys.argv[1:] if not a.startswith("--")]:
    try:
        data = json.load(open(batch, encoding="utf-8"))
    except Exception as e:
        bad.append(f"{os.path.basename(batch)}: unreadable ({e})")
        continue
    for key, tags in data.items():
        try:
            assert isinstance(tags, dict), "not an object"
            if ground:
                entry = census[int(key)]
                lists(tags, "words", "colour", "detail")
                texts(tags, "surface", "mood", "made", "caption", "confidence")
                assert tags["words"], "words is empty"
                assert tags["mood"] in MOODS, "mood " + tags["mood"]
                assert tags["made"] in ("natural", "man-made"), "made " + tags["made"]
                assert tags["confidence"] in CONF, "confidence " + tags["confidence"]
                clean = {f: tags[f] for f in ("surface", "words", "colour", "mood", "made", "detail", "caption", "confidence")}
            elif interiors:
                index, set_index = (int(x) for x in key.split("-"))
                entry = census[index]
                lists(tags, "function", "furnishings", "look")
                texts(tags, "caption", "confidence", "furnished")
                assert tags["confidence"] in CONF, "confidence " + tags["confidence"]
                assert tags["furnished"] in FURNISHED, "furnished " + tags["furnished"]
                clean = {"usable": bool(tags.get("usable", True))}
                clean.update({f: tags[f] for f in ("function", "furnishings", "furnished", "look", "caption", "confidence")})
                set_name = entry["doodadSets"][set_index] if set_index < len(entry["doodadSets"]) else "default"
            else:
                entry = census[int(key)]
                lists(tags, "function", "look", "features")
                texts(tags, "race", "condition", "size", "caption", "confidence")
                assert tags["function"], "function is empty"
                assert tags["size"] in SIZES, "size " + tags["size"]
                assert tags["confidence"] in CONF, "confidence " + tags["confidence"]
                clean = {f: tags[f] for f in ("function", "race", "condition", "size", "look", "features", "caption", "confidence")}
        except Exception as e:
            bad.append(f"{os.path.basename(batch)} [{key}]: {e}")
            continue
        if isinstance(tags.get("note"), str) and tags["note"].strip():
            clean["note"] = tags["note"]
        clean["source"] = tags.get("source") or "vision pass"
        if interiors:
            store.setdefault(entry["path"], {})[set_name] = clean
        else:
            store[entry["path"]] = clean
        merged += 1
store = dict(sorted(store.items(), key=lambda kv: kv[0].lower()))
with open(out_path, "w", encoding="utf-8", newline="\n") as f:
    json.dump(store, f, indent=2, ensure_ascii=False)
    f.write("\n")
print(f"merged {merged} into {os.path.basename(out_path)}; {len(store)} model(s); {len(bad)} rejected")
for b in bad:
    print("  REJECTED", b)
