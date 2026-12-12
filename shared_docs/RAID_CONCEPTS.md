# What it means to raid: concepts, plan and diagnostic order

**Status: WORKING DRAFT, written 2026-12-08, updated 2026-12-09 after four weeks of rerun 7 (Claude, autopilot lead).**
**The owner read it on 12-08 ("I think you have the gist") and told the lead to work by it; it is not yet a binding law.**
**Current run state and the open work are in `AUTOPILOT_HANDOFF.md` section 0.38. Section 8 below is what the first weeks taught.**
Every "Have today" cell marked *unverified* is a guess until someone reads the code or measures it.

This page exists because the raid records are organised by date (the ledger), by place (the raid map) and by boss
(the playbook), and nothing is organised by what a raid has to manage. Agents therefore fix the latest incident at
one spot and never see the concept behind it. Example: twelve tactics handle patrols before a pull; nothing reacts
when a patrol joins a fight anyway (section 4, pillar 7).

## 1. The target

Owner, 2026-12-08:

- Molten Core clears in **1.5 to 2 hours by week 10**, without much ado, for a simple guild that is not even
  semi-hardcore.
- Later it should be possible to select a profile such as "semi-hardcore" and get bots that play faster and harder.
- Per-boss scripts are accepted. The goal is that the workflow produces the result, week after week.

Earlier standing statements that still apply: bots raid like people (11-23); a believable progression from pre-raid
gear, wearing only earned loot (11-14); no cheating in combat (09-23).

## 2. Where I disagree or want a decision

1. **"By week 10" is the wrong axis for the 2-hour target.** Measured with `night-clock.py` on rerun-6 nights of about
   218 minutes: 70 to 80 fighting, about 70 between pulls (median gap 50 seconds), 33 to 44 in slow gaps of 3 to 10
   minutes, 22 to 33 recovering from wipes. Gear shortens only the fighting. Fighting plus normal gaps is already
   about 140 minutes, so 2 hours also needs fewer or shorter fights (a skip list, larger pulls), not only fewer
   wipes. None of that depends on the week number.
2. **Trash and patrols must not be solved per site.** Per-boss scripts are fine. But 68 of the 77 route steps are
   trash, and trash wipes have stayed at 1.6 to 2.9 a week through four reruns while site rules were added. Trash
   needs raid-wide capabilities (scoped to the raid map, which the scope law allows), not one rule per pack.
3. **A question list alone will not hold.** Agents will answer "has this happened before?" wrongly unless the ledger
   can be searched by concept. Each ledger entry needs a pillar tag (section 6, question 10).
4. **Build the profile dial now, with one profile.** "Semi-hardcore" is only selectable later if today's behaviour is
   a set of named thresholds (rest level, pull size, skip list, consumable tier, when to call a wipe) and not
   constants scattered through tactics.
5. **I could not source the 2-hour figure.** The only timed clear my search returned was 3.5 hours for an unusual
   40-mage group. Two hours matches how experienced Classic guilds are commonly described, so I am treating it as
   your number and a fair one, not as a researched benchmark.

## 3. What a raid is

A raid night is one loop, repeated about 80 times:

**move, look, plan the pull, pull, fight, recover, loot, move.**

What makes it a raid and not 40 characters near each other:

- **Someone is always looking.** The leader and the tanks watch what is coming (a patrol, a second pack, a respawn)
  and say so before it arrives.
- **Jobs are assigned before the pull.** Guides describe 40-player leading as an assignment problem that is mostly
  finished before the fight: who tanks what, who heals whom, who pulls, who controls what, who the damage dealers
  follow (the main assist).
- **Pulls are brought back.** The puller draws the target to where the raid stands, in as small a group as possible.
- **The plan is expected to break.** When it does, people react in seconds: an off-tank grabs the extra mob, a
  warlock banishes it, the raid backs up, or the leader calls a wipe early to save time.
- **Time is managed.** Wipes are expensive mostly because of the time they cost; veterans describe one wipe in
  Molten Core cascading into more through trash respawns. A casual raid is steady, not fast or perfect.

## 4. The pillars

For each: what people do, what the bots have today, the gap, and the dial a profile would turn.

