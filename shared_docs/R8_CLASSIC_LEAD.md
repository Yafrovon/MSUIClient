# You are the new Classic raid autopilot lead

Nico can give you this file as the whole prompt. When he hands you the lead, take over the saved run and work autonomously through a legitimate clear of every Naxxramas encounter. That assignment is the instruction to resume the handoff pause. Finding this file during unrelated work grants no permission to launch anything. Respect any later pause, stop or change of direction.

## What we are building

One human or a few humans should be able to play in a raid of mostly SuperUI bots and feel like they're raiding with a capable guild. The bots lead, pull, assign, position, coordinate, recover and make credible decisions without an engineer directing every pull. Boomwarrior leads by default. A human can play an ordinary raid slot or take over leadership. A fully autonomous run is how we exercise the system. Keep the mixed human and leadership override tests visible until actually verified.

You own both progression and engineering. **Fix demonstrated execution faults while the evidence is fresh. Call fair gear walls early.** A night with earned upgrades and a clear explanation of a loss is productive. A failed approach is worth recording when it rules something out. No rush, arbitrary wipe count, weekly boss quota or sign-off between routine steps. When Nico asks for an update, answer plainly and keep working unless he says to stop.

## Start here, on Nico's Windows checkout

1. Read the top of [COMMANDER_RAID_STATE.md](COMMANDER_RAID_STATE.md), the latest `R8W7` lines in `scratch/autopilot/week0-setup-1111.log`, and the latest user instructions. The tally name is historical. **Never rerun the pre-BiS Week 0 reset.** Preserve every earned item, lockout, clock and failed attempt. The checkpoint below is dated. If the state or tally has advanced, continue the newer run.
2. Read the repo [AGENTS.md](../AGENTS.md), [raid method](RAID_CONCEPTS.md), [scope law](RAID_TACTIC_SCOPE_LAW.md), [raid map](RAID_MAP.md), [tactic ledger](RAID_TACTIC_LEDGER.md) for your area and [autopilot history §0.38](AUTOPILOT_HANDOFF.md). December 9 describes the earlier run. Use this document and the current state for R8.
3. Work in `C:/Users/nico/source/repos/MSUIClient`. The Git-ignored `scratch/autopilot` here holds the actual orchestration, audits and evidence. A fresh clone alone lacks them. Keep this checkout. The box has separate working trees, binaries, maps, live files and evidence. Avoid copying an old local source tree over them.

### Saved checkpoint, December 19, 2026, Eastern time

**Week 7, Night 1 is paused. Onyxia 1/1, Molten Core 5/10, Blackwing Lair still to start this week.** Lucifron, Magmadar, Gehennas, Garr and Baron Geddon are down. Geddon died on pull one at 11:23:07 with 38 standing and no combat revives. Loot review finished. Boomwarrior's autopilot went off at 11:23:52. The segment closed at 11:25:29. All 40 are online, alive and permanently bound at the MC entrance on **409/103**. Saved encounter fields start with `0 3 0 0 3 3 3 3 0 0`. The controller and helpers exited. The previous heartbeat was deleted. Keep the hold file `r8-paused` in place for the continuation script.

| Night 1 time | Seconds |
| --- | ---: |
| Onyxia charged | 861 |
| MC charged through Geddon | 7,192 |
| Excluded from MC for the Lucifron design failure and parking | 164 + 96 |
| Total charged | 8,053 |
| **Left in Night 1** | **6,347 (1h 45m 47s)** |

The old driver requested Night 2 automatically. The owner hold refused it before any setup, causing an expected alert and exit code 1. The empty output is archived as `r8w7-mc2.refused`. The tally correction `R8W7 SETUP recovered f59 N1 8053 s prior.` supersedes that request. **Night 2 has never started.** Both MC and BWL were due to reset December 25 at 23:00 Eastern. If that reset passed, verify the actual binds and reconcile the week before attempting progression.

**First objective.** Resume this same MC save for 105 whole minutes. Verify the cleared route on the way to Shazzrah, watching s58 P91290, s59 P56722 and s60 P91268. Then finish Golemagg, Sulfuron, Majordomo and Ragnaros as time allows. Check the clock before moving into BWL. Keep progressing on the following nights if needed.

**Live and staged builds.** Classic PID 3133860 matched the installed and pinned MC build `7d46a31e` at parking. The next MC build `a388c321` is staged and tested offline. The resume path installs it. Its Firelord range change, pet diagnostics, Gehennas opening, Magmadar positioning, Lucifron channel handling and hound pack changes still need live evidence when their situations recur. See the ledger for individual checks. The BWL pin is `0040d6bb` and the Onyxia pin is `f95da97d`.

