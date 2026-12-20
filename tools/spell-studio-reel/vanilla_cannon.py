"""Bake the stock 10-round Rapid Fire Cannon export into two Completer entries.

Run with studio-entry.json and an output directory. Complete round.json once,
then rerun with --round-id NUMBER to link cannon.json to that realm's round.
This tool only writes files. It does not publish or guess custom spell IDs.
"""
import argparse
import base64
import copy
import json
from pathlib import Path
import struct


def add_tracers(data):
    """Emit the first part of each shot directly from the firing bore.
    Three overlapping paths cover 480 ms of travel at 24 yd/s. Fade out
    before the 14-yard reference plane. Core owns the actual target hit.
    """
    def u(at):
        return struct.unpack_from("<I", data, at)[0]

    def append(blob):
        data.extend(bytes(-len(data) % 4))
        start = len(data)
        data.extend(blob)
        return start

    def extend(header, stride, count, extra):
        size, start = u(header), u(header + 4)
        assert len(extra) == stride * count
        at = append(data[start:start + size * stride] + extra)
        struct.pack_into("<II", data, header, size + count, at)

    def track(times, fmt, keys):
        assert len(times) == len(keys) and all(a < b for a, b in zip(times, times[1:]))
        n = len(keys)
        ranges = append(struct.pack("<6I", 0, 0, 0, n-1, 0, 0)) + 8
        stamps = append(struct.pack(f"<{n}I", *times))
        values = append(b"".join(struct.pack("<" + fmt, *key) for key in keys))
        return struct.pack("<Hh6I", 1, -1, 1, ranges, n, stamps, n, values)

    pattern = [(0, 0), (-.34, .45), (-.45, .86), (.21, .54), (.48, -.12),
               (.07, -.46), (-.51, .18), (.18, .76), (.57, .32), (-.16, -.12)]
    view = u(80)
    vertices, triangles, bones, sections, batches, colours = (bytearray() for _ in range(6))
    # Material 86 is the existing additive jet core. Use the plain hot rim's
    # white texel for the incandescent solid and the spark for its soft halo.
    muzzle = (.30 / .82 + 2.67 - .82, -.54 / .82 - .57, 1.32 / .82 - .69 + .286)
    blank = struct.pack("<Hh6I", 0, -1, 0, 0, 0, 0, 0, 0)
    for lane in range(3):
        bone = u(52) + lane
        times, points, alpha = [0], [muzzle], [(0,)]
        for shot in range(lane, 10, 3):
            dx, dz = pattern[shot]
            # Start on the visible flash, with the position reset fully dark.
            for age, opacity in [(0, 0), (12, 1), (76, 1), (292, 1), (480, 0)]:
                t = age / 480
                times.append(1500 + round(shot * 1000 / 6) + age)
                points.append((muzzle[0] + 24 * age / 820,
                               muzzle[1] + t * (1.12 + dx * .65),
                               muzzle[2] + t * (-.22 + dz * .65)))
                alpha.append((int(32767 * opacity),))
        bones.extend(struct.pack("<iIhH", -1, 0x200, 0, 0) +
                     track(times, "3f", points) + blank * 2 + bytes(12))
        for halo in (False, True):
            first = u(68) + len(vertices) // 48
            index = u(view + 8) + len(triangles) // 2
            q = u(view + 24) + len(sections) // 32
            length, radius = (2.65, .28) if halo else (1.62, .075)
            # A closed tapered slug reads both in profile and along the firing line.
            for x, r in [(.2, .003), (0, radius), (-length, .005)]:
                for y, z in [(r, 0), (0, r), (-r, 0), (0, -r)]:
                    uv = (.5 + .44*y/radius, .5 + .44*z/radius) if halo else (.5, .5)
                    vertices.extend(struct.pack("<3fII7f", x, y, z, 255, bone, 0, 0, 1, *uv, 0, 0))
            for i in range(8):
                a, b = first+i, first+i//4*4+(i+1)%4
                triangles.extend(struct.pack("<6H", a, b, a+4, b, b+4, a+4))
            sections.extend(struct.pack("<10H3f", q, 0, first, 12, index, 48, 1, bone, 1, bone, *muzzle))
            batches.extend(struct.pack("<12H", 0, 0, q, q, q, 86, 0, 1, 87 if halo else 88, 0, 0, 0))
            tint = (1, .26, .03) if halo else (1, .94, .58)
            colours.extend(track([0], "3f", [tint]) + track(times, "h", alpha))
    first = u(68)
    extend(140, 2, 3, struct.pack("<3H", *range(u(52), u(52)+3)))
    extend(52, 108, 3, bones)
    extend(68, 48, 72, vertices)
    extend(84, 56, 6, colours)
    extend(view, 2, 72, struct.pack("<72H", *range(first, first+72)))
    extend(view+8, 2, 288, triangles)
    extend(view+16, 4, 72, bytes(72*4))
    extend(view+24, 32, 6, sections)
    extend(view+32, 24, 6, batches)
    for box in (u(32)+36, 180):
        struct.pack_into("<f", data, box+12, 18)
        struct.pack_into("<f", data, box+24, 20)


