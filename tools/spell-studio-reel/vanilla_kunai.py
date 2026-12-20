"""Make a separate flat, caster-relative Kunai candidate. Never edit the Studio recipe."""
import argparse
import base64
import json
from pathlib import Path
from vanilla_cannon import translate_grip


def bake(entry, offset):
    if entry["tempName"] != "Windcut Kunai":
        raise ValueError("Choose Windcut Kunai")
    kit = entry["composition"]["precast"]
    slot, = kit["slots"]
    if kit["animationId"] != 51 or slot["slot"] != 4:
        raise ValueError("Expected the original ReadySpellDirected hand kit")
    model, = [m for m in entry["models"] if m["path"] == slot["modelPath"]]
    data = bytearray(base64.b64decode(model["m2Base64"], validate=True))
    translate_grip(data, offset, slot["scale"])
    model["m2Base64"] = base64.b64encode(data).decode()
    slot["slot"] = 2
    return entry


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--offset", type=float, nargs=3, default=(.30, -.54, 1.32))
    args = parser.parse_args()
    result = bake(json.loads(args.export.read_bytes()), args.offset)
    with args.candidate.open("x", encoding="utf-8") as file:
        json.dump(result, file, separators=(",", ":"))