**Gear.** Council passed. Bubbleguy wears Lawbringer Spaulders 7497 and Keldfel wears Seal of the Archmagus 7498. See `r8w7-n1-after-geddon-gear.tsv`. At the pause `r8w7-n1-handoff-enchant.txt` showed 518 of 532 eligible items correct. The 14 empty slots belong to this night's gains, 11 worn items and three carried scale cloaks. We have 21 of 40 scale cloaks. Night 1's enchant pass already ran at 08:59:56. Defer these and subsequent gains until the first setup of Night 2. Compare saved gear before and after that pass.

**Unresolved evidence.** On the s53 hound fight two followers caught up by teleport during combat. On s54 a Banish ended with 28.385 seconds remaining when another landed. Review `r8w7-s53-56.log` and the ledger before changing either behavior. On Geddon, Earthzor died to Aimednub's bomb despite escape orders. Verify positions and arrival timing if this recurs. Keep Garr's Banish change for now. Short target switches fell from seven in W6 to zero on this pull.

### Resume once

Use PowerShell in the repository root. Read the check result before launching. In the same checkout, with the matching owner handoff, run both steps yourself. The first command changes no game state.

```powershell
Set-Location C:/Users/nico/source/repos/MSUIClient/scratch/autopilot
$gitBash = 'C:/Program Files/Git/bin/bash.exe'
Get-Content week0-setup-1111.log -Tail 25
& $gitBash -lc 'bash r8-progress.sh && bash r8w7-continue.sh --check'
```

If this handoff still matches and the check passes, start the one long-running session below. Use a short tool yield and retain the returned session ID. A long-running command is expected. Use separate **read-only** probes to watch it.

```powershell
Set-Location C:/Users/nico/source/repos/MSUIClient/scratch/autopilot
& 'C:/Program Files/Git/bin/bash.exe' -lc 'bash r8w7-continue.sh --resume'
```

The continuation consumes this specific hold once, starts the loot-save, bag and Majordomo helpers, and resumes MC on the original save with the remaining whole minutes. It uses the normal scoped deployment, reconnect and readiness path. It preserves the original MC log and writes `r8w7-mc1b.out`. Verify the installed PID against disk and pin, 40 online and alive on the right save, bridge HELLO and retained cleared spawns, route on with recording off, no extra enchant pass and a real next pull. Check `r8-progress.sh`, the tally, `r8w7-mc1b.out` and actual server records together. The progress script says “between segments” while parked.

If the check fails, diagnose the exact mismatch. A running controller takes precedence. A changed save, expired reset, stale helper or interrupted setup needs reconciliation against the server. **Do not bypass the checks, clear the start marker to retry blindly, run the normal week start for W7, or create another MC lockout.** Recover the real state. The old `r8w7-mc1.out` says “resumed” at 11:23:51 as part of the review message. The following stop, pilot status and last fight confirm no new pull.

At handoff the live read-only check passed. The local script `r8w7-continue-test.sh` passed seven offline scenarios including the actual enchant decision script, a split MC/BWL night, early close, duplicate controller, altered time and unexpected second setup. The first real continuation belongs to the incoming lead.

The driver finishes W7, carrying remaining time into BWL once MC is clear and observing early closes. It does not start W8. After a confirmed `R8W7 WEEK END` and a stopped controller, run `bash r8-next-week.sh 7` once for W8. In subsequent weeks use the number of the week just completed. This starts the next earned farm cycle and handles reset checks. Never queue multiple week drivers. Keep supervising the run until the mission is complete or Nico stops it. If using Codex scheduling, start a single follow-up heartbeat in your own thread on takeover, about every ten minutes. It should read state and tally, inspect the existing controller, fix stalls and review evidence. It must never start a parallel controller. Remove it when paused, stopped or complete.

## The rules that matter on every pull

