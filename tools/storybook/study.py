"""Offline Storybook pictures from the real client: no login, no network, no player settings.

    python tools/storybook/study.py start                    open the hidden client
    python tools/storybook/study.py shot abbey road night    take named views (reloads the shaders)
    python tools/storybook/study.py shot all --raw           also save each view without Storybook
    python tools/storybook/study.py align abbey              do clicks agree with the bent picture?
    python tools/storybook/study.py hands --keys ControlLeft+AltLeft+ShiftLeft+P    press keys, or --drag x y x y
    python tools/storybook/study.py menu                     login and character screens, on against off
    python tools/storybook/study.py stop

Pictures land in scratch/storybook/study/. Python 3.10+ and a Release build are all it needs,
plus Pillow and NumPy for align.
"""
import argparse, json, os, pathlib, subprocess, sys, time

ROOT = pathlib.Path(__file__).resolve().parents[2]
VIEWS = {  # one place per kind of scenery
    "abbey": dict(x=-8999, y=-82, z=89, yaw=-.59, hour=12),
    "road": dict(x=-9060, y=-46, z=90, yaw=-.55, hour=12),
    "goldshire": dict(x=-9449, y=64, z=57, yaw=1.1, hour=15),
    "stormwind": dict(x=-8913, y=554, z=95, yaw=.67, hour=11),
    "night": dict(x=-8999, y=-82, z=89, yaw=-.59, hour=23),
    "lawn": dict(x=-8962, y=-107, z=89, yaw=-.59, hour=22),
    "tents": dict(x=-8931, y=-112, z=84, yaw=3.35, hour=22),
    "hall": dict(x=-8902.6, y=-162.6, z=82.6, yaw=2.0, hour=22),
    "dusk": dict(x=-9449, y=64, z=57, yaw=1.1, hour=20.5),
    "barrens": dict(map=1, x=-440, y=-2620, yaw=.4, hour=13),
    "duskwood": dict(x=-10515, y=-1263, yaw=.3, hour=13),
    "snow": dict(x=-5603, y=-482, yaw=2.2, hour=13),
    "beach": dict(x=-10640, y=1075, yaw=1.6, hour=16),
}


def folder(name):
    path = ROOT / "scratch/storybook/study" / name
    path.mkdir(parents=True, exist_ok=True)
    return path


def start(a):
    d = folder(a.name)
    kit = [dict(DisplayId=i, InventoryType=t) for i, t in
           ((31996, 17), (31022, 10), (31020, 9), (31025, 8), (31023, 7), (31019, 6), (31021, 5))]
    config = dict(clientDataPath=r"GameData\Data", start=dict(drainPreloadsAtStartup=False),
                  server=dict(enabled=False, autoConnect=False, realPortals=False),
                  window=dict(width=a.width, height=a.height, title="Storybook study"))
    settings = dict(Version=13, LaunchMode="Creator", Audio=dict(EnableAll=False),
        Display=dict(WindowWidth=a.width, WindowHeight=a.height, UiScale=a.scale, Maximized=False,
                     Fullscreen=False, MsaaSamples=1, Storybook=True, Painterly=False, PainterlyUi=False),
        Creator=dict(Race=1, Sex=0, Dials=[2, 1, 9, 2, 3], Equipment=kit, LocMap=0, LocMapName="Azeroth",
                     LocX=-8999, LocY=-82, LocZ=89, LocYaw=-.59),
        View=dict(FieldOfView=62, VanillaFieldOfView=False), Controls=dict(EyeHeight=2.6, MinimapZoom=2),
        Lighting=dict(TimeSource="Fixed", TimeOfDay=12, Mode="Parity112"), Clutter=dict(Enabled=True, Density=.5),
        Streaming=dict(TileRadius=1, WmoPreloadRadius=1, DrainPreloadsAtStartup=False))
    (d / "config.json").write_text(json.dumps(config))
    if not a.keep: (d / "settings.json").write_text(json.dumps(dict(Settings=settings)))
    (d / "request.json").unlink(missing_ok=True)
    env = dict(os.environ, MSUI_SETTINGS_PATH=str(d / "settings.json"), MSUI_WORLDPACK_SYNC="off",
               MSUI_SPELLPATCH_SYNC="off", MSUI_WB_BACKGROUND="1", MSUI_HUD_PREVIEW="1",
               MSUI_STORYBOOK_STUDY=str(d), MSUI_STORYBOOK_SHADERS=a.shaders or str(ROOT / "MSUIClient/Shaders"))
    exe = ROOT / f"MSUIClient/bin/{a.build}/net8.0/MSUIClient.exe"
    with open(d / "client.log", "w") as log:
        p = subprocess.Popen([str(exe), str(d / "config.json")], cwd=ROOT, env=env, stdout=log,
                             stderr=subprocess.STDOUT, creationflags=0x08000000)
    (d / "pid").write_text(str(p.pid))
    print("study client", p.pid)


