"""Build a LOCAL diagnostic overlay from -mode library exports. No live writes.
Give the original 5875 Data directory, library directory and a fresh output directory.
Only for an isolated development client. Never ship this stock-ID remapping.
"""
import base64
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import struct
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "mpqpy"))
from mpq import MpqArchive


def fp(value):
    return struct.unpack("<I", struct.pack("<f", value))[0]


def digest(data):
    return hashlib.sha256(data).hexdigest()


class Table:
    def __init__(self, read, name, columns):
        self.path = "DBFilesClient\\" + name + ".dbc"
        data = read(self.path)
        magic, n, c, size, strings = struct.unpack_from("<4s4I", data)
        assert magic == b"WDBC" and c == columns and size == 4*c
        assert len(data) == 20+n*size+strings
        self.fmt = struct.Struct(f"<{c}I")
        self.order = [list(r) for r in self.fmt.iter_unpack(data[20:20+n*size])]
        self.rows = {r[0]: r for r in self.order}
        self.strings = bytearray(data[20+n*size:])
        self.last = max(self.rows)

    def string(self, value):
        offset = len(self.strings)
        self.strings.extend(value.encode("ascii")+b"\0")
        return offset

    def add(self, values):
        self.last += 1
        self.rows[self.last] = [self.last] + values
        self.order.append(self.rows[self.last])
        return self.last

    def write(self, root):
        data = struct.pack("<4s4I", b"WDBC", len(self.order), self.fmt.size//4,
                           self.fmt.size, len(self.strings))
        path = root / self.path
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(data + b"".join(self.fmt.pack(*r) for r in self.order) + self.strings)


def relocate(data, textures):
    """Retain the source M2 layout and point only named textures at local BLPs."""
    b = bytearray(data)
    assert b[:8] == b"MD20\x00\x01\x00\x00"
    count, at = struct.unpack_from("<II", b, 92)
    for i in range(count):
        slot = at+i*16
        kind, flags, n, off = struct.unpack_from("<4I", b, slot)
        if kind or not n:
            continue
        name = bytes(b[off:off+n]).split(b"\0")[0].decode("ascii").lower()
        if name in textures:
            new = textures[name].encode("ascii") + b"\0"
            b.extend(bytes(-len(b) % 4))
            struct.pack_into("<II", b, slot+8, len(new), len(b))
            b.extend(new)
    return bytes(b)