| # | Pillar | What a human raid does | Have today | Gap |
|---|---|---|---|---|
| 1 | **Preparation** | Buffs, consumables, resist gear, assignments set before the first pull | Raid prep sets, supply file, nightly enchant, loot council with re-equip | Council slot disagreements; full bags blocking upgrades |
| 2 | **Awareness** | Watches patrols, adds, respawns and who has aggro, all the time | Patrol routes known from waypoint data and used in planning | *Unverified* whether anything watches during a fight; no "something is coming" signal found |
| 3 | **Pull control** | One puller, one group, brought back to the raid | Pull planner, route runner, camps, about 12 patrol-avoidance tactics | Pull spots sometimes inside the pack or on a patrol walk (s66, s8, P56729) |
| 4 | **Tanking and threat** | Each mob has a named tank; threat is respected | Tank duty, taunt etiquette, threat holds, fear ward | Golemagg: main tank left the boss for an add (12-07) |
| 5 | **Target discipline** | Everyone follows the main assist; crowd control is kept up and not broken | Kill order, banish and curse assignments, per-boss focus rules | Crowd control not renewed (Majordomo healers); *unverified* in general |
| 6 | **Positioning** | Spread, stack, face away, move as the fight moves | Many scoped spacing and facing tactics | Mostly per boss; *unverified* for trash |
| 7 | **Reaction when the plan breaks** | Off-tank picks up the extra mob, control it, back up, battle-rez, or call the wipe early | A free tank takes a loose elite (`TankDuty`); from 12-08 a tank holding one elite takes a second when no tank is free (`busy-tank-takes-loose-elite`) | Measured 12-03 to 12-07: an uninvited elite joined 258 of 1372 trash fights and caused 34 of 52 losses. No control of the extra mob, no backing up, no early wipe call |
| 8 | **Healing and mana** | Healers assigned to tanks or groups; mana managed across the whole night | Tank and raid healer split, incoming-heal awareness, some per-boss mana rules | *Unverified* how mana is paced between pulls |
| 9 | **Pace** | Short rests, pull as soon as healers are ready, skip what can be skipped | `human-rest`, fixed route of 77 steps; median gap between pulls 50 seconds | 33 to 44 minutes a night in gaps of 3 to 10 minutes, cause not yet broken down. *Unverified* how many of the 77 steps a human raid would skip |
| 10 | **Recovery** | Soulstone or self-rez, resurrect, rebuff, back in within minutes | Fast recover; many wipes take the "full path" with a server restart | A restart is not something a raid has. Recovery spots have caused further wipes |
| 11 | **Boss knowledge** | Knows each fight | Per-boss playbook and scoped tactics for all ten bosses and Onyxia | Garr wipes in over half of weeks in every rerun; its fix was never built |
| 12 | **Loot and gearing** | Upgrades go to who gains most and are worn that night | Loot council, re-equip at revive, nightly bag clean | Unlooted corpses (Garr, four times in rerun 6) |

Not a pillar, but it decides whether any of the above can be trusted: **the test rig is not part of the raid.** A
night ended by a guard, a failed binary start or a mid-night deploy says nothing about how the bots raid and must be
recorded separately from raid results.

