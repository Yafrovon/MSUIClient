"""Build a second, local-only release test. Layer it above the exact study kit table.
The same carrier, speed, missile, target and impact remain in use. No Core edits.
"""
import json
from pathlib import Path
import sys
from vanilla_study import Table


def prepare(study, kit_dir, out, archive=False):
    cases = json.loads((study/"cases.json").read_bytes())
    plans = json.loads((study/"plans.json").read_bytes())
    original = study/"overlay"
    spell = Table(lambda p: (original/p).read_bytes(), "Spell", 173)
    visuals = Table(lambda p: (original/p).read_bytes(), "SpellVisual", 16)
    kits = Table(lambda p: (kit_dir/p).read_bytes(), "SpellVisualKit", 35)
    effects = Table(lambda p: (original/p).read_bytes(), "SpellVisualEffectName", 5)
    # Each higher priority DBC replaces the entire table. Refuse a baseline
    # that omits or changes any carrier kit before allocating inherited IDs.
    raw_kits = Table(lambda p: (original/p).read_bytes(), "SpellVisualKit", 35)
    def verify_carriers():
        seen = set()
        for case in cases:
            for carrier in (case["pre"], case["main"], case["state"]):
                if not carrier:
                    continue
                if carrier in seen:
                    raise ValueError(f"Duplicate carrier {carrier}")
                seen.add(carrier)
                vis = visuals.rows[spell.rows[carrier][115]]
                for kit in vis[1:6]:
                    if kit and kits.rows.get(kit) != raw_kits.rows[kit]:
                        raise ValueError(f"Wrong kit overlay for carrier {carrier}, kit {kit}")
    verify_carriers()
    def restore_effect(effect_id, models):
        if effect_id in (0, 0xffffffff):
            return effect_id
        row = effects.rows[effect_id].copy()
        start = row[2]
        path = effects.strings[start:effects.strings.index(0, start)].decode("ascii")
        key = path.lower().replace(".mdx", ".m2")
        if key in models:
            row[2] = effects.string(models[key])
            return effects.add(row[1:])
        return effect_id

    def restore_kit(kit_id, models):
        row = kits.rows[kit_id].copy()
        for field in range(3, 13):
            row[field] = restore_effect(row[field], models)
        return kits.add(row[1:])

    variants = {}
    charges = {}
    next_id = iter(i for i, row in sorted(spell.rows.items())
                   if 21000 < i < 28000 and row[7] == 0 and i not in kits.rows)
    for c in cases:
        idx = c["index"]
        v = visuals.rows[spell.rows[c["main"]][115]]
        source = visuals.rows[spell.rows[c["source"]][115]]
        if not c["pre"] and plans[idx-1]["castMs"] and source[1]:
            num = next(next_id)
            row = spell.rows[c["source"]].copy()
            vis = [0]*16
            vis[2] = restore_kit(source[1], c["models"])
            row[0], row[37], row[115] = num, 0, visuals.add(vis[1:])
            spell.rows[num][:] = row
            charges[idx] = num
        restored = []
        for column, stage in [(2, "cast"), (3, "impact")]:
            if not v[column] and source[column]:
                v[column] = restore_kit(source[column], c["models"])
                restored.append(stage)
        if not c["missile"] and source[7] and c["speed"] > 0:
            v[6:11] = source[6:11]
            v[7] = restore_effect(v[7], c["models"])
            restored.append("missile")
        if archive:
            # Reassemble the split proxies for the offline MSUIClient loop.
            # Retain the recipe's actual release animation, including the
            # nine cases that the separate 5875 control deliberately varies.
            row = spell.rows[c["main"]]
            for name, column in (("castingTimeIndex", 18), ("durationIndex", 30)):
                if name in c["rules"]:
                    row[column] = c["rules"][name]
            for column, proxy in [(1, c["pre"] or charges.get(idx)), (4, c["state"])]:
                if proxy:
                    v[column] = visuals.rows[spell.rows[proxy][115]][2]
                elif source[column]:
                    v[column] = restore_kit(source[column], c["models"])
            if source[5]:
                v[5] = restore_kit(source[5], c["models"])
            continue
        if restored:
            variants[idx] = "inherited " + " + ".join(restored)
        elif c["missile"] and kits.rows[v[2]][2] in (46, 49, 55):
            old = kits.rows[v[2]]
            variant = old.copy()
            variant[2] = 53
            v[2] = kits.add(variant[1:])
            variants[idx] = f"animation {old[2]} to 53"
        elif idx in (8, 10, 224):
            variants[idx] = "unchanged control"
    assert kits.last < 18000
    for case in cases:
        vis = visuals.rows[spell.rows[case["main"]][115]]
        for kit in vis[1:6]:
            if kit:
                for effect in kits.rows[kit][3:13]:
                    if effect not in (0, 0xffffffff) and effect not in effects.rows:
                        raise ValueError(f"Missing effect {effect} in kit {kit}")
        if vis[6] and vis[7] not in effects.rows:
            raise ValueError(f"Missing missile in visual {vis[0]}")
    root = out/"overlay"
    root.mkdir(parents=True)
    for table in (spell, visuals, kits, effects):
        table.write(root)
    if archive:
        print(len(cases), "offline archive cases assembled")
        return
    (out/"variants.json").write_text(json.dumps(variants, indent=2))
    (out/"Variants.lua").write_text("StudyVariants = {" + ",".join(map(str, variants)) + "}\n"
        + "StudyCharges = {" + ",".join(f"[{i}]={num}" for i, num in charges.items()) + "}\n")
    print(len(variants), "paired observations requested")


if __name__ == "__main__":
    if len(sys.argv) != 4 and not (len(sys.argv) == 5 and sys.argv[4] == "--archive"):
        sys.exit("study_release.py STUDY TOP_KIT_OVERLAY FRESH_OUTPUT [--archive]")
    prepare(*map(Path, sys.argv[1:4]), archive=len(sys.argv) == 5)