def send(d, request, seconds):
    pending = d / "request.tmp"
    pending.write_text(json.dumps(request))
    seen = (d / "client.log").stat().st_size
    os.replace(pending, d / "request.json")
    end = time.time() + seconds
    while (d / "request.json").exists():
        if time.time() > end:
            sys.exit(f"no answer from the study client, see {d / 'client.log'}")
        time.sleep(.1)
    with open(d / "client.log", errors="replace") as log:
        log.seek(seen)
        for line in log:
            if "[study]" in line or "[storybook]" in line:
                print(line.rstrip()[:300])
        log.seek(seen)
        return [line.split("] ", 1)[1].split() for line in log if "[study-marks]" in line]


def shot(a):
    d = folder(a.name)
    views = []
    for name in (VIEWS if a.views == ["all"] else a.views):
        base = dict(VIEWS[name], hud=a.hud, pixel=a.pixel)
        if a.figures or a.target: base.update(figures=True, wait=2, target=a.target)
        if a.plain_hud: base.update(bookHud=False)
        for key in ("warp", "texture", "pitch", "distance", "orbit", "bias", "trees"):
            if getattr(a, key) is not None: base[key] = getattr(a, key)
        if a.frames: base.update(frames=a.frames, step=a.step)
        if a.option: base.update(option=a.option, wait=1)
        views.append(dict(base, out=str(d / f"{name}{a.tag}.png")))
        if a.raw: views.append(dict(base, storybook=False, out=str(d / f"{name}{a.tag}-raw.png")))
    send(d, dict(views=views), 45 + (12 + a.frames) * len(views))


def hands(a):
    """Keys or a mouse drag through the real input path, then a picture of what they did."""
    d = folder(a.name)
    send(d, dict(views=[dict(keys=a.keys, drag=a.drag, wait=1.5, out=str(d / f"hands{a.tag}.png"))]), 30)


def menu(a):
    """Leave the world, then the login and character screens with Storybook on and off. They must match."""
    import numpy as np
    from PIL import Image
    d = folder(a.name)
    views = [dict(menu=m, storybook=on, wait=4 if on else 1, out=str(d / f"menu-{m}-{'on' if on else 'off'}{a.tag}.png"))
             for m in ("login", "character") for on in (True, False)]
    send(d, dict(views=views), 60)
    bad = False
    for on, off in zip(views[::2], views[1::2]):
        one, two = (np.asarray(Image.open(v["out"]).convert("RGB").resize((480, 270), Image.BOX), float) for v in (on, off))
        apart = abs(one - two).mean()
        bad |= apart > 3
        print(f"{on['menu']}: {apart:.2f} apart with Storybook on and off", "FAIL" if apart > 3 else "PASS")
    sys.exit(bad)