**Credited time (owner, 2026-12-08: "don't count incorrect actions as raid time-loss, so that we aren't adding extra
weeks for no reason").** A night gets back the minutes a bug or the rig took, so a week is judged on raid time only.

- Credited: a harness or server fault; a stall where the bots cannot act because of a bug (no path out of a recovery
  spot, a planner cycle, a route step waiting on a creature that is not there); a restart made to deploy; the rest of
  a night a guard ended.
- Not credited: fights, wipes and their normal recovery, rests, waiting on a patrol, walking. Those are how the raid
  plays, even when it plays slowly.
- How: `scratch/autopilot/credit.sh WEEK SECONDS "reason"` moves the running night's deadline and writes a `CREDIT`
  tally line; the night's `CLOCK` line then reports raid time and credited time separately. Every credit also gets a
  ledger entry naming the bug, because a credited stall is still a defect to fix.

**Profile dials (one profile today, named so a second is possible):** rest thresholds for health and mana; largest
pull size taken on purpose; which optional trash is skipped; consumable tier; how many deaths before a wipe is
called; how long the raid waits on a patrol before pulling through it.

## 5. The plan

The order follows where the time and the wipes are, not which boss failed last.

**Step 0. Finish this inventory.** Resolve every *unverified* cell by reading the code or by one instrumented night.
Add a per-night clock breakdown to the tally: minutes fighting, walking, resting, waiting on a patrol, recovering,
restarting, and lost to the rig. This replaces "bosses killed" as the weekly measure, because kill count swings from
5 to 9 on the same build.

**Step 1. Reaction when the plan breaks (pillar 7), starting with the uninvited add.** When a creature joins a fight
that the raid did not pull: a free tank takes it at once, healers are told, and if no tank is free it is controlled
or the raid backs toward the camp. This turns a trash wipe into a few deaths. It is raid-wide, scoped to the raid
map. Measure: trash wipes per week and deaths in fights with an uninvited joiner.

**Step 2. Recovery without a restart (pillar 10).** A wipe should cost about six minutes: revive, rebuff, walk back.
Measure: minutes from wipe to next pull.

**Step 3. Pace (pillar 9).** With steps 1 and 2 in place the raid can afford shorter rests and pulling through a
slow patrol. Decide the skip list with the owner. Measure: minutes not fighting per boss killed.

**Step 4. Profiles.** Move the thresholds touched in steps 1 to 3 into one named profile.

**Step 5. Transfer test.** Blackwing Lair, with boss scripts added but no new trash rules. If the capabilities are
real they carry over.

Arithmetic for the target, from the measured nights: about 75 minutes fighting and 70 between pulls today, plus 35
slow and 25 recovering. Removing all slow gaps and wipes still leaves about 145 minutes. Reaching 120 needs roughly
a fifth fewer or shorter fights as well.

## 6. The diagnostic order

When something goes wrong, an agent asks these in order and stops at the first one that answers it. The order
matters: each question is cheaper than the next and rules out a class of wrong fixes.

1. **Was it the raid or the rig?** Guard, restart, deploy, binary, harness script, log artefact. If the rig: fix the
   rig, record it as a rig loss, change nothing in the bots.
2. **What did it cost?** Minutes, deaths, or a boss not reached. If it cost nothing measurable, log it and stop.
3. **Has it happened before?** Search the ledger by pillar tag and by map id. Three or more entries under one pillar
   means the concept is missing; another site rule is not allowed.
4. **Which pillar failed first?** Walk them in the order things happen: preparation, awareness, pull control,
   tanking, target discipline, positioning, healing, reaction, recovery. The first "no" is the cause. Everything
   after it is a consequence (a tank death after a bad pull is a pull problem).
5. **Did the bots not see it, not decide, or fail to act?** Check the per-member telemetry (cast results, targets,
   positions) before forming a theory. Ragnaros was "gear" for fifteen days when the truth was that mages could not
   see him.
6. **What would a human raid have done at that moment?** One sentence, checked against a guide when unsure.
7. **Do the bots already do that somewhere else?** Another boss, another raid, generic group play. Widen what exists
   before writing something new.
8. **What is the widest correct level for the fix?** Capability for the whole raid first, boss script second, single
   site last. A site rule is allowed only when the site is truly unique.
9. **What does the fix cost in time?** Any wait, hold or skip states its minutes per night.
10. **How will we know?** Name the measure, the number of nights and the normal spread of that measure before
    deploying. One change at a time. Then log it in the ledger with its pillar tag.

## 7. Questions for the owner

- Is the pillar list complete? What does a raid leader manage that is not on it?
- How much of the 77-step route would your guild skip?
- When a patrol joins and no tank is free: control it, back up, or fight through?
- Does a casual raid call a wipe early, or always fight to the end?
- Is "minutes not fighting per boss" an acceptable weekly headline in place of kill count?

## 8. What the first four weeks taught (2026-12-09)

Each of these came from reading fight records after the written explanation had already been accepted.

- **Pillar 7 was narrower than I wrote.** A free tank already picks up a loose elite. The gap was only "every tank
  already holds one", and the tactic built for it fired 7 times in three weeks, 6 of them on Garr's adds. Uninvited
  elites are mostly a positioning problem, not a shortage of tanks.
- **Pillar 3 has a missing rule: a place the raid stands must be reachable by what it fights.** The pack before
  Golemagg wiped the raid nine times with its camp on a ledge the pack cannot walk to; 13 of 51 lost trash fights
  show the same signature (nothing killed, enemies back at full health). The same idea covers recover spots with
  no path out and the leader idling at the entrance when only Majordomo is left.
- **Pillar 10 was not the lever I thought.** Recovery already takes about 7 minutes a wipe; the restart inside it
  is 4 to 5 of those and removing it would save about a minute.
- **Pillar 9 is mostly patrol waiting and route length.** The median gap between pulls is about 50 seconds. The
  30 to 45 slow minutes a night are two-thirds waits before a patrol. Fighting plus normal gaps is about 140
  minutes, so two hours needs fewer or shorter fights.
- **Pillars 4 and 5 own the largest single cost: Majordomo.** In 16 fights his four Healers did 21 to 37 of the 40
  kills in every wipe; the difference between a wipe and a success is whether the Healers are on tanks after they
  wake.
- **The rig is its own category and gets its minutes back.** In four weeks 120 minutes were credited: a recover
  spot with no path, a PC restart, a guard whose second step never fired.
- **A new check can be wrong in the other direction.** The first reachability build reported "no path" for about
  half of all camps in its first 20 minutes. Question 10 ("how will we know?") includes checking that a new rule
  fires only where it should.

## Sources

- [Raid Leading and Assignments, Guild Order](https://guildorder.com/games/wow_classic/wiki/raid-leading-and-assignments)
- [Forty-man raid roster management, Guild Order](https://guildorder.com/games/wow_classic/wiki/forty-man-raid-roster-management)
- [Instance grouping guide, Vanilla WoW Wiki](https://vanilla-wow-archive.fandom.com/wiki/Instance_grouping_guide)
- [Molten Core raid guide, Warcraft Tavern](https://www.warcrafttavern.com/guides/wow-classic-molten-core-guide/)
- [Molten Core raid guides, Icy Veins](https://www.icy-veins.com/wow-classic/molten-core-raid-guides)
- [WoW Archivist: The classic Molten Core experience, part 2, Engadget](https://www.engadget.com/2014/08/26/wow-archivist-the-classic-molten-core-experience-part-2/)
- [Classic Molten Core full clear with 40 mages, Wowhead](https://classic.wowhead.com/news=319117.2/classic-molten-core-full-clear-with-40-mages)

Project evidence: `scratch/autopilot/week0-setup-1111.log` (tally), `shared_docs/RAID_TACTIC_LEDGER.md`,
`SuiBots/SuiTacticScope.h` (103 tactic rows), `run/etc/sui-raid-route.json` (77 steps: 68 trash, 8 boss, 1 other).
