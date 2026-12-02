# Build an MC route from one night's winning fights: order, spawns killed, camp.
# usage: python3 mkroute.py <fights.jsonl> <start> <end> <server logs...>
import sys, json, re, datetime as dt
P = lambda s: dt.datetime.strptime(s, "%Y-%m-%d %H:%M:%S")
J, S, E = sys.argv[1], P(sys.argv[2]), P(sys.argv[3])
BOSSES = {12118, 11982, 12259, 12057, 12056, 12264, 11988, 12098, 12018, 11502}
BOSS_SPAWNS = {"Lucifron": [56605, 56606, 56607], "Magmadar": [56683], "Gehennas": [56737, 56738, 56739],
 "Garr": [56609, 56610, 56616, 56619, 56620, 56622, 56626, 56627, 56628], "Baron Geddon": [56655], "Shazzrah": [56608],
 "Golemagg": [56684, 56685, 56699], "Sulfuron": [56677, 56678, 56679, 56681, 56682]}
SPAWN_BOSS = {g: b for b, gs in BOSS_SPAWNS.items() for g in gs}
fights = []
for l in open(J, errors="ignore"):
    try:
        d = json.loads(l)
    except Exception:
        continue
    if d.get("map") != 409:
        continue
    t = P(d["t"])
    if S <= t <= E:
        fights.append((t - dt.timedelta(seconds=d["secs"]), t, d))
fights.sort(key=lambda f: f[0])
pulls = []   # (time, x, y, note)
rx = re.compile(r"^(\S+ \S+) \[AUTOPILOT\] \w+: pull \d+: (.*?) aggroed at \d+ yd - (?:back to camp \((-?\d+), (-?\d+)\)|holding it here|.*?)(?:.*?@\((-?\d+), (-?\d+)\))?")
for f in sys.argv[4:]:
    for l in open(f, errors="ignore"):
        m = rx.match(l)
        if m:
            t = P(m.group(1))
            if S <= t <= E:
                x, y = m.group(3), m.group(4)
                if x is None and m.group(5) is not None:
                    x, y = m.group(5), m.group(6)
                if x is not None:
                    pulls.append((t, float(x), float(y)))
pulls.sort()
steps = []
done = set()
last_camp = None
for start, end, d in fights:
    bossName = next((SPAWN_BOSS[f["guid"]] for f in d["foes"] if f["guid"] in SPAWN_BOSS), None)
    boss = bossName is not None
    if d["outcome"] != "win" and not boss:
        continue
    spawns = [f["guid"] for f in d["foes"] if 1000 <= f["guid"] < 1000000 and f["dead"] and f["guid"] not in done and f["guid"] not in SPAWN_BOSS]
    if boss:
        if any(st.get("boss") == bossName for st in steps):
            continue
        if spawns:   # its room trash killed in the same fight: a step of its own first
            steps.append({"id": "s%d" % (len(steps) + 1), "pull": spawns, "camp": last_camp, "note": "with " + bossName})
            done.update(spawns)
        spawns = BOSS_SPAWNS[bossName]
    if not spawns:
        continue
    camp = None
    for t, x, y in pulls:
        if start - dt.timedelta(seconds=20) <= t <= start + dt.timedelta(seconds=15):
            camp = [x, y]
    if camp is None:
        camp = last_camp
    names = [bossName] if boss else sorted(set(f["name"] for f in d["foes"] if f["guid"] in spawns))
    st = {"id": "s%d" % (len(steps) + 1), "pull": spawns}
    if boss:
        st["planner"] = True
        st["boss"] = bossName
    elif camp:
        st["camp"] = camp
    st["note"] = ", ".join(names) + (" (boss: planner)" if boss else "")
    steps.append(st)
    done.update(spawns)
    if camp:
        last_camp = camp
print(json.dumps({"_about": "MC route from R4W17's winning pulls (%s - %s), built by mkroute.py; edit freely" % (sys.argv[2], sys.argv[3]),
                  "409": {"steps": steps}}, indent=1))
sys.stderr.write("%d fights, %d steps, %d pull notes\n" % (len(fights), len(steps), len(pulls)))