def align(a):
    """Pick ground points in one view, turn the camera, and look for the same detail where the client
    says each point went. The camera only turns, so the ground around a point barely changes shape."""
    import numpy as np
    from PIL import Image
    d = folder(a.name)
    base = dict(VIEWS[a.view], hud=False, pixel=1, texture=0, warp=a.warp)
    if a.distance: base["distance"] = a.distance
    turn = a.turn
    views = [dict(base, orbit=0, out=str(d / "align-a.png")), dict(base, orbit=turn, out=str(d / "align-b.png"))]
    marks = send(d, dict(views=views), 60)
    taken = [tuple(map(float, m.split(","))) for m in marks[1][1:]]
    landed = [None if m == "-" else tuple(map(float, m.split(","))) for m in marks[2][1:]]
    one, two = (np.asarray(Image.open(v["out"]).convert("L"), float) for v in views)
    r, reach, off = 20, 12, []
    for (x, y), to in zip(taken, landed):
        if to is None: continue
        x, y, u, v = round(x), round(y), round(to[0]), round(to[1])
        m = r + reach
        if min(x, y, u, v) < m or max(x, u) >= one.shape[1] - m or max(y, v) >= one.shape[0] - m: continue
        want = one[y - r:y + r + 1, x - r:x + r + 1]
        want = (want - want.mean()) / (want.std() + 1e-6)
        best = (-9.0, 0, 0)
        for j in range(-reach, reach + 1):
            for i in range(-reach, reach + 1):
                see = two[v + j - r:v + j + r + 1, u + i - r:u + i + r + 1]
                best = max(best, (float((want * (see - see.mean())).mean() / (see.std() + 1e-6)), i, j))
        if best[0] > .6: off.append((best[1], best[2])); print(f"({x},{y}) -> ({u},{v})  off by {best[1:]}  match {best[0]:.2f}")
    if len(off) < 4: sys.exit("too few recognisable points, try another view")
    worst = max(max(map(abs, o)) for o in off)
    print(f"{len(off)} points, worst {worst} pixels:", "PASS" if worst <= 3 else "FAIL")
    sys.exit(worst > 3)


def stop(a):
    send(folder(a.name), dict(views=[], quit=True), 20)


p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--name", default="main", help="separate folder and client, to run two at once")
s = p.add_subparsers(required=True)
q = s.add_parser("start"); q.set_defaults(run=start)
q.add_argument("--width", type=int, default=2560); q.add_argument("--height", type=int, default=1440)
q.add_argument("--scale", type=float, default=1.14); q.add_argument("--build", default="Release")
q.add_argument("--keep", action="store_true", help="keep what the last client saved, to test what survives a restart")
q.add_argument("--shaders", help="another shader folder, to compare two versions")
q = s.add_parser("shot"); q.set_defaults(run=shot)
q.add_argument("views", nargs="+", choices=[*VIEWS, "all"], metavar="view"); q.add_argument("--tag", default="")
q.add_argument("--raw", action="store_true"); q.add_argument("--no-hud", dest="hud", action="store_false")
q.add_argument("--pixel", type=int, default=0); q.add_argument("--option", help="open the Video page at this setting")
q.add_argument("--frames", type=int, default=0, help="a run: this many pictures, each --step yards further ahead")
q.add_argument("--step", type=float, default=.12)
q.add_argument("--figures", action="store_true", help="townsfolk at 2 to 36 yards")
q.add_argument("--target", action="store_true", help="select the nearest of them as a hostile target")
q.add_argument("--plain-hud", action="store_true", help="the painted world with the ordinary HUD")
for key in ("warp", "texture", "pitch", "distance", "orbit", "bias", "trees"): q.add_argument("--" + key, type=float)
q = s.add_parser("menu"); q.set_defaults(run=menu); q.add_argument("--tag", default="")
q = s.add_parser("hands"); q.set_defaults(run=hands)
q.add_argument("--keys"); q.add_argument("--drag", nargs=4, type=float); q.add_argument("--tag", default="")
q = s.add_parser("align"); q.set_defaults(run=align)
q.add_argument("view", choices=VIEWS); q.add_argument("--warp", type=float, default=1); q.add_argument("--turn", type=float, default=.12)
q.add_argument("--distance", type=float)
q = s.add_parser("stop"); q.set_defaults(run=stop)
a = p.parse_args()
a.run(a)
