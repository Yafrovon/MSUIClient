"""Windows driver for a bounded, local Qwen / Spell Studio visual design loop."""
import argparse
import base64
import datetime
import http.client
import json
import msvcrt
import os
from pathlib import Path
import random
import re
import secrets
import shutil
import subprocess
import sys

from PIL import Image, ImageDraw

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
LAB = ROOT / "tools/spell-emitter-lab/bin/Release/net8.0/spell-emitter-lab.exe"
HOME = ROOT.parent / "QwenTests" / "SpellStudio"
MIB = 1024**2
LIMIT = 1024 * MIB
RESERVE = 256 * MIB
RUN_NAME = re.compile(r"spell-\d{8}-\d{6}-[0-9a-f]{6}")
WSL = ["wsl.exe", "-d", "Ubuntu-24.04", "-u", "wowvmangos", "--exec"]


def write(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def size(folder):
    total = 0
    for item in folder.iterdir():
        if item.is_symlink() or item.is_junction():
            continue
        total += size(item) if item.is_dir() else item.stat().st_size
    return total


def inventory():
    print(HOME, flush=True)
    for folder in sorted(HOME.glob("spell-*")):
        if RUN_NAME.fullmatch(folder.name) and folder.is_dir() and folder.resolve() == folder:
            print(f"{folder.name}   {size(folder)/MIB:.2f} MiB   "
                  f"{'complete' if (folder/'result.json').exists() else 'incomplete'}")
    used = size(HOME)
    print(f"Used {used/MIB:.2f} MiB. New renders require {RESERVE//MIB} MiB free in the {LIMIT//MIB} MiB budget.")
    return used


def storage():
    inventory()
    print("\nShared WSL storage (outside the Windows budget). Subfolders are included in totals.", flush=True)
    # No brief, model output or user-provided path ever reaches this command.
    subprocess.run([*WSL, "/bin/bash", "-c", """
        shopt -s nullglob
        cd "$HOME" || exit 1
        du -sh models/Qwen4-35B-A3B/Strata-UD-Q4_K_XL src/model-relay/runtimes/strata-0.1.74 .local/share/model-relay
        du -sh models/Qwen4-35B-A3B/Strata-UD-Q4_K_XL/mmproj-BF16.gguf .local/share/model-relay/*.log \
          .local/share/model-relay/{workspace,projects,strata-conversations} /tmp/strata-vision-* /dev/shm/strata-vision-*
    """], timeout=30, check=True)
    print(r"Relative paths start at \\wsl.localhost\Ubuntu-24.04\home\wowvmangos")
    print("Use Relay's Unload button to end the model session. Leave live cache files alone.")


def menu(args):
    while True:
        inventory()
        choice = input("\n[N]ew spell  [F]older  [S]torage incl. WSL  [D]elete one run  [Q]uit > ").strip().lower()
        if choice in ("q", ""):
            return False
        if choice == "f":
            os.startfile(HOME)
        if choice == "s":
            storage()
        if choice == "n":
            args.brief = input("Describe the spell > ").strip()
            if not args.brief:
                continue
            args.starter = input("Starter (blank for automatic) > ").strip() or None
            count = input("Number of takes (1-5, default 2) > ").strip() or "2"
            if count not in ("1", "2", "3", "4", "5"):
                print("Choose 1 to 5 takes.")
                continue
            args.passes = int(count)
            return True
        if choice == "d":
            name = input("Paste the exact run name (or blank to cancel) > ").strip()
            if not RUN_NAME.fullmatch(name) or not (HOME / name).is_dir():
                continue
            if input(f"Permanently delete {name} and all its takes? Type DELETE > ") == "DELETE":
                args.delete = name
                return True


def check_space():
    if size(HOME) + RESERVE > LIMIT or shutil.disk_usage(HOME).free < RESERVE:
        raise RuntimeError(f"Insufficient render space. Review {HOME} with --list and remove unwanted runs.")


def remove_tree(path):
    # Only a whole named run, or its private temporary render directory.
    run = path.parents[1] if path.name == "render" else path
    if (run.parent != HOME or not RUN_NAME.fullmatch(run.name) or
            not (run / "brief.json").is_file() or path.resolve() != path or
            (path != run and not re.fullmatch(r"take-[1-5]", path.parent.name))):
        raise ValueError(f"Refusing unexpected path: {path}")
    shutil.rmtree(path)


class Relay:
    """Loopback only, no redirects. Never pass the key into the model, logs or renderer."""
    def __init__(self):
        self.check()
        self.key = subprocess.check_output(
            [*WSL, "/bin/cat", "/home/wowvmangos/.local/share/model-relay/api-key"],
            timeout=30, text=True).strip()

    def request(self, data=None):
        conn = http.client.HTTPConnection("127.0.0.1", 18640, timeout=360 if data else 10)
        try:
            if data:
                conn.request("POST", "/v1/chat/completions", json.dumps(data).encode(),
                             {"Authorization": "Bearer " + self.key, "Content-Type": "application/json"})
            else:
                conn.request("GET", "/api/state")
            response = conn.getresponse()
            raw = response.read()
            if response.status != 200:
                raise RuntimeError(f"Relay HTTP {response.status}: {raw[:260]!r}")
            return json.loads(raw)
        finally:
            conn.close()

    def check(self):
        state = self.request()
        if state.get("profile") != "qwen-strata-vision" or not state.get("vision") or state["phase"] != "Ready":
            raise RuntimeError("Load Qwen4 Vision in http://127.0.0.1:18640/ and wait until ready.")

    def ask(self, prompt, picture=None):
        self.check()
        parts = []
        if picture:
            pixels = base64.b64encode(picture.read_bytes()).decode("ascii")
            parts.append({"type": "image_url", "image_url": {"url": "data:image/jpeg;base64," + pixels}})
        parts.append({"type": "text", "text": prompt})
        result = self.request({
            "model": "loaded-model", "stream": False, "max_tokens": 550,
            "temperature": 0.15, "reasoning_effort": "none",
            "chat_template_kwargs": {"enable_thinking": False},
            "messages": [{"role": "system", "content": "Answer with one JSON object only, without markdown."},
                         {"role": "user", "content": parts}]
        })
        text = result["choices"][0]["message"]["content"] or ""
        obj = json.loads(text.strip().strip(chr(96)).removeprefix("json").strip())
        if not isinstance(obj, dict):
            raise ValueError("Expected a JSON object")
        return obj


def vision_check(relay, folder):
    # The answer exists only as pixels. No color names or order in the prompt or filename.
    colours = dict(red="#ec1515", blue="#1438ff", green="#00ac34", yellow="#ffe600",
                   black="#101010", purple="#8622cf")
    expected = random.SystemRandom().sample(list(colours), 5)
    im = Image.new("RGB", (850, 200), "white")
    draw = ImageDraw.Draw(im)
    for i, colour in enumerate(expected):
        draw.rectangle((170*i+15, 30, 170*i+155, 170), fill=colours[colour])
    path = folder / "check.jpg"
    im.save(path, quality=95)
    reply = relay.ask('Read the image. Name each solid square color from left to right with one basic '
                      'English color word each. Return {"colors":["...", "..."]}.', path)
    write(folder / "check.json", {"expected": expected, "response": reply})
    actual = [str(x).lower().strip() for x in reply.get("colors", [])]
    if actual != expected:
        raise RuntimeError(f"Vision check failed. Expected {expected}, received {actual}")
    print("Verified pixel input:", actual, flush=True)


def tool(name, args):
    request = json.dumps({"name": name, "arguments": args}, ensure_ascii=False)
    result = subprocess.run([LAB, "--voice"], input=request + "\n", text=True, encoding="utf-8",
                            capture_output=True, timeout=30, check=True)
    obj = json.loads(result.stdout)
    if not obj["Ok"]:
        raise ValueError(obj["Message"])
    return obj["Data"]


def powershell():
    exe = shutil.which("pwsh")
    if exe:
        return exe
    # Codex ships a private PowerShell 7 on this workstation.
    paths = subprocess.check_output(["powershell.exe", "-NoProfile", "-Command",
        "(Get-AppxPackage OpenAI.CodexPrimaryRuntime* | Sort-Object Version -Descending).InstallLocation"],
        text=True, timeout=20)
    for path in paths.splitlines():
        exe = Path(path) / "dependencies/native/powershell/pwsh.exe"
        if exe.is_file():
            return exe
    raise RuntimeError("Install PowerShell 7.4+ to run the Studio reel.")


def sheet(files, cast_ms, output):
    # Nine frames in reading order. Keep timestamps in the image so the review
    # can point at a specific instant instead of inferring timing from a recipe.
    grid = Image.new("RGB", (3 * 480, 3 * 270))
    wind = cast_ms / 1000
    seconds = ([wind*.4, max(0, wind-.1)] if wind else [.04, .16]) + [
        wind+.26, wind+.48, wind+.72, wind+.96, wind+1.32, wind+1.85, wind+2.55]
    for i, seconds_in in enumerate(seconds):
        index = round(seconds_in * 24)
        with Image.open(files[index]) as image:
            cell = image.convert("RGB").resize((480, 270), Image.Resampling.LANCZOS)
        pen = ImageDraw.Draw(cell)
        pen.rectangle((0, 0, 90, 21), fill="black")
        pen.text((5, 2), f"{i+1}  {index/24:.2f}s", fill="white", font_size=16)
        grid.paste(cell, (480*(i % 3), 270*(i // 3)))
    grid.save(output, quality=94)


def render(folder, args, cast_ms):
    check_space()
    request = folder / "request.json"
    # Studio's typed rehearsal accepts a single line.
    request.write_text(json.dumps({"name": "preview_spell", "arguments": args},
                                  ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    frames = round(24 * (cast_ms/1000 + 3.2))
    reel = folder / "render"
    if reel.exists():
        raise FileExistsError(reel)
    try:
        subprocess.run([powershell(), "-NoProfile", "-File", HERE / "run.ps1", "-recipe", request,
                        "-tag", "render", "-wait", "-frames", str(frames), "-w", "960", "-h", "540"],
                       cwd=ROOT, check=True)
        files = sorted((reel / "dumps").glob("gameplay-studio-reel-*.jpg"))
        if len(files) != frames:
            raise RuntimeError("Incomplete render")
        sheet(files, cast_ms, folder / "frames.jpg")
        shutil.copyfile(reel / "spell-session.json", folder / "spell-session.json")
    finally:
        if reel.exists():
            remove_tree(reel)
    return folder / "frames.jpg"


def propose(relay, prompt, picture, current, options):
    # Never interpret a model response as a path or a command. Validate the entire
    # recipe through the same dispatcher again in the offline Windows client.
    retry = ""
    for _ in range(3):
        try:
            reply = relay.ask(prompt + retry, picture)
            edits = reply.get("changes")
            if not isinstance(edits, dict) or not edits:
                raise ValueError("Provide at least one change.")
            for key, value in edits.items():
                if key not in options or value not in options[key]:
                    raise ValueError(f"Unsupported option {key}={value}.")
            new = {**current, **edits}
            description = tool("validate_spell", new)
            if description["summary"] == tool("validate_spell", current)["summary"]:
                raise ValueError("Change the rendered design, not just its description.")
            if picture and not isinstance(reply.get("observation"), str):
                raise ValueError("Include an observation from the frames.")
            return new, reply
        except ValueError as err:
            retry = f"\nRejected. {err} Retry using exact option strings."
    raise RuntimeError(retry)


def design(relay, folder, brief, starter, passes):
    if not starter:
        matches = tool("search_spells", {"query": brief})
        if not matches:
            raise ValueError("No matching starters. Supply --starter with an exact name.")
        if len(matches) == 1:
            starter = matches[0]["Name"]
        else:
            choice = relay.ask(f"Brief: {brief}\nPick the closest starting recipe. Candidates: "
                               + json.dumps(matches) + '\nReturn {"starter":"exact Name"}.')
            starter = choice.get("starter")
            if starter not in [item["Name"] for item in matches]:
                raise ValueError("Unknown starter choice. Supply --starter.")
    current = {"starter": starter}
    base = tool("inspect_spell", current)
    options = base["options"]
    if "size" in options:
        options["size"] = options["size"][:4]  # Absolute, reproducible per-take sizes
    context = (f"Spell design brief: {brief}\nBase recipe: {starter}. {base['summary']}. "
               f"Cast time {base['castMs']} ms.\nAllowed changes: {json.dumps(options)}. "
               "Every value must be an exact string from these options.")
    current, plan = propose(relay, context + '\nDesign a distinct variant. Return '
                            '{"intent":"one sentence","changes":{"field":"value"}}.',
                            None, current, options)
    write(folder / "plan.json", plan)
    reviews = []
    for n in range(1, passes + 1):
        take = folder / f"take-{n}"
        take.mkdir()
        print(f"Rendering {take}: {current}", flush=True)
        picture = render(take, current, base["castMs"])
        # First get a blind reading, without telling the model what it was meant to see.
        seen = relay.ask("Study these nine timestamped game frames in reading order. Describe only "
                         "visible spell effects. Cite frame numbers and colors, scale, silhouette and "
                         "impact. Give one visual weakness. If a detail is unclear say so. "
                         'Return {"observation":"...","weakness":"..."}.', picture)
        if not seen.get("observation") or not seen.get("weakness"):
            raise ValueError("Incomplete visual review.")
        write(take / "review.json", seen)
        print("Review:", seen, flush=True)
        reviews.append({"take": n, "recipe": current, "review": seen})
        if n < passes:
            prompt = (context + f"\nCurrent recipe: {json.dumps(current)}. Visual review: {json.dumps(seen)}. "
                      "Revise based on these pictures. Preserve successful details. Change only what "
                      "addresses the visible weakness. Return "
                      '{"observation":"what and why, with frame number","changes":{"field":"value"}}.')
            current, revision = propose(relay, prompt, picture, current, options)
            write(take / "revision.json", revision)
    # Choose from the rendered takes, including the first one if a revision was worse.
    if passes == 1:
        selection = {"take": 1}
    else:
        comparison = Image.new("RGB", (960, 180 * passes))
        for i in range(passes):
            with Image.open(folder / f"take-{i+1}" / "frames.jpg") as grid:
                for j, k in enumerate([1, 3, 5, 7]):
                    x, y = k % 3 * 480, k // 3 * 270
                    tile = grid.crop((x, y, x+480, y+270)).resize((240, 135), Image.Resampling.LANCZOS)
                    comparison.paste(tile, (j*240, i*180+30))
            ImageDraw.Draw(comparison).text((5, i*180+2), f"Take {i+1}", fill="white", font_size=20)
        comparison.save(folder / "comparison.jpg", quality=94)
        selection = relay.ask(f"Brief: {brief}\nEach row is a different take, numbered 1 to {passes}. "
                              "Which row best achieves it? Compare visible evidence in the rows. "
                              'Return {"take":1,"why":"one sentence"} with the best integer take.',
                              folder / "comparison.jpg")
    winner = selection.get("take")
    if type(winner) is not int or not 1 <= winner <= passes:
        raise ValueError("Invalid take selection")
    write(folder / "result.json", {"selection": selection, "draft": f"take-{winner}/spell-session.json",
                                    "takes": reviews})
    print("Selected:", selection, flush=True)
    print("Draft:", folder / f"take-{winner}" / "spell-session.json")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("brief", nargs="?")
    parser.add_argument("--starter")
    parser.add_argument("--passes", type=int, choices=range(1, 6), default=2)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--menu", action="store_true")
    modes.add_argument("--storage", action="store_true")
    modes.add_argument("--list", action="store_true")
    modes.add_argument("--delete", metavar="RUN")
    modes.add_argument("--check", action="store_true")
    args = parser.parse_args()
    HOME.mkdir(exist_ok=True, parents=True)
    if HOME.resolve() != HOME:
        raise ValueError(f"Refusing redirected output directory: {HOME}")
    if args.storage:
        storage()
        return
    if args.list:
        inventory()
        return
    if args.menu and not menu(args):
        return
    if args.delete is not None and not RUN_NAME.fullmatch(args.delete):
        parser.error("Use a single run name from --list.")
    if not args.delete and not args.check and not args.brief:
        parser.error("Supply a spell brief.")
    # Windows releases the one-byte lock on close, including after a crash.
    with (HOME / "studio.lock").open("a+b") as lock:
        try:
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            raise RuntimeError("Another Studio run or cleanup is active.") from None
        execute(args)


def execute(args):
    if args.delete:
        remove_tree(HOME / args.delete)
        inventory()
        return
    check_space()
    relay = Relay()
    if args.check:
        vision_check(relay, HOME)
        return
    tag = datetime.datetime.now().strftime("spell-%Y%m%d-%H%M%S-") + secrets.token_hex(3)
    folder = HOME / tag
    folder.mkdir()
    print(folder, flush=True)
    write(folder / "brief.json", vars(args))
    try:
        vision_check(relay, folder)
        design(relay, folder, args.brief, args.starter, args.passes)
    finally:
        inventory()


if __name__ == "__main__":
    try:
        main()
    except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
        sys.exit(str(error))
