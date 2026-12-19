# Voice World Builder — speak, and the World Builder builds

Owner idea, 2026-12-08 (Nico): walk through Creator Mode, say what should be there, and watch it appear.
A transcriber feeds a model; the model calls the World Builder's existing agent commands. The human keeps
every creative decision; the machine does the tool work.

## 0. Start here (updated 2026-12-15)

The [shared Creator voice plan](VOICE_CREATOR.md) sets the current input and
send behaviour for both editors. Spell Studio has a typed rehearsal. The
World Builder status below covers world tools only.

**What this is.** Sections 1-6 are the design (written 2026-12-08 from a study of `WORLD_BUILDER.md`,
`WORLD_BUILDER_HANDOFF.md` and the script driver). Section 7 is the dated log of what was actually built.
Scope is the creation side in Creator Mode only (§2, §6).

**Where we are.** Only the vocabulary half of slice V3 (§4.5, the model index) is built. It was done first
because the model cannot place "a small human inn" without knowing what each of the game's 6,600 models is.
Nothing of the voice loop itself exists: no sidecar, no microphone, no transcriber, no model call, no context
line, no result lines, no `place-here` / `nudge` / `turn`, no grouped undo (slices V1, V2, V4-V6 are untouched).

| piece | state |
|---|---|
| Census of every WMO and world M2 (size, interior, furnishing sets, where the stock world uses it) | done: `MSUIClient/Data/model-index/census.json`, 6,632 rows (65 are files missing from the MPQs) |
| Agent tags for buildings and props, from pictures | done: `agent-tags.json`, 6,567 models (4,964 high, 1,204 medium, 399 low confidence) |
| Agent tags for building interiors, per furnishing set | done: `interior-tags.json`, 630 entries over 370 buildings (23 unusable) |
| Ground texture census and tags | done: `ground.json`, `ground-tags.json` (324 textures) |
| Tagging station in Creator Mode (Tags panel + `tag-*` script commands) | built; the panel has NOT been clicked through by hand |
| Owner review in his own words (`owner-tags.json`) | not started: file is `{}`. The plan is agents tag first, the owner is QA by voice |
| Search over the index ("small human house" -> models) and `swap` / "smaller" | not built; `find` is still a substring match on paths |
| Transcriber | not chosen, not installed. Downloading one needs the owner's explicit yes (§6.2 lists candidates) |

**Where things are.**

- Data and its formats: `MSUIClient/Data/model-index/` and the README there. Untracked in git as of this date
  (the owner does all git); it is meant to be committed as is.
- Station code: `MSUIClient/GameLoop/CreatorMode/GameLoop.Creator.ModelTags.cs`; its script commands
  (`tag-origin`, `tag-show`, `tag-family`, `tag-set`, `tag-inside`, `tag-stand`, `tag-snap`, `tag-shots`) are in
  `GameLoop.Creator.WorldBuilder.Script.cs`.