def build(data, library, out):
    archives = [MpqArchive(data / name) for name in
                ["patch-4.MPQ", "patch-3.MPQ", "patch-2.MPQ", "patch.MPQ", "dbc.MPQ", "model.MPQ"]
                if (data/name).is_file()]

    def read(path):
        for archive in archives:
            if archive.has_file(path):
                return archive.read_file(path)
        raise FileNotFoundError(path)

    spells = Table(read, "Spell", 173)
    visuals = Table(read, "SpellVisual", 16)
    kits = Table(read, "SpellVisualKit", 35)
    effects = Table(read, "SpellVisualEffectName", 5)
    # No stock channels (the visual command can set channel fields). The
    # command also sends a kit with the same number. Keep both spaces disjoint.
    ids = iter(i for i, row in sorted(spells.rows.items())
               if 18000 < i < 28000 and row[7] == 0 and i not in kits.rows)
    root = out / "overlay"
    (root / "Spells/Q").mkdir(parents=True)
    collisions = defaultdict(set)
    cases = []
    lua = ["StudioCases = {"]
    for f in sorted(library.glob("[0-9][0-9][0-9].json")):
        j = json.loads(f.read_bytes())
        idx = int(f.stem)
        assert idx == len(cases)+1
        name = j["tempName"]
        c = j["composition"]
        textures = {}
        for tex in j["tintedBlps"]:
            b = base64.b64decode(tex["blpBase64"], validate=True)
            key = tex["path"].lower()
            collisions[key].add(digest(b))
            path = "Spells\\Q\\" + digest(b)[:24] + ".blp"
            assert textures.setdefault(key, path) == path
            if (root/path).exists():
                assert (root/path).read_bytes() == b
            else:
                (root/path).write_bytes(b)
        models = {}
        for number, model in enumerate(j["models"]):
            key = model["path"].lower()
            raw = model["m2Base64"]
            b = base64.b64decode(raw, validate=True) if raw else read(key)
            new = relocate(b, textures)
            path = f"Spells\\Q\\s{idx:03}_{number}.m2"
            (root/path).write_bytes(new)
            assert key not in models
            models[key] = path

        def effect(model, scale=1):
            if not model:
                return 0
            path = models.get(model.lower(), model)
            if path == model:
                read(path)
            return effects.add([effects.string(f"Study {idx}"), effects.string(path), 0, fp(scale)])

        def kit(phase, kind):
            p = c.get(phase)
            if not p:
                return 0
            row = [0]*35
            row[1:3] = [kind, p.get("animationId") or 0]
            for s in p["slots"]:
                assert 0 <= s["slot"] <= 8
                row[3+s["slot"]] = effect(s["modelPath"], s["scale"])
            row[12:15] = [effect(p.get("worldEffect")), p.get("sound") or 0, p.get("cameraShake") or 0]
            row[15:19] = [0xffffffff]*4
            for lane, proc in enumerate(p.get("charProcs") or []):
                assert lane < 4
                row[15+lane] = proc["type"] & 0xffffffff
                for index, value in enumerate(proc["params"]):
                    row[19+index*4+lane] = fp(value)
            return kits.add(row[1:])

        source = spells.rows[j["sourceSpellId"]]
        rules = (j.get("rules") or {}).get("columns") or {}
        speed = rules.get("speed", struct.unpack("<f", struct.pack("<I", source[37]))[0])
        missile = c.get("missile") or {}
        release = kit("cast", 0)
        impact = kit("impact", 1)

        def carrier(cast=0, hit=0, travel=0, flight=None):
            vis = [0]*16
            vis[2], vis[3], vis[9] = cast, hit, 1
            if flight:
                vis[6:8] = [1, effect(flight["modelPath"], flight["scale"])]
                vis[10] = flight.get("sound") or 0
            num = next(ids)
            s = source.copy()
            s[0], s[37], s[115] = num, fp(travel), visuals.add(vis[1:])
            spells.rows[num][:] = s
            return num

        # GO does not start a cast or apply an aura. Exercise the same slots
        # through a one-shot release, and label these projections separately.
        pre = carrier(kit("precast", 0)) if c.get("precast") else 0
        main = carrier(release, impact, speed, missile)
        state = carrier(kit("state", 0)) if c.get("state") else 0
        case = dict(index=idx, name=name, source=j["sourceSpellId"], pre=pre,
                    main=main, state=state, speed=speed, missile=bool(missile),
                    impact=bool(impact), area=bool(c.get("area")), rules=rules,
                    phases=list(c), models=models, sha256=digest(f.read_bytes()))
        cases.append(case)
        lua.append('{%s,%d,%d,%d,%.5f,%d,%d},' % (
            json.dumps(name, ensure_ascii=False), pre, main, state, speed, bool(missile), bool(impact)))
    assert kits.last < 18000 and cases
    for table in (spells, visuals, kits, effects):
        table.write(root)
    (out/"cases.json").write_text(json.dumps(cases, indent=2), encoding="utf-8")
    (out/"StudyManifest.lua").write_text("\n".join(lua+["}"]), encoding="utf-8")
    clashes = {k: sorted(v) for k, v in collisions.items() if len(v)>1}
    (out/"collisions.json").write_text(json.dumps(clashes, indent=2), encoding="utf-8")
    print(len(cases), "cases,", len(clashes), "conflicting texture paths isolated")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        sys.exit("vanilla_study.py DATA LIBRARY FRESH_OUTPUT")
    build(*map(Path, sys.argv[1:]))
