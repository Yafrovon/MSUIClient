# BWL Lab — handoff for the agent who learns Blackwing Lair (written 2026-12-02 ~22:25 EST by Claude)

You have no memory of this work. The owner (Nico, 2026-12-02 ~21:58) asked for: "take a copy of the current roster,
create a secondary server/world on the host, and prepare a handoff for another agent who will begin to learn BWL". This
page is that handoff. The live raid (rerun 5 → rerun 6, Onyxia + Molten Core nights, judge rulings) keeps running on the
**live world** beside you; your world is a sandbox copy that must never touch it.

Build record (what was done, commands, checks): `scratch/bwl-world/REPORT.md` (git-ignored, this machine).

---

## 0. CURRENT STATE - read this first (lab lead, 2026-12-03 22:20; supersedes the older status notes below)

**Paused by the owner at 22:16:51** (summary + handoff). Harness stopped (no `bwl-weeks` loop), autopilot OFF, lab
`mangosd-bwl` left running on pin **f997b2d4**; the raid stands in the goblin hall after Broodlord.

**Week 3** (started 10:35, held open past its 4 h because bosses due by week 3 are alive): **Razorgore** 11:02 (118 s),
**Vaelastrasz** 11:12 (88 s, 6 dead), both **Death Talon packs** 11:28/11:32, **Broodlord** 20:40 (341 s, 7 dead, pull 8
of the day). Encounters `3 3 3 0 0 0 0 0` = 3/8. Goblin hall: pack P59717 cleared (21:39) and the next pack killed at
22:16 in 50 s with 0 dead on the fixed build. Due and alive: **Firemaw, Ebonroc, Flamegor**. W1 = Razorgore + Vael, W2 =
Razorgore + Vael (cut short at 10:13 by a harness-restart error of mine - see the week log).

**Resume** (on the box): `cd ~/bwl-world/harness && screen -dmS bwl-weeks env RESUME=1 bash $PWD/loop.sh 3` (takes the
running week; recovers a pending pause or deploy flag first; its KDONE = the 3 kills). Watch `harness/weeks.log` and the
lab `run/logs/Server.log`. **Stop the harness only by PID, loop first, then week** (`kill <loop.sh pid>`, then week.sh and
its children; a pattern kill hits your own ssh, and killing week.sh first makes loop.sh start the NEXT week).

**Comp** (owner-approved reorg, §4): 9 warriors (4 prot Boomwarrior 115 / Sylwhisper 116 / Shieldwall 152 / Ironwarden 153 +
5 fury Stormdoom 171, Vorpet 174, Cedheart 175, Greenwolf 176, Erynshadow 177), 8 rogues, 5 mages, 3 warlocks, 3 hunters,
6 priests, 4 paladins (Bubbleguy 125 tanks), 2 resto druids (Caelwolf 173, Aelrunner 178). Study subgroups (layout OK via
`scratch/bwl-world/regroup-swaps.py`). **World buff (owner): Rallying Cry 22888 GM-applied** at week start and after every
recover (`.autopilot worldbuff <leader> <spell>`, harness `wbuff`); the earned version is still to build.