- Generators and helpers: `tools/model-census/` (each script's header has its usage). The briefs given to the
  vision agents are in `tools/model-census/briefs/`.
- Working files (render scripts, shots, sheets, batch facts and results) go under `scratch/model-tags/`, which
  is git-ignored and disposable. Pictures are deleted after tagging (owner rule: no screenshot hoarding).

**How to redo or extend a tagging pass** (props shown; interiors and ground are the same shape):

1. `python tools/model-census/family-script.py props scratch/model-tags/<stage>` writes `render.txt` and
   `batches/NN.facts.json`. `redo-props.py` does the same for only the rows that need a better picture.
2. `bash tools/model-census/run-stage.sh <stage>` waits until no client runs, launches a hidden Creator client
   on the script through `tools/worldpack/launch-wb.ps1` (it uses the DEBUG exe, so build Debug first), joins
   the shots into `sheets/` and prints failed / snaps / skipped. About 6.5 s per picture. One client at a time;
   never close a client that has a window, it is the owner's.
3. One vision subagent per batch, prompted with the matching brief and its batch number; each writes
   `batches/NN.tags.json`. A batch takes two to four minutes.
4. `python tools/model-census/merge-agent-tags.py [--interiors|--ground] scratch/model-tags/<stage>/batches/*.tags.json`
   validates and merges. Then delete the sheets.

**What to do next, in order.**

1. Owner QA: click through the Tags panel once (rows, furnishing, step inside), then let the owner review by
   voice or typing; his words land in `owner-tags.json`.
2. Index search: a lookup over census + tags + owner words that the future model tool and the panel both call,
   then `swap` and "bigger / smaller / another like it" (rest of V3).
3. Slice V1, the actual loop: sidecar in `tools/voice-builder/`, context line, result lines, `place-here`,
   `nudge`, `turn`. Needs the transcriber decision first.
4. Optional data repairs, listed in the last §7 entry: better standing spots for a handful of buildings,
   several spots for city and dungeon models, props that do not draw, inflated census bounds, and races missing
   from the tag list (satyr, harpy, demon).

**Rules that apply here** (from `AGENTS.md`): no commits, pushes, branches or worktrees; build the client in
Debug and Release after code changes; `interface-wire-check --shared-docs-only` and `--imgui-policy-only` stay
green; no feature may depend on a hand-made git-ignored file; downloads need the owner's permission.

## 1. What exists and what does not (as read 2026-12-08, before any work; §0 has the current state)

| part | state | where |
|---|---|---|
| Agent face for every World Builder action | exists: about 58 script commands that call the same code as the panel | `GameLoop.Creator.WorldBuilder.Script.cs` |
| Commands accepted while the client runs | exists: the `MSUI_WB_SCRIPT` file is a live console, appended lines run as they land | same file, header |
| Every edit audited and undoable | exists: one `wp_op` per edit with before/after; undo = inverse op | `WORLD_BUILDER.md` §2-3 |
| Roads, graded paths, linked packs, rings, patrols, footprint levelling | exist as commands: `carve`, `mobpack`, `spawnring`, `patrol`, `pad` | script driver |
| Placement checks (clipping, floating, buried, off-road, slope, reachability) | exist, but run at publish or in the verify pass | `WORLD_BUILDER.md` §7 |
| Microphone, transcription, any model call | does not exist in the client or the web app | — |
| Command results as data | does not exist: commands print `[wbscript]` lines to the console log | — |
| Model knowledge (size, style, door side) | does not exist: `find` is a substring match on MPQ paths | script driver `find` |
| "Here / that / behind me" resolution | partly: `status` prints position and ground; the pick tool resolves a mouse click | `WorldBuilder.Common.cs` |
| Undo of one spoken sentence | does not exist: undo reverses the pack's last single op | — |
| Relative edits ("a bit left", "turn it toward me") | does not exist: `move` takes absolute coordinates | — |
| Fences, object rows along a path, settlements | do not exist | — |

## 2. Where this sits: the creation side only

Dictated edits are World Builder DRAFTS, exactly like edits made with the panel: ghosts and preview terrain
in Creator Mode, saved as audited ops. Publishing them to the live world is the existing pipeline
(`WORLD_BUILDER.md` §2) and is unchanged by, and outside, this feature. Voice replaces the hands on the
panel, nothing else.

## 3. Shape

```
mic ─▶ sidecar (start/stop, transcriber, explicit send, router)
          │  reads   wb-voice-context.json   (client writes it about once a second)
          │  reads   wb-voice-results.jsonl  (client appends one line per finished command)
          ├─ fixed grammar: undo, bigger, smaller, left/right/forward/back a bit, rotate, publish
          └─ model: everything else ─▶ one or more tool calls
          ▼
   appends lines to the live script file ─▶ World Builder script driver ─▶ /WorldPacks ops (audited)
```

Decisions:

1. **The sidecar is its own process.** The client gets no microphone code and no model runtime. Anyone can
   swap the transcriber or the model. It is tracked in this repo (`tools/voice-builder/`), per the owner rule
   that a feature may not depend on a hand-made git-ignored file.
2. **The transport is the existing live script file** for the first slice. A socket can replace it later;
   the command set stays the same.
3. **The model never computes geometry.** It picks a tool and fills names and intent. Code resolves
   positions, footprints, ground height, spacing and rotation.
4. **Send ends a turn.** A pause leaves the words editable. “Put a tavern there.
   Actually, something smaller” stays one request until Send.
5. **Start and Stop control capture.** A configurable shortcut (initially Space
   while voice has focus) sends one turn and leaves capture on. Partial matches are read-only.
6. **Every dictated edit stays an ordinary audited op.** Publishing remains a manual action.

## 4. Components

### 4.1 Context line (client)

`wb-voice-context.json`, rewritten about once a second and on every selection change:

- pack, map, player position and facing, ground height;
- what the camera centre ray hits: ground point, or a placed object / spawn with id, name and distance;
- the selected object, if any;
- the last N things built this session: id, kind, name, utterance id.

"That building" is resolved by the client's ray, in code. The model reads "looking at: placement 12,
farmhouse, 18 yd", never geometry.

### 4.2 Results as data (client)

Each script command appends one JSON line to `wb-voice-results.jsonl`: command, ok/error, the ids it
created or changed, and the rejection text when a save was refused. Without ids the model cannot refer
back to what it built.

### 4.3 Relative and anchored commands (client, script driver + panel parity)

New script commands, each with a panel counterpart per the two-faces rule:

- `nudge <id|last> <forward|back|left|right|up|down> <yards>` — relative to the speaker's facing.
- `turn <id|last> <degrees> | toward-me | toward <x> <y>`.
- `resize <id|last> <factor>` (M2 only; a WMO has no scale, so "smaller" on a building means "swap for a
  smaller model" and goes to the model).
- `place-here <model> [ahead <yards>]` — at the looked-at ground point, or in front of the speaker.
- `swap <id|last> <model>` — replace the model, keep position and heading.

### 4.4 Utterance-grouped undo (web app)

Every op carries an optional `utterance` id. `Undo` gains a mode that reverses every op of the newest
utterance not yet undone, newest first, as one audited action. One sentence that made forty objects is one
"undo that". This is the main server-side change. Until it lands, voice is limited to single-op commands.

### 4.5 Model index (generated, tracked)

BUILT as a folder, not one file: `MSUIClient/Data/model-index/` (see §0 and §7). The original design, a
generator in the style of `tools/road-survey`:

- per WMO/M2: bounding box and footprint from the file;
- a census of where the stock world places it: zones, count, near a road, in a town, usual neighbours;
- tags derived from the path and the census (human, orc, farm, inn, ruin, fence, lantern, tree...).

Door side is the part expected to need portal data or hand tags; treat it as unknown until measured.
"Tavern, but smaller" then becomes a lookup: same tags, next footprint down.

### 4.6 Instant placement checks (client)

The verifier's placement findings (G2 clipping, G4 floating/buried, G5 road and squareness, slope) run at
publish today. Voice needs them at placement time, on the draft: a placement that fails is still made, and
the result line carries the finding so the model can say "that clips the barn; move it?" or call `pad`.

### 4.7 Compound tools (client, deterministic)

- `along <path|x y ...> <model> every <yards> [side left|right|both] [offset]` — lanterns, trees, posts.
- `fence <model> around <id|polygon>` — closed run of segments, fitted to the ground.
- `scatter <model[,model]> <count> <x> <y> <radius>` — the panel's scatter, as a command.
- `settlement` is NOT a first tool. A village is a sequence of the above that the human directs sentence by
  sentence; an autonomous "build a town" contradicts the point of the feature.

### 4.8 Router and model (sidecar)

- Fixed grammar first, no model: undo, nudge, turn, resize, publish, cancel. These must feel instant.
- The model gets the context line, the recent results and about 15 tools. It returns tool calls only.
- Quests, NPC dialogue and story go to a slower, larger model and come back as a `questui` draft or a
  content batch for review. They have no real-time requirement.
- Whether a small local model selects tools reliably is untested. Latency targets are to be measured in
  the first slice, not assumed.

## 5. Slices and acceptance

| slice | builds | done when |
|---|---|---|
| V1 loop | sidecar (start/stop, explicit send, transcriber, fixed grammar + model), context line, results lines, `place-here`, `nudge`, `turn`, single-op undo | spoken "put a barrel here / left a bit / turn it / undo" works ten times in a row on a disabled QA pack, measuring Send to ghost |
| V2 undo | utterance id on ops, grouped undo | one sentence that makes 20 objects is removed by one "undo that"; audit rows show both |
| V3 index | model index generator, `swap`, "bigger/smaller/another one like it" | "a small human house here" picks a model whose footprint fits the looked-at ground |
| V4 checks | instant placement findings on drafts, auto `pad` offer | a building spoken onto a slope reports buried/floating before publish and is fixed by voice |
| V5 compound | `along`, `fence`, `scatter`; roads by voice through `carve` + road styles | "a dirt road from here to that bridge with lanterns every 15 yards" is one utterance and one undo |
| V6 life | NPCs, linked packs, patrols by voice; quest drafts from the larger model | a spoken camp passes pre-flight; after publish the full verifier tiers pass |

Every slice ends with the existing gates: `--world-builder-only`, `--shared-docs-only`, client Debug and
Release builds, and for anything published the three verifier tiers of `WORLD_BUILDER.md` §7.

## 6. Scope and open questions

Owner scope, 2026-12-08: this initiative is the CREATION side in Creator Mode only. Publish, map rebuilds and
the live client are the existing pipeline's business and are not part of it; voice in the live client is out
of scope; comparisons with other projects are out of scope.

1. **Do drafts block the Creator character?** ANSWERED 2026-12-09: no, draft buildings are not solid
   (`WmoRenderer.SnapshotCollision` skips live placements); making them solid is still open. Original note: a dynamic collision lane exists for live server objects
   (`WmoRenderer.TryRaycastDynamicCollision`, `DoodadRenderer.TryRaycastDynamicCollision`, fed to the
   controller as `CharacterController.DynamicCollisionProbe`). World Builder ghosts use the same
   `AddDynamic` renderers but it is not established that the probe accepts their keys. Expected: a small
   change lets a spoken building be walked into at once. Confirm with `walkprobe` against a ghost.
2. **Transcriber.** Target: open weights, fits in 8 GB VRAM, streaming. Candidates as of 2026-12 (from
   secondary roundups, to be checked against the model cards): NVIDIA Nemotron Speech Streaming 0.6B,
   NVIDIA Parakeet TDT, Mistral Voxtral Mini 4B Realtime, Whisper large-v3-turbo as the known baseline.
   V1 measures them on the owner's voice with World Builder vocabulary.

## 7. As-built log

Newest entry last. Counts in older entries are superseded by later ones; §0 has the current totals.

### 2026-12-08 - census and tagging station (first build)

- `tools/model-census` measures every WMO root and world M2 and where the stock world places it; output
  `MSUIClient/Data/model-index/census.json` (816 buildings, 5,816 props, 377,138 stock placements).
- Creator Mode has a **Tags** panel (`GameLoop.Creator.ModelTags.cs`): one model at a time in the world with
  the Creator character as the scale figure, its measured facts, the agent's tags and the owner's words and
  verdict (confirmed / junk). Data lives in `MSUIClient/Data/model-index/` (README there): `census.json`,
  `agent-tags.json` (regenerable) and `owner-tags.json` (the owner's words verbatim; only the station writes it).
- Spoken input: lines appended to `scratch/model-tags/inbox.txt` act like typed input (next, back, skip, junk,
  turn, closer, farther, or free words). No transcriber is wired yet.
- Script commands `tag-origin`, `tag-show <census index|path>`, `tag-stand <0..3>`, `tag-snap <dir>`,
  `tag-shots <dir>` render models for the vision pass; `tools/model-census/sheets.py` joins the two views.
- Test: 18 town-size buildings rendered in 155 s including client start (about 6.5 s each) on Shimmering Flats
  (map 1, -5850 -3550) and tagged from the sheets. Live placements are dropped when tiles rebuild after a
  teleport, so the station re-places the model when it goes missing.
- Not done: furnishing sets cannot be shown (the live placement path has no doodad-set argument); wandering
  creatures walk into the showroom; props have no family grid yet; the panel was checked from one screenshot,
  not clicked through.

### 2026-12-09 - buildings tagged; backdrop, family rows, interiors, furnishing sets

- **Buildings under 150 yd are tagged**: 569 of 815 in `agent-tags.json` (323 town-size, 223 at 60-150 yd, 23 under
  15 yd), by vision subagents in batches of 40 from two-view sheets (`scratch/model-tags/BRIEF.md` is the brief).
  Render about 6.5 s per building; a batch of 40 tags in about two minutes.
- **Empty backdrop** (station default): black world, a ground disc under the subject, sky/water/NPC previews off,
  everything past the subject fogged out and not drawn (renderer draw distance pulled in). The void stage cannot be
  used to look at a building: it clips WMOs to a floor band.
- **Props**: `tag-family <index,...>` shows a numbered row (character at the west end as the scale figure, camera
  looking north). `tools/model-census/family-script.py props` cuts the 5,752 props into 1,432 rows by race/zone
  folder, smallest first, at most 10 per row and 5x size spread. Small single props stand BESIDE the character.
- **Interiors**: the census records a standing spot per building (`inside`: a floor of the largest interior group
  with a ceiling at least 3 yd above, found from face normals; 370 of 381) and the room sizes. `tag-inside <0..3>`
  stands there; doorway (portal) culling is switched off while inside, because the flood hid whole rooms of a live
  placement. `family-script.py interiors` renders four directions per furnishing set (630 sheets).
- **Furnishing sets**: `WmoRenderer.AddDynamic` takes a doodad set, and `WmoRenderer.DynamicDoodads` returns the
  set's props so the station can place them (the live placement path does not draw them). `tag-set <n>`; the panel
  has "Furnishing (next)", "Step inside", "Back outside".
- **Draft buildings are not solid** (answers §6.1): `WmoRenderer.SnapshotCollision` skips live placements, so a
  World Builder ghost has no collision for the Creator character.
- Known limits of the showroom: a model made for a slope, water or a cliff shows only what is above flat ground
  (docks, crypts, mines, caves, oubliettes); a few models render black or untextured; rope-bridge spans did not draw.

### 2026-12-09 (later) - ground, props and interiors tagged; station fixes

- **Ground textures**: `ground-sheets.py` builds contact sheets straight from the BLPs; 324 textures tagged in
  `ground-tags.json` (surface, colour, zone feel, road/edge use).
- **Props**: three passes of family rows (`family-script.py`, `redo-props.py` picks the rows to redo: untagged,
  low confidence, or a note that says the subject was cut off; `--wide <log> <yards>` adds rows whose camera ended
  farther than the limit). Rows wider than 30 yd now use a fixed camera (`Camera.AuthoredPosition/AuthoredTarget`),
  because the orbit camera stops at the 40 yd zoom limit and at collision.
- **Interiors**: `TagStandInside` now puts the standing spot through the same placement matrix as the building
  (the showroom turns an unrotated WMO a quarter turn; before the fix a third of the pictures were taken outside).
  630 sheets (370 buildings x furnishing sets) tagged in `interior-tags.json`: 434 high, 145 medium, 51 low,
  23 marked unusable.
- **Known limits (interiors)**: one standing spot per building, so whole-city and dungeon models (Stormwind,
  Orgrimmar, Booty Bay, Dire Maul, Gnomeregan, Caverns of Time arms) show one chamber or nothing useful; rooms
  with no floor of their own, or below ground level, show the showroom ground instead of the floor and can hide
  low furniture; a spot on a staircase or against a wall (orc mage towers, zeppelin house, GuildHouseB) blocks
  views; underwater rooms render as haze; several furnishing sets look the same from the spot as the default set.
- **Known limits (props)**: models with nothing to see (sound, fog, collision, energy trails) cannot be tagged by
  sight; a few census bounds are inflated and leave the subject tiny in its row; satyr and harpy are not in the
  race list (tagged `neutral`).
- **Coverage**: `agent-tags.json` holds 6,567 models (4,964 high, 1,204 medium, 399 low) = every census model
  whose file exists; the other 65 census rows are `missing` (referenced by the world, absent from the MPQs).
- Not done: the panel's row review has not been clicked through by hand; no transcriber is installed.
