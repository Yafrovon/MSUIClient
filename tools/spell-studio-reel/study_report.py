"""Audit labeled 5875 screenshots against actual Studio reel takes. Pillow required."""
import argparse
import csv
import json
from pathlib import Path
from PIL import Image


def decode(im):
    x = im.height*10/768
    dots = [im.getpixel((int(x*(i+.5)), int(x*.5)))[:3] for i in range(13)]
    if dots[0] != (255, 0, 255) or dots[12] not in [(255, 0, 255), (255, 255, 0)]:
        return None
    if not all(dot in [(0, 0, 0), (0, 255, 255)] for dot in dots[1:12]):
        return None
    index, phase = divmod(sum((dots[i][1] > 127) << (i-1) for i in range(1, 12)), 8)
    return index, phase + (8 if dots[12][1] else 0)


def phases(c, second, trials=None, plan=None, spaced=()):
    requested = [False, c["pre"], True, c["impact"] and c["speed"] > 0, c["state"],
                 second, second and c["missile"]]
    if trials:
        requested[1] = requested[1] or plan["castMs"] > 0
        requested.append(str(c["index"]) in trials)
    return [i for i, v in enumerate(requested) if v] + ([8, 9] if c["index"] in spaced else [])


def scan(folder, cases, second=False):
    found = {}
    for path in sorted(folder.glob("*.tga")):
        with Image.open(path) as im:
            code = decode(im)
        if code and 1 <= code[0] <= len(cases) and code[1]:
            found[code] = path
    wanted = [(c["index"], phase) for c in cases for phase in phases(c, second)]
    missing = [k for k in wanted if k not in found]
    print(f"{len(wanted)-len(missing)}/{len(wanted)} requested samples, {len(found)} distinct labels")
    return found, missing


def flags(p, c):
    issues = []
    if p["held"] or p["volley"]:
        issues.append("attachment")
    if p["volley"]:
        issues.append("volley")
    if p["path"] != "Straight" or p["pace"] != "Auto" or p["formation"]:
        issues.append("flight")
    if p["ground"]:
        issues.append("ground")
    if p["after"] or p["channel"]:
        issues.append("follow-up")
    if p["dash"] or p["melee"]:
        issues.append("movement" if p["dash"] else "melee")
    if p["imbue"] or p["ward"]:
        issues.append("aura")
    if p["ray"] or p["strands"]:
        issues.append("beam")
    if c["area"]:
        issues.append("area")
    return issues


def read_reels(folder, prefix="parity"):
    reels = {}
    for meta in sorted(folder.glob(prefix+"[0-9][0-9][0-9]/reel.json")):
        data = json.loads(meta.read_bytes())
        frames = sorted((meta.parent/"dumps").glob("gameplay-studio-reel-*.jpg"))
        n = data["frames"]
        assert len(frames) == len(data["takes"])*n
        assert all(int(p.name.split("-")[3]) == i for i, p in enumerate(frames))
        for index, name in enumerate(data["takes"]):
            if prefix in ("mount", "retest"):
                name = int(name.split()[0])
            if name in reels:
                raise ValueError(f"Duplicate take: {name}")
            reels[name] = frames[index*n:(index+1)*n]
    return reels