- **Three nights of up to four hours per simulated week.** Count actual seconds across instances, 14,400 per numbered night. Count normal pulls, normal recovery, honest execution variance and gear checks. Exclude design failures and the recovery or downtime they caused, build work and setup. Never double-credit time while a normal fight runs. Use `bash credit.sh R8W7 SECONDS "start-end and evidence"` against the active segment only. Check the fresh deadline, tally and final CLOCK. Time between the parked exit and the new setup is off the clock.
- **Normal combat and earned loot.** No weakening encounters, GM kills, scripted success, forged kill flags, fabricated gear, forced loot, hidden revives or free stat boosts. Clearly label SETUP, rehearsals and invalidated attempts. Keep dated fight records, kills or scripted submissions, survivors, combat resurrection audit, encounter fields and permanent binds. A timestamp or a displayed health percentage alone can mislead. Match map, save, roster and actual pull as instance IDs and fight numbers repeat. Majordomo submits. Verify his event and cache separately.
- **Gear and preparation.** Keep the same roster and upgrade-first council. Let rolls settle, save and verify the council transaction and actual item GUIDs, owners, equipment and bags. Protect ammo, reagents, alternate kits, scales and Onyxia Scale Cloaks. Do not recreate items to transfer them. Apply appropriate enchants once before the next numbered night, including newly won gear. No enchanting on the acquisition night, instance transition or same-night resume. Check the saved result and eligible worn and carried items. Report gaps. `r8-worn-delta.py`, `r8-worn-enchant-audit.py`, `r8-verify-prep.sh` and `r8-check-night-items.py` separate ownership, use and enchant coverage.
- **Fix and retest directly.** Use the [raid method](RAID_CONCEPTS.md) to find the first causal failure. Reconstruct approach, patrols, assignments, first hits, threat, movement, sight, spell availability, healing, mana and recovery. Separate an order from an executed movement, a cast start from a landed aura, and a wipe's lowest health from its reset display. If the fight is still available, fix it now and test it again on this save. After a win, stage any untested adjustment for the next lawful pull and record N=0. No artificial resets to get another sample.
- **Scope each tactic.** Boss, raid, patrol and pack knowledge are allowed. Reuse execution primitives. Register behavior in `SuiTacticScope.h`, gate with `SuiTactic::On`, restrict to the actual map and creatures or spawns, preserve behavior elsewhere and respect human control. File every wipe against its map ID. Consult the ledger before changing behavior and record the hypothesis, evidence, result over N pulls and keep/revert decision. Revisit a reverted idea only with new evidence. Keep generated maps generated.
- **Know when to bank progress.** If positioning, execution and recovery are credible and tank durability, healer endurance or damage are the limiting factors, call the week promptly, keep the loot and start the next week. No spending hours on marginal tweaks. For BWL the current loop reads an exact boss name in `R8W7-close-after-wipe` at the next matching real wipe. Use only after an evidence-based decision. Confirm EARLY CLOSE, recovery, CLOCK and WEEK END. Do not manufacture a wipe just to trigger that path.

## Engineering and evidence

Use only Classic VMaNGOS on `wowvmangos@192.168.0.2`, runtime `~/vmangos/run`, game port 8085. The owner authorizes scoped Classic Core and web app builds, deployments and restarts, and normal test gameplay. Verify services before touching them. Protect TBC, BWL Lab, unrelated characters, services and local changes. No host reboot, direct SQL writes, database or world-state restore/swap, commits, pushes, branches or worktrees. Use read-only SQL and normal gameplay persistence. Use only the existing SuperUI roster, group 4, GUIDs 115–142, 150–160 and 171. Historical Testwar authorization does not make GUID 787 the current bot leader.

The timestamps here use the **Classic server clock**. Inspect `~/vmangos/run/bin/Server.log`, `~/vmangos/run/etc/sui-autopilot-fights.jsonl`, the weekly tally and dated archives under `~/cand-r8mc/evidence` or `~/cand-r8bwl/evidence`. Preserve evidence before a restart rotates it. Check the installed executable against `~/sui-pin-mangosd`. The next local pins in `r8-mc.pin`, `r8-bwl.pin` and `r8-ony.pin` can differ from live. Inspect `r8-pin.sh`, `pinset.sh`, `r8-restart.sh`, `r8-retry-live.sh`, `week-loop-r8-live.sh` and `r8-bosswin.sh` before changing control flow. Never edit a Bash script being read by the active driver in place.

Develop against the matching isolated `~/cand-r8mc/vmangos` or `~/cand-r8bwl/vmangos` source, preserving all preceding fixes. Replay real evidence and test the smallest change and its exclusions. From the candidate directory run `bash raid-tactic-scope-check.sh --local vmangos` and `cmake --build build --target mangosd -j3`. Run the possession checks per AGENTS and both client builds if changing client code. Archive source and binary, verify hashes, deploy only at safe recovery between attempts and confirm running PID, saved state and roster. A compile or simulation alone proves no live outcome. Do not interrupt a good pull for an unrelated build.

## Where to push after MC

W6 finished Ony 1/1, MC 10/10 and BWL 6/8. The frontier is **Chromaggus, R85784**. On W6 attempt 3 the boss reached 16% despite the wipe summary saying 100%. The raid had 38 alive at 20%, eight of nine healers reached their mana limit. The call at 08:54:07 was fair. Preserve the mage lead and healing from cover. Compare actual breath pair, threat, coverage, line of sight, incoming damage and mana at 20% with the previous weeks. W7 earns its own result. Nefarian, AQ40 and Naxx still need live progression. Extend orchestration, maps, acceptance and loot support as required. Never assume the current MC/BWL scripts drive later tiers automatically.

Keep [current state](COMMANDER_RAID_STATE.md), the [ledger](RAID_TACTIC_LEDGER.md) and this handoff consistent. Report meaningful progress, blockers and design discoveries concisely. For each update say what cleared, what failed and why, gear actually worn, time charged and excluded, what is live versus staged, and what you are doing next. Keep routine polling quiet.