**Code**: everything is in `~/cand-bwlworld/vmangos` (applied in order r1..r67; `harness/pins.log` lists every pin with
its one-line reason; the ledger's Blackwing Lair section has one row per area with each round and its result). Lead-made
patches: `~/bwl-world/src/razorgore/apply_bwl*.py` (local `scratch/bwl-world/src/apply_bwl*.py`); agent rounds:
`~/bwl-world/src/agents/<area>/` (local `scratch/bwl-world/src/<area>/`). Integration recipe: apply to `~/bwlint/vmangos`
(rsync of cand) → `python3 harness/syncheck.py ~/bwlint/vmangos` → scope check (`scope.py` body of
`tools/raid-tactic-scope-check.sh`) → apply to cand → `harness/build-pin.sh "<what>"` (raises deploy.flag; the harness
deploys at the next wipe/stall/resume). A resumed harness applies a pending deploy at once.

**What works now** (rows in the ledger): Razorgore (orb control + floor pull + phase 2); Vael (start gated on a ready raid
AND an unpaused autopilot, formation, Fire Nova handling); Death Talon packs (fear, tank-per-elite with a real-tank check,
kill order, idle-pack keep-out, ready hold); Suppression Room (Thieves' Tools disarm while stealthed, whelp AoE, one tank
per Hatcher, Hatcher flames: tanks/melee stay in, rest capped at 15 s, no ambush waits - whelps respawn every 30 s until
Broodlord aggroes); Broodlord (staged pull 46 yd out until he is on a real tank, pets recalled, damage capped at 95 % of
the second-highest tank, holder drags him to the gate + 2 off-tanks on him, other tanks free for adds); tank rotation
(`bwl-tank-threat`: Shield Block only by the hit tank, Revenge/Shield Slam/Sunder - off-tanks 75 -> 200-250 TPS); fury
rotation; druid rows; dps gaps (Slice and Dice target, warlock curses, range talents, Multi-Shot); buffs/poisons/auras/
consumables (study gaps); warlock imps resummoned; goblin hall (bomb dodge/kite, Technician AoE, no Technician sheep,
Felguard banish, kill order, tank claims, route g1-g8); sheep release (no endless Polymorph on the last mobs).

**Next, in order**:
1. Resume; finish the goblin hall packs (route g1-g8). Watch `[BWL-GOBLINS]` lines; the upper packs sit on Firemaw's walk
   (no safe camp, the route waits up to 3 min for him) - if he keeps joining, kill **Firemaw** first (drakes module,
   `bosses/drakes.md`).
2. **Firemaw, Ebonroc, Flamegor** (drakes module integrated, never seen live): Firemaw needs the tank rotation on Flame
   Buffet stacks and LOS breaks; Ebonroc Shadow of Ebonroc (tank swap); Flamegor Frenzy (Tranquilizing Shot rotation).
3. Improved Sunder Armor talents for the 4 prot warriors (in-game respec, SETUP; `scratch/bwl-world/src/tankthreat2/NOTES.md`).
4. Loot: Razorgore's 3rd drop and other group-roll leftovers stay on the corpse; the council only sees what bots looted.
5. Earned world buffs (owner: build the work after the GM-applied phase).

**Harness safety nets** (week.sh): STUCK = 45 min without a kill/wipe/reset -> recover (never while a fight runs, but a
fight older than 15 min no longer blocks it); STALEMATE = 3+ unpulled "victim Broodlord" fights in 3 min -> forced restart
(Broodlord stuck in combat with nobody reachable); FALSE KILL check (KDONE resets to 0 after the fresh lockout); deploy
line reports the binary actually started. Lead practice (owner feedback 15:37 "hands off is incorrect"): keep a live
Server.log feed AND a 10-min check-in watch; read each pull yourself; fix small things directly.

**Debugging a hung server**: ptrace is blocked (yama scope 1). Raise the core limit on the running process
(`prlimit --pid <pid> --core=unlimited:unlimited`), `kill -ABRT <pid>`, then `coredumpctl dump <pid> -o /tmp/x.core` and
`gdb -batch -ex "thread apply all bt 14" <binary> /tmp/x.core`. That is how the 21:48:55 goblins self-deadlock was found.
After a crash the harness restarts on whatever is pinned at that moment - check the running binary
(`ls -l /proc/<pid>/exe`) before trusting it.

---

## 1. What the BWL Lab is

A second VMaNGOS world server on the same box (`ssh wowvmangos@192.168.0.2`), with its own character/world/logs/admin
databases, its own copy of the SuperUI web app (the bot brain), and a copy of the 40-man raid roster as it stood at
**2026-12-02 21:55** (R5W19, MC-geared, before the R6W0 strip). It shares only the login server (realmd) and the
read-only client data (maps/vmaps/mmaps/dbc).

| | **BWL Lab (yours)** | **LIVE world (never touch)** |
|---|---|---|
| realm (realmd.realmlist) | id **2** "BWL Lab", 192.168.0.2:**8087** | id 1 "Barrens Chat", :8085 |
| mangosd process | `/home/wowvmangos/bwl-world/run/bin/mangosd-bwl -c …/bwl-world/run/etc/mangosd.conf` | `/home/wowvmangos/vmangos/run/bin/mangosd` under `gdb -batch` |
| screen | **`mangosd-bwl`** | `mangosd` |
| world port / RA / SOAP | **8087 / 3447 / 7879** (SOAP on 127.0.0.1) | 8085 / 3443 / 7878 |
| bot bridge (mangosd → web app) | **127.0.0.1:3445** (`SuperUi.BridgePort = 3445` in the lab conf) | 127.0.0.1:3444 (compile-time default) |
| web app (bot brain) | **`~/bwl-world/webapp`**, screen **`mangossuperui-bwl`**, HTTP **:5001** | systemd unit `mangossuperui`, `/opt/mangossuperui`, :5000 |
| world DB | **`mangos_bwl`** (copy of `mangos`, 22:03) | `mangos` |
| characters DB | **`characters_bwl`** (the 21:55 snapshot) | `characters` |
| logs DB | **`logs_bwl`** (structure of `logs` + its `migrations` rows) | `logs` |
| web app admin DB | **`vmangos_admin_bwl`** (copy of `vmangos_admin`, 22:03) | `vmangos_admin` |
| login DB | `realmd` (shared) | `realmd` |
| config + SUI data files | `~/bwl-world/run/etc/` | `~/vmangos/run/etc/` |
| logs (Server.log …) | **`~/bwl-world/run/logs/`** | `~/vmangos/run/bin/` |
| web app log | `~/bwl-world/webapp.log` (stdout; ~1 MB / 12 min with 40 bots - truncate it now and then) | journald |
| binary pin | symlink `~/bwl-world/run/bin/mangosd-bwl` → `~/bwl-world/bin/mangosd-bwl-<md5_8>` | `~/sui-pin-mangosd` + harness `pinset.sh` |

Also on the box and **off limits**: the unrelated CMaNGOS-TBC server (screen `cmangos-mangosd`, mangosd on 8086,
**RA on 3446** - that is why the lab's RA is 3447, not 3446 - realmd on 3725, DBs `tbc*`).

### 1.1 The binary

**Current lab binary: see §0 (2026-12-03 22:20: pin f997b2d4, r1-r67; `harness/pins.log`).** History - lab binary of
2026-12-02 23:10: `~/bwl-world/bin/mangosd-bwl-23344509` = 83da87c1 below + patch 4,
`python3 ~/bwl-world/src/razorgore/apply_razorgore.py <tree> ~/bwl-world/src/razorgore` (idempotent; copies
`SuiRazorgore.h/.cpp` into `SuiBots/`, adds them to `src/game/CMakeLists.txt`, rows `bwl-razorgore-orb` and
`bwl-razorgore-eggs-first`, the tick hook in `AiBotAIMain.cpp`, the veto in `CombatBotBaseAI::IsValidHostileTarget` and
`CanUseSpecAoE`; backups `*.pre-razorgore`; changed files in `~/bwl-world/src/mangosd-src-23344509.tgz`; local sources
`scratch/bwl-world/src/`). Razorgore phase 1 works (§6). Scope check green on the lab tree.

Previous lab binary (22:48): `~/bwl-world/bin/mangosd-bwl-83da87c1` = the 92e5233a build below + three
lab-only patches, applied in this order to `~/cand-bwlworld/vmangos` (each re-applicable and idempotent; pre-patch copies
`*.pre-prepsets` / `*.pre-enchant` beside each file; changed files in `~/bwl-world/src/mangosd-src-83da87c1.tgz`):
1. `python3 ~/bwl-world/src/apply_bwlprepsets.py <tree>` - tactic row **`bwl-prep-sets`** ({ 469 }, Vaelastrasz 13020,
   Firemaw 11983, Ebonroc 14601, Flamegor 11981, Lord Victor Nefarius 10162): out of combat, every 3 s, the leader puts on
   the playbook `wearSet` of the nearest such boss alive and out of combat within **120 yd**; it comes off once that boss is
   dead or more than **150 yd** away. Before this, `raid-prep-sets` only ran for a gossip-summoned boss (Ragnaros), so
   nothing was ever worn in BWL. MC unchanged. Switch off with `bwl-prep-sets` in `sui-tactics-off.txt`.
2. `patch -p1 < ~/bwl-world/src/enchant-w19e.patch` - the live raid's `.autopilot enchant` verb (candidate ca58f414,
   `scratch/autopilot/judge/w19-enchant/CANDIDATE.md`); its second CMake hunk (a `-fno-merge-constants` flag that only
   matters for the live fncmp) does not apply to this tree and is not needed.
3. `python3 ~/bwl-world/src/apply_enchant_bwlkit.py <tree>` - the enchant verb treats every `bwl-prep-sets` boss's wearSet
   as FR kit too (so the carried Onyxia Scale Cloak gets the kit cloak enchant, +7 Fire Resistance; `aq` +15).
Intermediate a5b15b18 (patch 1 only) was live 22:35-22:48. Rebuilding from a newer tree: `apply_bridgeport.py`, then 1-3.

Original build: `~/bwl-world/bin/mangosd-bwl-92e5233a` (md5 `92e5233af9c83e264558661271d38490`), source tarball
`~/bwl-world/src/mangosd-src-92e5233a.tgz` (layout HEAD + `git diff HEAD` + untracked; diff md5 2c7d5a6c), tree
`~/cand-bwlworld/vmangos`, build dir `~/cand-bwlworld/build` (Release, `CMAKE_INSTALL_PREFIX=/home/wowvmangos/bwl-world/run`,
`CONF_DIR=/home/wowvmangos/bwl-world/run/etc`, so its compiled config path is the lab's, never the live one).

- **Base = B `86a42eed`**, the binary the live raid pins for its BWL nights (judge rulings 214/215/242):
  a3234e87 (= f7206b40 + runes v2 + c5) + Step A (the `skip-unambushable-patrol` row extended to map 469 / Death Talon
  Hatcher 12468) + Step B (row `bwl-high-patrol-ignored`: a Hatcher more than 20 yd above/below the path does not count as
  "patrols past", does not time a pull and does not trigger the comes-near back-off). Tree verified against
  `~/mangosd-src-86a42eed.tgz` (same HEAD 7200a8a5, same diff md5 a135b054, same untracked route .dist).
- **The only change on top**: `src/game/SuperUiContent/SuiBots/AiBotAIBridge.cpp` reads the bridge port from the config
  key `SuperUi.BridgePort` (default 3444 = the old `#define BRIDGE_PORT`, so a config without the key behaves exactly as
  before). Patch `~/bwl-world/src/core-bridgeport.diff`, re-applicable with `python3 ~/bwl-world/src/apply_bridgeport.py <tree>`.
- **Not in it**: everything the live trunk gained after B's base - the W18 MC stack (fb1ded72), runes v3, the W19 recovery
  fix (5185b3e5/d8ff3316), the loot-integrity logging (a1e3d98c), the enchant verb, the R6 trunk. If you want any of them,
  copy that candidate's tree (`~/cand-w19*/vmangos`, check it against its own `~/mangosd-src-*.tgz`), apply
  `apply_bridgeport.py`, and build with the two `-D` paths above. Build **niced** (`nice -n 10 make -j12 mangosd`) - the
  live raid runs on the same box (ruling 270 §4).

### 1.2 Install a new lab binary

```
cp ~/cand-XXX/build/src/mangosd/mangosd ~/bwl-world/bin/mangosd-bwl-$(md5sum … | cut -c1-8)
ln -sfn ~/bwl-world/bin/mangosd-bwl-<md5_8> ~/bwl-world/run/bin/mangosd-bwl     # the lab's pin
~/bwl-world/stop-mangosd.sh && ~/bwl-world/start-mangosd.sh
strings <binary> | grep bwl-world/run/etc/mangosd.conf                           # compiled config path must be the lab's
```
Never `make install` (it would write into whatever `CMAKE_INSTALL_PREFIX` says) and never copy anything into `~/vmangos/run`.

---

## 2. Start / stop / status

All scripts are on the box in `~/bwl-world/`:

| script | does |
|---|---|
| `start-mangosd.sh` | screen `mangosd-bwl` running the pinned binary with `-c ~/bwl-world/run/etc/mangosd.conf` (cwd `run/bin`); waits for nothing - check `grep -a "World initialized" ~/bwl-world/run/logs/Server.log` (~20 s) |
| `stop-mangosd.sh` | types `server shutdown 5` on the lab console, waits up to 90 s for the process (matched by its own path), then drops the screen. Bots are saved by the shutdown. |
| `start-webapp.sh` / `stop-webapp.sh` | the lab web app (`/usr/bin/dotnet ~/bwl-world/webapp/MangosSuperUI.dll`, cwd = content root `~/bwl-world/webapp`), stdout to `~/bwl-world/webapp.log` |
| `online-bwl.sh` | who is online in `characters_bwl` + the lab process/screens/pin (copy of `~/online.sh`, which reads the LIVE DB) |

Restart order after a lab mangosd restart: nothing to do for the web app (bots redial the bridge with back-off up to
30 s); bots are logged in again with `connect-bwl.ps1` (below). After a web app restart the bots reconnect by themselves.

Identify processes **by path**, never by name: both mangosd processes call their main thread `mangosd-main`
(`/proc/<pid>/comm`), so `pgrep mangosd`/`ss` names cannot tell them apart. Lab: `pgrep -f "^/home/wowvmangos/bwl-world/run/bin/mangosd-bw[l] "`;
live: `pgrep -f "^/home/wowvmangos/vmangos/run/bin/mangos[d]$"`. **Do not run the lab under `gdb -batch`**: the live
harness's liveness probe is `pgrep -f 'gdb -batch'`, and a second match would hide a live crash. If you need a debugger,
use `gdb -p <pid>` interactively or `gdb -ex run --args …` (no `-batch`).

---

## 3. GM commands and the web app

The web app forwards GM commands to its world's RA: `POST http://192.168.0.2:5001/Home/SendCommand {"command": "..."}`
→ RA 127.0.0.1:3447 as account `nico` (gmlevel 6 on realm 2; see §5). Local helpers (this machine, `scratch/bwl-world/`):

- `gm-bwl.ps1 -Command ".server info"` - copy of `scratch/autopilot/gm.ps1` pointed at :5001.
- `tele-all-bwl.ps1 -Where <game_tele name> [-Revive]` - all 40 raid bots to a teleport, 2 s apart (back-to-back
  cross-map teleports crashed mangosd on 2026-11-10).
- `connect-bwl.ps1` - logs the offline raid bots in through `:5001/Bots/ConnectBot` and retries (copy of `reconnect.ps1`).

**Every script in `scratch/autopilot/` is hard-wired to the live world** (`:5000`, `~/vmangos/run`, the `characters` DB,
`week0-setup-1111.log`, the live pin). Never run one against the lab as is; copy it into `scratch/bwl-world/` and change
port 5000 → 5001, `characters` → `characters_bwl`, `~/vmangos/run/bin/Server.log` → `~/bwl-world/run/logs/Server.log`,
`~/vmangos/run/etc` → `~/bwl-world/run/etc`, and give it its own tally file (never `week0-setup-1111.log`, never the
`R5`/`R6` prefixes - use e.g. `BWLLAB`). The live judge/sigwatch/pinset only read the live files; keep it that way.

Useful verbs (same as live, leader Boomwarrior = guid 115): `.autopilot on|off Boomwarrior`, `.autopilot newlockout
Boomwarrior 469`, `.autopilot resume Boomwarrior`, `.autopilot review Boomwarrior on|off`, `.autopilot drill …`,
`.tele name <bot> bwl` (game_tele 178, inside BWL, map 469), `.tele name <bot> BlackwingLair` (179, outside = UBRS
map 229), `.revive <name>`, `.saveall`. The live night start for BWL (`scratch/autopilot/r5-night-v6.sh`, `bwl)` branch)
is: autopilot off → revive dead → tele-all to `BlackwingLair` → restart → `.autopilot newlockout Boomwarrior 469` →
`.tele name Boomwarrior bwl` → tele-all to `bwl` → `.saveall` → `.autopilot on Boomwarrior`.

Bot login quirk seen while building this: a bot whose saved position is inside an instance where an encounter is in
progress gets `.bot add`-ed but never enters the map (no bridge HELLO; ConnectBot answers "added but never dialed the
brain"). `.kick` does not help ("Player not found") and erases the PlayerBotEntry; the fix that worked is
`.bot delete <name>` then ConnectBot again. Stage the raid outside before stopping the server.

The web app's own pages work on :5001 as on :5000 (bot list, bridge, raid planner …) but act on the lab only. Its
`server-config.json` / `appsettings.json` were re-pointed (connection strings, RA 3447, Vmangos paths/process, Kestrel
:5001, `BotBridge:ListenPort = 3445`, SpellCreator output paths into `~/bwl-world/webapp`); originals kept as `*.live-copy`.
Its "start/stop server" buttons call `sudo systemctl …`, which has no passwordless sudo here and could not reach the
live unit anyway (it resolves processes by its own bin directory) - use the scripts above. Hard-coded paths left in the
web app source that still point at shared/live folders, all idle by default: `/opt/mangossuperui/diagnostics`
(fall recorder off, circuit trace mode Off), the World Builder/patch tools' `/home/wowvmangos/wowclient` and
`/opt/mangossuperui/customjson`. Do not use the World Builder / patch / spell-creator writers from the lab web app.
Bot chat uses the same LLM endpoint as the live app (192.168.0.201, profile `a6000-vllm` active); turn it off in the lab's
`server-config.json` if you do not need it.

---

## 4. The roster you start with

The 40 raid bots, copied from the live `characters` DB at 21:55 (R5W19 night 1, mid-Garr; the live wipe came at 21:59):
guids 115-142, 150-160 and 171, raid group 4, leader **Boomwarrior (115)**. Alliance, level 60:

| class | guids |
|---|---|
| warrior (5) | 115 Boomwarrior, 116 Sylwhisper, 152 Shieldwall, 153 Ironwarden, 171 Stormdoom |
| priest (6) | 117 Wildsap, 118 Vexmark, 119 Ashbeard, 120 Clawknight, 121 Nerret, 122 Chargesniper |
| paladin (4) | 123 Baldhammer, 124 Shiftftw, 125 Bubbleguy, 126 Gankreaper |
| rogue (8) | 127 Lonerenew … 134 Noodlebandit |
| mage (10) | 135 Gromblade … 142 Souldragon, 150 Renewlolz, 151 Halddawn |
| warlock (4) | 154 Briarshard, 155 Drainpants, 156 Tinyheal, 157 Earthzor |

**Comp change (owner, 2026-12-03 09:30):** the lab lead may reorganise the comp, provided it stays viable for the full
raid (all 8 bosses). Decided: 2 restoration druids (Nbdrunelf 549 + a new SuperUI druid) replace 2 of the 10 mages, still
40 - the copied roster had no druid (no Hibernate, Innervate or battle resurrection). Switch and benched names: see §6 status.
Target comp (lead, same day, after the 2020-meta research: 8-12 warriors / 10-13 healers was the norm): **9 warriors (5 prot +
4 fury), 8 rogues, 5 mages, 3 warlocks, 3 hunters, 6 priests, 4 holy paladins, 2 resto druids**. Fury bodies: Stormdoom
respecced + 3 new SuperUI warriors; benched: 5 mages + 1 warlock. Fury goes in only after a benchmark against the rogues
(~190 dps/bot); if it measures below the mages (~104), fury stays as extra Vael/Firemaw tank bodies only. Measured per-bot dps
(~100-200, 3-5x below 2020 human raiders) is the bigger wall; analysis under way.
Prepared (SETUP, outside the raid): fury Vorpet 174, Cedheart 175, Greenwolf 176, Erynshadow 177 (Stormdoom 171 respecced fury in
place); resto druids Caelwolf 173 (bot) and Nbdrunelf 549 (playerbot row added - a bot only after the next lab restart). To bench
(lowest mage dps, 112-118, small spread): Renewlolz 150, Keldfel 141, Halddawn 151, Gromblade 135, Wildsneak 138; warlock Drainpants
155. Renewlolz carries off-class MC drops - hand over first (`scratch/bwl-world/src/druids/NOTES.md`). Switch tool:
`scratch/bwl-world/src/druids/roster-switch.sh "<out>" "<in>"` + lib.sh NAMES/GUIDS/online_count/dead_or_away. Groups, buffs,
consumables and world buffs: study `scratch/bwl-world/RAID_IMITATION_STUDY.md`.
**W3 status (2026-12-03 20:41):** Razorgore 11:02 (118 s), Vael 11:12 (88 s, 6 dead), both Death Talon packs 11:28/11:32, the Suppression Room worked out (device disarm with Thieves' Tools, whelp AoE, one tank per Hatcher, 15 s room rest, speed - whelps respawn every 30 s until Broodlord aggroes), **Broodlord killed 20:40 (341 s, 7 dead) on pull 8** after tank-threat and pull fixes (r52-r63, ledger). 3/8; the week is held open for Firemaw, Ebonroc, Flamegor. Harness: STUCK (45 min, never in a fight) and STALEMATE (Broodlord stuck in combat) recoveries.

**Switched 2026-12-03 10:15-10:35 (start of W3):** out Doctormaster 136, Wildsneak 138, Keldfel 141, Renewlolz 150, Halddawn 151,
Drainpants 155; in Caelwolf 173, Aelrunner 178 (resto druids - Nbdrunelf 549 never connected: real player account), Vorpet 174,
Cedheart 175, Greenwolf 176, Erynshadow 177 (fury). lib.sh NAMES/GUIDS updated (`lib.sh.pre-roster` = the old 40). Subgroups set to
the study's layout with `scratch/bwl-world/regroup-swaps.py` ("layout OK"). **World buffs (owner 2026-12-03): GM-applied for now,
Rallying Cry of the Dragonslayer 22888 only** - `.autopilot worldbuff <leader> <spell>` (r40), applied by week.sh `wbuff` at the
week start and after every recover (SETUP); the earned version (head turn-in) is to be built later. W2 was cut short at 10:13 by a
lead error (killing the week process made loop.sh start W3); W2 = Razorgore + Vael.
| hunter (3) | 158 Fensap, 159 Aelfury, 160 Renewlock |

Gear: the R5W19 state (pre-raid BiS + 19 weeks of Onyxia/MC loot; 16-18 equipped pieces each, 2-11 epics each, average
equipped item level 57-60.5). Testwar (787, account NICO) is in the copy too but is not a raid member.

State as built (22:20): all 40 online on the lab, revived, standing at game_tele `BlackrockMountain` (map 0), each with
its bridge socket on :3445. Lockouts in `characters_bwl`: Onyxia instance 101 and MC instance 102 (40 binds each, copied
from live); BWL instance 100 exists with **0 binds** (a fresh BWL lockout for this group; `newlockout … 469` anyway). The
SUI data files in `~/bwl-world/run/etc/` are copies of the live ones at ~22:01 (cleared/deferred lists for instances
101/102, pulses, multipliers, rebounders, risers, tactics-off with `garr-adds-first` and `ragnaros-tank-fire-shield`
off, timed-camps-suspended, council-frozen, the live `sui-raid-route.json`, supply policy) plus the B tree's `.dist`
files; `sui-autopilot-fights.jsonl` starts empty. They are yours to edit.

### 4.1 Gear rules: Onyxia Scale Cloak, fire resistance, enchants (owner 2026-12-02 ~22:30)

Owner: "Make sure it has the enchant rules and FR gear and capes for the 1st winged dragon with the cloak thing." Done
22:29-22:52, all GM setup on the lab only, verified in `characters_bwl`:
- **Onyxia Scale Cloak (15138)**: all 40 carry exactly one (granted with `.autopilot equip <m> 15138` + `.autopilot wear
  <m> <their own cloak>`, so it sits in the bags and their normal cloak stays on). Shadow Flame (Firemaw, Ebonroc,
  Flamegor, Nefarian) kills anyone not wearing it.
- **Thorium Brotherhood tank pieces** (Dark Iron Helm 19148, Dark Iron Bracers 17014, Fiery Chain Girdle 16989): the 5
  tanks (Boomwarrior, Sylwhisper, Shieldwall, Ironwarden, Bubbleguy) carry one of each, normal pieces worn. The pre-raid
  FR kit (Wildfire Cape, Drakefire Amulet, Elemental Circle, class FR legs) was already in everyone's bags from MC.
- **Lab playbook** (`~/bwl-world/run/etc/sui-raid-playbook.json.dist`, backup `*.pre-prepsets-*`; re-read without a
  restart) - `bosses.<entry>.wearSet`: Vaelastrasz 13020 = the Ragnaros FR kit; Firemaw 11983 = 15138 + the FR kit minus
  Wildfire Cape (one cloak slot); Ebonroc 14601, Flamegor 11981, Lord Victor Nefarius 10162 = 15138. Change these freely;
  they act only through `bwl-prep-sets` above.
- **Rehearsed 22:40**: raid at game_tele `vael` (71 yd from Vaelastrasz), autopilot on + paused -> "155 set piece(s) put on
  by 40 member(s) before Vaelastrasz the Corrupt"; tele to `bwl` (194 yd) -> "155 piece(s) put back on after the boss",
  stash empty, no flapping. Not yet seen live at a drake (same code path; the first Firemaw approach should log
  "... set piece(s) put on ... before Firemaw" - check it).
- **Enchants**: `.autopilot enchant all` 22:51 -> 483 items changed (453 set, 30 replaced), re-run 0 changed (idempotent);
  saved: 40/40 cloaks 2463 (+7 FR), tank helms 1505 (+20 FR). Table and options: `scratch/autopilot/judge/w19-enchant/CANDIDATE.md`
  (`aq` = AQ-era gloves and +15 FR cloak - the live raid's judge decides era vs aq; follow the same choice here).
- **The nightly rule** (owner: before every raid night, gear from the previous night gets its enchants): run
  `scratch/bwl-world/night-prep-bwl.ps1` (add `-Aq` if the judge picks aq) before every lab raid night, autopilot off and
  out of combat: enchant all, `.saveall`, and a check that all 40 carry the cloak and the tanks the TB pieces (lines in
  `scratch/bwl-world/bwllab-tally.log`; a MISSING line names who to re-grant). Rehearsed 22:51: 0 changed, 40 online, check OK.
  If you build a lab night harness, call it at the night start the way the live `r5-night-v6.sh` does.

---

## 5. What was written outside the lab (so you know, and so nobody repeats it)

- `realmd.realmlist`: row **id 2** "BWL Lab" 192.168.0.2 port 8087 (local 127.0.0.1/255.255.255.0, icon 1, timezone 1,
  build 5875). realmd picked it up without a restart.
- `realmd.account_access`: the six realm-1 rows mirrored to `RealmID = 2` (accounts 1, 4, 5, 6, 8, 9; same gmlevels).
  VMaNGOS scopes GM level per realm (`WHERE RealmID = ? OR RealmID = -1`); without these the lab's RA login and GM
  commands would fail. Realm-1 rows untouched.
- No other live-DB write. The lab mangosd writes realm-scoped rows in `realmd` by itself (`realmcharacters`/`uptime`/
  `realmlist` flags for realm 2, `account.current_realm`), as any second realm does.
- Web app source (local repo `C:\Users\nico\source\repos\MangosSuperUI`, **uncommitted**):
  `MangosSuperUI/Services/BotBridgeService.cs` reads `BotBridge:ListenPort` (default 3444) instead of the hard-coded 3444.
  Built with `dotnet publish -c Release` and only the resulting `MangosSuperUI.dll`/`.pdb` were copied into the lab copy
  (`~/bwl-world/webapp-overlay/`); the live `/opt/mangossuperui` was not redeployed (its dll `f2bc888d…` is from add2b0b
  + work-in-progress of 11-11; the lab dll is HEAD 0bf555d + the port change - the difference is the Rates pages only).

---

## 6. What is known about BWL so far (read these before you touch anything)

- **Map**: `shared_docs/RAID_MAP.md` § "Blackwing Lair (map 469)" + `raid-map/bwl.svg`/`bwl.json` (judge ruling 185):
  368 spawns, 8 bosses, 24 packs, 23 routes (11 lone patrols - the **Death Talon Hatchers**, 12 min respawn), 222
  wanderers; areas A-Entrance, A-Razorgore, A-Vaelastrasz, A-Broodlord, A-Firemaw, A-Ebonroc, A-Flamegor, A-Chromaggus,
  A-Victor. The map has **no fight records** yet for BWL - regenerate it (`bash tools/raidmap/regen.sh`) once you have
  lab fights, but note it reads the live data by default: point it at the lab's `sui-autopilot-fights.jsonl` /
  `mangos_bwl` explicitly, or keep lab maps out of `shared_docs/` until the owner says otherwise.
- **Ledger**: `shared_docs/RAID_TACTIC_LEDGER.md` § "Blackwing Lair (map 469)" - one row so far (the Hatcher skip, Step A,
  ACTIVE). Step B (height rule) is in the B binary but has no ledger row yet; add it (rule 2) when you first log a result.
- **History of the live BWL nights** (all on B or its predecessors, all 0 kills):
  - W13 n3 (ruling 201): planner deadlock in room 1 - a Hatcher patrol and the Blackwing Guardsman pack (Grethok 84389,
    84390/84391) named each other "goes first" ~740 times, 0 pulls. Evidence `scratch/autopilot/judge/bwl-deadlock-w13/`.
  - W14 n3 (ruling 202): Step A data row fixed that; a new back-off cycle - the Flamescale pull was "timed" by a skipped
    Hatcher 27-36 yd **overhead** (all patrol/proximity tests were effectively height-blind) → Step B (rulings 210/213/214).
  - W15 n3 (rulings 220/222): B's checks passed (`bwl: <name> ignored (N yd above|below the path)` lines, no Hatcher
    joined), then 4 identical walk-in wipes on the linked Death Talon group around (-7540,-935) (creature_groups leader
    84519, 84519-84524, `P84519`; evidence `judge/bwl-firstgroup-w15/`). Standing stop: the 4th same-shape wipe on the same
    group (`bwl-samewipe-auto.sh`). Ruling 223 queued "BWL linked creature_group pull" as the next candidate (design first).
  - W16-W18 n3 (rulings 234/236/242): room 1 passed (Grethok first, the linked Death Talon group stayed asleep), Razorgore
    reached in ~2 min and **failed by script**: `boss_razorgore.cpp` `JustDied` → eggs not DONE → `MortPhaseUn()` = every
    player casts SPELL_EXPLOSION, Razorgore respawns, TYPE_RAZORGORE = FAIL. A pre-egg "kill" is NOT a kill. The live BWL
    night now ends at Razorgore's first engage (`BWL_RAZORGORE_REACHED` AUTO, ruling 236).
- **Status 2026-12-03 01:15 (lab lead) - the full-clear mission is running unattended.** Owner mission (2026-12-02):
  all 8 bosses, one 4 h session = one raid week, weeks repeat until a full clear; a boss due by the week (historical
  schedule `~/bwl-world/harness/schedule.txt`, from `scratch/bwl-world/bosses/BENCHMARKS.md`) holds the week open and is
  labbed on repeat. **Harness on the box**: `~/bwl-world/harness/` (screen `bwl-weeks`, `loop.sh`/`week.sh`/`lib.sh`):
  week start = everyone out + revived, lab restart on the pin (presql.sql applied while down, Server.log archived to
  `run/logs/archive/`), new lockout, enchants + cloak re-grant, autopilot + review + BWL route on; kills -> loot council;
  wipes -> recover (deploy.flag = restart on the new pin, raid staged outside across it); tally `harness/weeks.log`,
  pins `harness/pins.log`; take over a running week with `screen -dmS bwl-weeks env RESUME=1 bash .../loop.sh <N>`.
  Builds: `harness/build-pin.sh "<what>"` (niced, md5 pin, raises deploy.flag). Patches applied in order to
  `~/cand-bwlworld/vmangos` from `~/bwl-world/src/razorgore/` (apply_razorgore*.py, apply_bwl3..10.py) and
  `~/bwl-world/src/agents/<area>/apply_<area>.py` (suppression, drakes, chromaggus, nefarian, dps); local sources
  `scratch/bwl-world/src/`; per-boss briefs `scratch/bwl-world/bosses/*.md`. Lab route `run/etc/sui-raid-route.json`
  map 469 (Grethok, Razorgore, Vael), playbook raids.469 order + doneData, Vael standInPulse, Nefarian summonGossip.
  **W1 RESULT (23:49 -> 07:27, held open past 4 h): Razorgore killed 04:05 (r19, 223 s, 0 dead) and Vaelastrasz killed
  07:23 (r26, 143 s, 25/40 dead) - both bosses due by week 1, loot councils done.** W2 started 07:27 (due: + Broodlord,
  Firemaw); next wall = the linked Death Talon pack P84519 on the way to the Suppression Room (deathtalon agent).
  Binary rounds r1-r27 in `harness/pins.log`; every change and its result in the ledger's BWL section; off-list
  experiments in `run/etc/sui-tactics-off.txt` (threat ladder, idle-other-floor, heal-wide-pulse, heal-keep-cast,
  idle-other-floor-no-clear, vael-potion-early are OFF on evidence).
- **Status 2026-12-02 23:25 (lab lead): Razorgore phase 1 SOLVED in the lab, phase 2 OPEN.** Lab pull 1 on 23344509:
  orb used at the Grethok pull, 30/30 eggs in 2:11, no pre-egg death; phase 2 wiped at 79 % (healers out of mana and
  out of sight - the raid camps on the floor while everything fights on the orb platform). Rows, evidence and the next
  candidates: `RAID_TACTIC_LEDGER.md` § Blackwing Lair; design `scratch/bwl-world/RAZORGORE_P1_DESIGN.md`. The raid was
  left dead and the autopilot PAUSED after that pull (revive + restage before the next one).
- **The original open problem** (kept for the record): Razorgore's phase 1 was **not implemented**. It needs the Orb of Domination
  (a bot uses the orb gameobject to mind-control Razorgore, who destroys the 30 eggs while the raid holds the waves of
  Blackwing Legionnaires/Mages/Death Talon Dragonspawn), then phase 2 (tank and kill him). It needs a GO-use-by-bot path
  that follows the possession law ("the body that acts", `shared_docs/POSSESS_LAW.md`) and a phase-1 plan. Script:
  `~/cand-bwlworld/vmangos/src/scripts/eastern_kingdoms/burning_steppes/blackwing_lair/boss_razorgore.cpp` and
  `instance_blackwing_lair.cpp` (read them first; check a boss guide before log grinding - owner feedback). After
  Razorgore: Vaelastrasz, Broodlord (suppression room), the drake trio, Chromaggus, Nefarian - none attempted yet.
- Attunement (the Blackhand's Command / Scepter door) is not modelled; entry is by `.tele … bwl` (SETUP).
- BWL planner cycles: the live harness's `BWL_CYCLE` row in `scratch/autopilot/signatures.tsv` is the signature
  (`comes near .* backing off|no clear way to an ambush|patrols past .* goes first`, 300 s window) - grep the lab's
  Server.log for it, plus the B binary's `bwl: <name> ignored` lines.
- `tools/raidmap/raid_map.py` reads `~/vmangos/run/etc` and the `mangos` DB (the live world's); a lab version needs its
  `VM`/DB constants pointed at `~/bwl-world` / `mangos_bwl`.

---

## 7. Rules that still apply here

From `AGENTS.md` (read it): raid tactics are scoped in `SuiBots/SuiTacticScope.h` to their raid and pack/boss and gated
by `SuiTactic::On` (`RAID_TACTIC_SCOPE_LAW.md`; `bash tools/raid-tactic-scope-check.sh` stays green) - for you that means
`kBlackwingLair` rows only; file every wipe against a `RAID_MAP.md` id and read/write the ledger (no ping-pong); probe
the logs before theorizing; never commit, push, branch or stash (the owner does git); bots are SuperUI bots, never
`.partybot`. SQL: read-only everywhere, except the lab's own DBs (`characters_bwl`, `mangos_bwl`, `logs_bwl`,
`vmangos_admin_bwl`) **only if the owner allows direct writes there** - normal gameplay/GM persistence in them is fine.

### Owner decisions for the lab lead (Nico, 2026-12-02 ~23:00)

- **Core base**: stay on B (`~/cand-bwlworld`, lab patches on top). New BWL features are proven in the lab first, then
  ported to whatever trunk live runs at that time, as a candidate for the judge.
- **Direct SQL writes are ALLOWED on the four lab DBs** (`characters_bwl`, `mangos_bwl`, `logs_bwl`,
  `vmangos_admin_bwl`). The live DBs and `realmd` stay read-only.
- **Parallel drills OK**: Razorgore phase 1 stays job 1, but later bosses may be drilled on GM-set instance state.
  Such drills are labelled SETUP and never count as progression.
- **Records** (the owner left this to the lead): BWL rows go in the shared `RAID_TACTIC_LEDGER.md` § Blackwing Lair,
  each tagged `[LAB <binary md5_8>]`. Generated lab maps and fight dumps stay in `scratch/bwl-world/`.

### Isolation (ruling 270 §4 - these protect the live raid)

- Never stop, restart, reconfigure or write anything of the live world: `~/vmangos/run` (binary, etc, logs, pin
  `~/sui-pin-mangosd`), screen `mangosd`, ports 8085/3443/7878/3444/5000, the systemd unit `mangossuperui` and
  `/opt/mangossuperui`, the DBs `mangos`, `characters`, `logs`, `vmangos_admin`. No writes to the live characters DB, ever.
- realmd (pid on 3724) is shared: never restart it. Its realmlist row 2 and the realm-2 `account_access` rows are the
  lab's; leave realm 1 alone.
- Never touch CMaNGOS (screen `cmangos-mangosd`, 8086/3446/3725, `tbc*` DBs, `~/cmangos`).
- The live roster's characters belong to the live raid. Your copies in `characters_bwl` are yours; the same accounts
  log in on both realms at once (expected).
- Own ports, own pin, own logs, own tally file - and builds niced. If something you want would need the live world
  stopped or reconfigured, stop and ask the owner.
- Leaving it: `~/bwl-world/stop-webapp.sh; ~/bwl-world/stop-mangosd.sh`. Removing the lab entirely (owner's call):
  drop the four `*_bwl` DBs, delete realmlist id 2 and the `RealmID = 2` rows of `account_access`, `rm -rf ~/bwl-world
  ~/cand-bwlworld`.