def pose(model, channel):
    """Bake the grip between the two hands of a HumanMale ReadySpellDirected.
    Base inherits facing without inheriting the right wrist's roll. Keep the
    same pivots, recoil, barrel index, smoke and flash curves across both kits.
    """
    data = bytearray(base64.b64decode(model["m2Base64"], validate=True))

    def read(offset):
        return struct.unpack_from("<I", data, offset)[0]

    if data[:8] != b"MD20\x00\x01\x00\x00" or read(28) != 1 or read(52) != 121:
        raise ValueError("Expected the single-clip, ten-round Studio Cannon")
    seq = read(32)
    slide = read(56) + 2 * 108 + 12
    clock = struct.unpack_from("<22I", data, read(slide + 16))
    if read(slide + 12) != 22 or clock[1] != 1500 or clock[-1] != 3167:
        raise ValueError("Cannon timing changed. Check channel cadence before exporting.")
    # A stock channel's first periodic trigger comes one tick after release.
    # Tracks are absolute. Reuse the tail of the Stand clip for this kit.
    if channel:
        struct.pack_into("<I", data, seq + 4, 1500 - 170)
    translate_grip(data, (.30, -.54, 1.32), .82)
    result = copy.deepcopy(model)
    if channel:
        add_tracers(data)
        result.update(phases="channel", path=r"Spells\Custom\RapidFireCannon\volley.m2")
    result["m2Base64"] = base64.b64encode(data).decode()
    return result


def translate_grip(data, offset, scale):
    """Translate a single-view Studio prop, its pivots and both bounding volumes.
    Keep the translation out of bone keyframes, which are local displacements.
    """
    def read(offset):
        return struct.unpack_from("<I", data, offset)[0]

    if data[:8] != b"MD20\x00\x01\x00\x00" or read(28) != 1 or read(76) != 1:
        raise ValueError("Expected one Stand sequence and one view")
    seq = read(32)
    def move(addr):
        xyz = struct.unpack_from("<3f", data, addr)
        struct.pack_into("<3f", data, addr, *(v + d / scale for v, d in zip(xyz, offset)))
    for i in range(read(68)):
        move(read(72) + 48 * i)
    for i in range(read(52)):
        move(read(56) + 108 * i + 96)
    view = read(80)
    for i in range(read(view + 24)):
        move(read(view + 28) + 32 * i + 20)
    for box in (seq + 36, 180, 208):
        move(box)
        move(box + 12)
        radius = struct.unpack_from("<f", data, box + 24)[0]
        struct.pack_into("<f", data, box + 24, radius + 2)


def entry(source, name, template, models, composition, rules):
    blps = [b for b in source["tintedBlps"] if any(
        b["path"].encode("ascii") + b"\0" in base64.b64decode(m["m2Base64"]) for m in models)]
    return dict(tempName=name, sourceSpellId=template, sourceSpellName="Arcane Missiles",
                exportedAtUtc=source["exportedAtUtc"], models=models, tintedBlps=blps,
                composition=composition, rules=dict(baselineSpell=template, columns=rules))


def bake(source, output, round_id):
    if source["tempName"] != "Rapid Fire Cannon":
        raise ValueError("Choose Rapid Fire Cannon")
    models = {m["phases"]: m for m in source["models"]}
    gun = pose(models["precast"], False)
    firing = pose(models["precast"], True)
    def write(name, design):
        (output / name).write_text(json.dumps(design, separators=(",", ":")), encoding="utf-8")
    output.mkdir(parents=True, exist_ok=True)
    # Copy the ordinary triggered Arcane Missiles projectile. Divide the
    # prototype's damage over the rounds to keep a low-level target alive.
    comp = {k: source["composition"][k] for k in ("missile", "impact")}
    comp["cast"] = dict(animationId=51, slots=[], sound=1148)
    write("round.json", entry(source, "Rapid Fire Cannon Round", 7268,
          [models["missile"], models["impact"]], comp,
          dict(speed=24, baseLevel=1, spellLevel=1, maxLevel=6, effectRealPointsPerLevel1=0,
               effectBasePoints1=0, effectDieSides1=2, effectBaseDice1=1)))
    if round_id is None:
        return
    if round_id <= 0:
        raise ValueError("Supply the completed round's ID")
    def kit(model, sound):
        return dict(animationId=51, sound=sound,
                    slots=[dict(slot=2, modelPath=model["path"], scale=.82)])
    # 5143 supplies the caster's trigger aura and its enemy target marker.
    # Stock duration 487 is 1700 ms, cast time 50 is 1300 ms.
    write("cannon.json", entry(source, source["tempName"], 5143, [gun, firing],
          dict(precast=kit(gun, 1147), channel=kit(firing, 0)),
          dict(castingTimeIndex=50, durationIndex=487, effectAmplitude1=170,
               effectTriggerSpell1=round_id, baseLevel=1, spellLevel=1, maxLevel=6,
               manaCost=15, speed=0)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--round-id", type=int)
    args = parser.parse_args()
    bake(json.loads(args.export.read_text(encoding="utf-8-sig")), args.output, args.round_id)
