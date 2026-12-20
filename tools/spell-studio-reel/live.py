"""Send one local, data-only request to a running run.ps1 -mode edit window."""
import argparse
import json
from pathlib import Path
import re
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[2] / "scratch" / "reel"


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def submit(folder, state, action, **data):
    token = uuid.uuid4().hex
    call = dict(token=token, revision=state["revision"], action=action, **data)
    raw = json.dumps(call, separators=(",", ":"), allow_nan=False).encode()
    if len(raw) > 65536:
        raise ValueError("Request exceeds 64 KiB.")
    # Publish only complete requests. A pending edit belongs to its sender.
    pending = folder / "request.json"
    temp = folder / (token + ".tmp")
    temp.write_bytes(raw)
    try:
        # Windows rename is atomic and refuses to replace a pending request.
        temp.rename(pending)
    finally:
        temp.unlink(missing_ok=True)
    reply = folder / "reply.json"
    deadline = time.monotonic() + 12
    while time.monotonic() < deadline:
        time.sleep(.05)
        if not pending.exists() and reply.exists():
            answer = read(reply)
            if answer["token"] == token:
                if answer["error"]:
                    raise ValueError(answer["error"])
                return answer["revision"]
    raise TimeoutError("No reply. Check the window and stdout.log before sending another edit.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tag", help="run.ps1 session tag")
    parser.add_argument("action", nargs="?", default="status",
                        choices=["status", "edit", "restore", "reset", "picture", "view", "export"])
    parser.add_argument("value", nargs="?", help="JSON (or - for stdin), revision number, or picture delay in seconds")
    parser.add_argument("--count", type=int, default=1, help="frames to sample during playback (1–48)")
    parser.add_argument("--interval", type=float, default=.1, help="seconds between samples")
    args = parser.parse_args()
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_-]*", args.tag):
        raise ValueError("Invalid session tag.")
    folder = ROOT / args.tag / "live"
    state = read(folder / "state.json")
    draft = state["draft"]
    action = args.action
    if action == "status":
        print(json.dumps(state, indent=2))
        return
    value = sys.stdin.read() if args.value == "-" else args.value
    if action == "edit":
        change = json.loads(value)
        if not isinstance(change, dict) or change.keys() - {"starter", "plan", "cannon", "edits"}:
            raise ValueError("Expected starter, plan, cannon or edits.")
        if "starter" in change:
            draft = {"starter": change["starter"]}
        for key in ("plan", "cannon"):
            if key in change:
                draft.setdefault(key, {}).update(change[key])
        if "edits" in change:
            if not isinstance(change["edits"], list):
                raise ValueError("Expected a list of piece edits.")
            draft.setdefault("edits", []).extend(change["edits"])
    elif action == "reset":
        draft = {"starter": draft["starter"]}
    elif action == "restore":
        draft = read(folder / f"draft-{int(value)}.json")
    elif action == "picture":
        delay = float(value or 0)
        prefix = f"gameplay-studio-reel-live-{state['revision']}-*.jpg"
        dumps = folder.parent / "dumps"
        old = set(dumps.glob(prefix))
        submit(folder, state, "picture", seconds=delay, count=args.count, interval=args.interval)
        deadline = time.monotonic() + delay + 8 + args.count * (args.interval + .15)
        seen = set()
        while time.monotonic() < deadline:
            time.sleep(.08)
            for path in sorted(set(dumps.glob(prefix)) - old - seen):
                try:
                    complete = path.read_bytes().endswith(b"\xff\xd9")
                except (PermissionError, FileNotFoundError):
                    continue  # The renderer still has the frame open.
                if complete:
                    print(path)
                    seen.add(path)
                    if len(seen) == args.count:
                        return
        raise TimeoutError("No frame found.")
    elif action == "view":
        submit(folder, state, "view", view=json.loads(value))
        print("Camera updated.")
        return
    elif action == "export":
        revision = submit(folder, state, "export")
        print(folder / f"entry-{revision}.json")
        return
    revision = submit(folder, state, "apply", draft=draft)
    print(f"Playing {draft['starter']} revision {revision} in PID {state['pid']}")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, TypeError) as error:
        sys.exit(str(error))