def render(study, cases, found, reels, second, trials, mounted, observations, examples, spaced, retests):
    plans = json.loads((study/"plans.json").read_bytes())
    assert len(plans) == len(cases)
    dest = study/"report"
    assets = dest/"frames"
    assets.mkdir(parents=True, exist_ok=True)
    rows = []
    items = []
    names = {1: "Charge proxy", 2: "Early", 3: "Contact", 4: "Aura proxy",
             5: "Late", 6: "Oblique", 7: "Release test", 8: "Spaced early", 9: "Spaced late"}
    for c, p in zip(cases, plans):
        i, name = c["index"], c["name"]
        assert name == p["name"]
        tag, check = p["tag"], p["check"]
        requested = phases(c, second, trials, p, spaced)
        sampled = [k for k in requested if (i, k) in found]
        reel = reels.get(name, [])
        before = mounted.get(c["main"], [])
        archive = retests.get(c["main"], before)
        note = observations.get(c["sha256"], {})
        if note and (note["starter"] != name or int(note["index"]) != i):
            raise ValueError(f"Observation mismatch for {name}")
        extra = examples.get(c["sha256"], {})
        variants = [7] if (i, 7) in found else []
        change = trials.get(str(i), "")
        issues = flags(p, c)
        if c["missile"] and "cast" not in c["phases"]:
            issues.append("inherited release")
        if change.startswith("animation"):
            issues.append("release timing")
        if note.get("overlap"):
            issues.append("possible overlap")
        if extra:
            issues.append("spellbook cast")
        if i in spaced:
            issues.append("spaced retake")
        if c["main"] in retests:
            issues.append("archive retest")
        rows.append([i, name, c["source"], c["main"], p["path"] if c["missile"] else "",
                     tag, " | ".join(issues), len(sampled), len(requested), len(reel), len(archive),
                     change if variants else "", note.get("observed", ""), note.get("overlap", ""),
                     c["sha256"]])
        pictures = []
        for phase in [1, 2, 6, 7, 3, 5, 4, 8, 9]:
            if phase not in sampled:
                continue
            path = found[i, phase]
            out = assets/f"{i:03}-{phase}-{path.stem}.jpg"
            if not out.exists():
                with Image.open(path) as im:
                    im.convert("RGB").save(out, quality=95)
            label = change if phase == 7 and change else names[phase]
            if phase in (8, 9) and change.startswith("animation"):
                label += " (53)"
            pictures.append([label, "frames/"+out.name])
        for label, src in extra.get("stills", {}).items():
            path = Path(src)
            out = assets/f"{i:03}-cast-{path.stem}.jpg"
            with Image.open(path) as im:
                im.convert("RGB").save(out, quality=95)
            pictures.append([label, "frames/"+out.name])
        films = {"Studio": reel}
        if archive:
            films["Packed study"] = archive
        if c["main"] in retests:
            films["Before preview fix"] = before
        for label, (tag_dir, first, count) in extra.get("reels", {}).items():
            frames = sorted((Path(tag_dir)/"dumps").glob("gameplay-studio-reel-*.jpg"))
            films[label] = frames[first:first+count]
            assert len(films[label]) == count
        clips = {label: [path.absolute().as_uri() for path in frames] for label, frames in films.items()}
        items.append(dict(n=i, name=name, intent=p["intent"], tag=tag, check=check,
                          route=p["path"] if c["missile"] else "", issues=issues, og=pictures,
                          observed=note.get("observed", ""), films=clips, cast=p["castMs"],
                          speed=c["speed"], carrier=c["main"]))
    with (dest/"coverage.csv").open("w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f, lineterminator="\n")
        writer.writerow(["index", "starter", "source", "visual_carrier", "studio_flight", "review",
                         "checks", "native_samples", "expected", "studio_frames", "packed_frames",
                         "release_control", "observed", "overlap", "export_sha256"])
        writer.writerows(rows)
    template = Path(__file__).with_name("study_view.html").read_text(encoding="utf-8")
    (dest/"index.html").write_text(template.replace("/*DATA*/[]", json.dumps(items).replace("<", "\\u003c")),
                                   encoding="utf-8")
    print(len(reels), "Studio reels,", sum(len(v) for v in reels.values()), "frames")
    if len(reels) != len(cases) or any(row[9] == 0 for row in rows):
        raise SystemExit("Studio coverage incomplete")
    if mounted:
        print(len(mounted), "packed reels,", sum(map(len, mounted.values())), "frames")
        if set(mounted) != {c["main"] for c in cases}:
            raise SystemExit("Packed coverage incomplete")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("study", type=Path)
    parser.add_argument("screenshots", type=Path)
    parser.add_argument("--reels", type=Path)
    parser.add_argument("--second", action="store_true")
    parser.add_argument("--variants", type=Path)
    parser.add_argument("--spaced", type=Path, help="JSON array of indices replayed after clearance")
    parser.add_argument("--mounted", action="store_true", help="Require mountNNN archive reels")
    parser.add_argument("--retest", action="store_true", help="Show retestNNN alongside previous mounted takes")
    parser.add_argument("--observations", type=Path, help="Reviewed CSV for this exact run only")
    parser.add_argument("--examples", type=Path, help="Local cast stills and reels by export digest")
    args = parser.parse_args()
    if args.mounted and not args.reels:
        parser.error("--mounted requires --reels")
    if args.retest and not args.mounted:
        parser.error("--retest requires --mounted")
    cases = json.loads((args.study/"cases.json").read_bytes())
    found, missing = scan(args.screenshots, cases, args.second)
    retries = sorted({i for i, phase in missing if phase <= 4})
    (args.study/"Retakes.lua").write_text("StudyRetakes = {" + ",".join(map(str, retries)) + "}\n")
    trials = json.loads(args.variants.read_bytes()) if args.variants else {}
    spaced = json.loads(args.spaced.read_bytes()) if args.spaced else []
    if spaced:
        if len(set(spaced)) != len(spaced) or not set(spaced) <= {c["index"] for c in cases}:
            raise ValueError("Invalid spaced sequence")
        missing.extend((i, k) for i in spaced for k in (8, 9) if (i, k) not in found)
    if trials:
        missing.extend((int(i), 7) for i in trials if (int(i), 7) not in found)
        plans = json.loads((args.study/"plans.json").read_bytes())
        missing.extend((i, 1) for i, p in enumerate(plans, 1) if p["castMs"] and (i, 1) not in found)
        expected = sum(len(phases(c, args.second, trials, p, spaced)) for c, p in zip(cases, plans))
        print(f"{expected-len(missing)}/{expected} including comparison samples")
    if missing:
        print("Missing", missing[:40])
    if args.reels:
        notes = {}
        if args.observations:
            with args.observations.open(encoding="utf-8-sig", newline="") as file:
                notes = {row["export_sha256"]: row for row in csv.DictReader(file)}
            if set(notes) != {c["sha256"] for c in cases}:
                raise ValueError("Observations belong to different exports")
        examples = json.loads(args.examples.read_bytes()) if args.examples else {}
        mounted = read_reels(args.reels, "mount") if args.mounted else {}
        if args.mounted and not mounted:
            raise SystemExit("No archive reels")
        retests = read_reels(args.reels, "retest") if args.retest else {}
        if args.retest and (not retests or not retests.keys() <= mounted.keys()):
            raise SystemExit("Missing or unrelated archive retest")
        render(args.study, cases, found, read_reels(args.reels), args.second, trials,
               mounted, notes, examples, spaced, retests)
    if missing:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
