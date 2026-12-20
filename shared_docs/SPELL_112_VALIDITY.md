# Spell Studio · Validity in build 5875

Treat the approved Studio performance as the creative reference. The test is
whether a player can follow the same action in the packed spell. Keep the
reference until both clients have been checked. The December 19 study uses
the original 1.12.1 build 5875 on Barrens Local, an isolated WSL development
realm, and MSUIClient on the same PC.

## Evidence required for a spell

| Claim | What earns it |
| --- | --- |
| Exports | A fresh workshop entry, decoded models and textures, resolved kits and rules, and a byte check of the actual MPQ. |
| Replayed in 5875 | Acknowledged visual events and identifiable in-world captures. Record the actual target and which events were substituted. |
| Visible | Find the intended shape in the frame and identify its position and direction. An empty frame remains inconclusive until the relevant interval has been sampled again. |
| Cast in game | A normal spellbook cast of the published ID, the correct server events, the expected result and the visible action. Count resists separately. |
| Matches both clients | Replay the saved Studio original, the shipped archive in MSUIClient without the recipe, and the original client with that archive. Compare the same action, distance and viewpoint. Confirm the full cast, including interruption and cleanup, before signing off. |

Use the narrowest supported claim. Studio's **1.12** line is a warning based
on the active recipe. Hover for the reason or open Finish. It updates with
the recipe and does not award passes by starter name. Review all applicable
checks in the [per-spell ledger](../tools/spell-studio-reel/5875-study.csv).
When a client differs, record the client, beat, visible consequence and cost
of the fallback. Preserve the Studio version when the fallback loses fidelity.

## Build rules

1. **Separate positioning and orientation.** Slot 4 follows the right wrist,
   including its rotation. The Studio preview can take the hand position
   and aim a prop independently. That override is absent from an ordinary
   kit. For a level prop try slot 2 (Base) with a caster-relative offset.
   Move vertices, pivots, submesh centres and bounds together. Keep local
   animation keys local. Check the near hand, far hand and first free frame
   from the front and side. A fixed offset can drift on another skeleton,
   during a turn or on a slope. Treat that as a limitation.
2. **Make the shot count visible.** A positive speed and an effect entry
   are needed for an ordinary traveling missile. Separate the launch event,
   flight, impact and damage result. A channel can tick ten times while the
   player sees no bullets. Never infer a trajectory from a combat log.
   Check aim and contact at short and long range, against a moving target
   and on an interrupted channel. A timed mesh inside a prop can show the
   start of a shot. It cannot track the target or confirm impact.
3. **Check the delivery mechanism.** MSUIClient reads extra motion from
   the M2 internal name in `SpellMissileLaw.AuthoredPath`. Those names do
   not program 5875. A single missile can carry beautiful animated geometry
   on a direct path while losing a hook, split, delay or returning branch.
   Count simultaneous branches and check the apex from an oblique angle.
   Bake local motion into the model when it can stay correct over the full
   range. Otherwise label the difference. Preserve the expressive path in
   MSUIClient.
4. **Read the export as edits to the source.** `BuildCreatorSpellEntry`
   emits changed compositions. An omitted kit inherits the source through
   Completer. A present stage with empty slots clears its attached models.
   An absent world effect, sound or proc override may also retain source
   data. Inspect the resolved DBC, including the missile attach ordinal,
   slot numbers and kit type. Unused character effect lanes are -1. Zero
   has meaning. Check for duplicate IDs as well as broken references.
5. **Keep every texture local to its intended material.** Compare paths
   case-insensitively and compare bytes. The study found 50 BLP paths
   carrying more than one payload across the library. Namespace conflicting
   textures and rewrite their actual M2 texture records, including on an
   otherwise untouched donor. Verify them in the final archive. Never
   replace a shared stock texture globally for one tint.
6. **Keep one-clip Sketch tracks safe across transitions.** Preserve the
   Stand lookup, playable animation table and the guarded range emitted by
   `SketchWriter`. Each declared Stand range has an extra zero pair on
   either side outside its count. The original Kunai charge crashed at
   `00714E72` when an adjacent value was interpreted as indices. A parser
   round trip had missed it. Test repeated charges, release and interruption
   after changing writer layout. Keep the emitter-lab regression.
7. **Choose the right live event.** Only a real aura tests removal, only a
   destination cast tests an empty spot and only an actual trigger tests a
   child spell. Check movement, weapon contact, channels and area cleanup
   with their intended actors. Test a ground spell with and without a unit
   on the spot. A control on a fixed NPC cannot validate these behaviors.
8. **Test release timing before replacing the projectile.** If the impact fires but flight is missing,
   keep the speed, target, missile and model fixed. Inspect the resolved cast kit. Compare the original
   release animation with 53 on a separate visual. Sample a range of times from release to contact.
   The event attached to a ranged pose can put the shot outside a single sample. Treat 53 as a control.
   Changing the gesture to make a bullet visible can spoil the bow draw or interrupt a held channel.
9. **Start each comparison in a clear scene.** Wait for the longest effect to clear, including debris
   and ground marks. Record the actor's pose. In a long unattended run the actor may sit. Sample again
   standing before ruling on the pose. Use a second pass at ordinary combat cadence to judge overlap.
10. **Validate the mounted tables as a set.** Each higher priority DBC replaces the entire lower one.
    Before allocating IDs, verify every existing carrier kit against the expected table. Check again
    after assembling the archive and reopen the MPQ to compare every member with its source. When a
    table is wrong, discard the whole affected run. A reused ID can display plausible but unrelated art.

## What the December 19 study established

The [ledger](../tools/spell-studio-reel/5875-study.csv) records the source ID, local visual carrier,
recipe warning, review points, frame counts, observations and export digest for each of the 242 starters.
An observation describes a sampled frame. It expires on edit. The recipe warnings are prospective
and apply to new work as well. Of 242 starters, 138 use authored flight, one has a grip override,
one uses the Studio volley, three have custom rays and 99 call for specific event checks.
These counts prioritize review. Some spells need several checks.

### In the original client

The study used the unmodified 5875 executable in a separate install with temporary visual tables.
Trst targeted Deputy Willem in Northshire at approximately 11.6 yards. Each capture follows the
realm acknowledgment of a visual command. This plays a visual and a release event. It does not learn
the donor, move the caster, start an actual precast, run a child spell or apply gameplay rules.
The three area entries (Comet fall, Falling cinder and Moonwell) still need destination checks.

| Sample | What was recorded |
| --- | --- |
| Initial | 546 requested samples after retakes. Explicit release, contact where applicable and one-shot charge and state proxies. |
| Oblique | 397 more samples. A late view for all 242 and a second flight sample for 155 authored missiles. |
| Controlled comparisons | 55 release replays plus two inherited charge proxies. The same three unchanged releases provided reference shots. |
| Spaced retakes | 92 close views of 46 spells. Six seconds of clearance after each capture. All 1,092 requested labels across the study were recorded. |

The raw overlay treated omitted kits as empty. In 22 missile cases the oblique sample showed no clear
missile. All 22 comparisons showed flight effects after the missing source release was restored.
Moonstorm and Falling cinder are convenient examples. A player sitting during part of the raw run,
slight changes in camera angle and adjacent effects limit exact comparisons. Never declare a model
incompatible from the raw replay alone. The comparison also restored omitted source impacts and
missiles for the affected non-projectile recipes. These are visual controls, not a complete simulation
of Completer.

In nine more cases a separate release used animation 53 in place of 46, 49 or 55. Compare the
oblique and release samples for Tracer round, Ironbolt, Bloodhorn and Starforge. A projectile could be
distinguished more easily with 53. A still cannot distinguish missing flight from delayed flight.
Use Wildfire, Falcon's return and Windcut Kunai as unchanged release controls. Midnight fan retained
several knife shapes in one assembly. Sixfold dawn showed a single gold streak in the sample. This
is why a recognizable projectile and a correct formation are separate checks.

The spaced run separated Bastion's castle from Iron keep's steel marks, the anchors and chains
from the birds in Murder of crows, and Sirocco's funnel from Starfall. The ledger flags possible
overlap in the earlier frames even when the retake clarified the effect. Compare the spaced views
before attributing any background effect to the current spell.

### MSUIClient after export

The reference pass used 120 Studio frames at 24 fps per recipe. The archive comparison uses
96 frames at 24 fps per assembled study visual in the Workshop without loading the plan.
Its separate practice target, camera, fixed cast clock and resolution differ from 5875.
Compare matching actions before comparing timestamps. For instance, the Workshop holds an
instant spell's precast for 0.8 seconds if present. With no missile or Studio plan it can
also wait 0.6 seconds after release to show contact. These are preview timings.
The study reconstructs precast and state
from the proxies, resolves omitted release kits, restores the authored release animations and
sets the casting time and duration columns. It does not reconstruct area gameplay, trigger
chains, actor movement, every donor override or any server code. Use the actual published
IDs for final verification.

The packed MSUIClient retained multiple paths in examples including Grimoire, Sixfold dawn
and Wild pollinators. The 5875 samples show a single main projectile in each. Retain the internal
M2 name when relocating a file. Never simplify these recipes globally to accommodate 5875.

**Beam differs** covers Cinder zenith, Winterglass and Night seam. Their colour and focus
survived in individual models on 5875. The connection itself appeared as blue lightning in
all three spaced tests. MSUIClient decodes the ray from a type 12 character procedure's fourth
parameter. The original Workshop loop only checked editable Studio dials, leaving the connection
out of packed previews. Play the decoded effective kit in the loop. The six packed retakes show
the three lightning discharges and the orange, cyan and pink rays. The original 1.12 client
still needs a separate visual solution for custom rays. Use **Check beam** for the three
lightning strand counts.

An early MSUIClient archive attempt used the published-only kit table as input. Heartwood
and Benediction stopped the probe, but earlier IDs had already resolved to incorrect models.
Discard that attempt in full. The corrected pass used the complete study tables and verified
the 1,406 raw members plus the overlay members against the files read back from their MPQs.

### Ordinary casts on Barrens Local

The published WSL patch-3 SHA-1 was `592deeffa4c129e68456d2d16ca94a1129f09737`.
These two spells also received ordinary spellbook casts against wolves. The other 240 received
in-game visual replays. No stock carrier was cast and no mass publication was needed.

**Windcut Kunai 40024.** Studio holds the blade flat. The published wrist attachment tilted in
both the original client and MSUIClient playing the archive. This localizes the difference to
the hand placement that Studio supplies. The separate `vanilla_kunai.py` trial used the Base
slot at (0.30, −0.54, 1.32) in caster space. A live 1.12 charge showed the blade forward by the
body and the throw hit. The MSUIClient archive trial also held the blade forward. The equipped
sword remained visible in MSUIClient. A second 1.12 charge sampled under attack showed empty hands
despite a subsequent hit. Recheck damage pushback, grip drift, weapon visibility and additional
skeletons before replacing the original. The flat trial remains local. Keep **Grip differs**.

**Rapid Fire Cannon 40025 and round 40026.** The raw starter plays one native shot. The WSL
version uses a 1.3 s assembly followed by a 1.7 s channel with a 170 ms child period. In the
18:47 local combat log a full channel produced nine hits and one resist. When the target died
early, the close-range attempt ended after two hits. In-game frames show the horizontal gun
and bright tracers. The tracer meshes travel for 480 ms, about 11.5 yards. They share the muzzle
clock and do not steer toward a moving target. The child handles the actual hit. MSUIClient's
offline archive replay shows the parent and individual round separately. Neither test establishes
ten native trajectories with Studio's varied endpoints. Keep **Volley differs**. The round's
low test damage is intentional for the local wolves. It is not a balance recommendation.

The two bake tools write local files only. Run `vanilla_cannon.py EXPORT OUTPUT` to prepare
the round. Supply `--round-id ID` to link an already completed round on that realm. Run
`vanilla_kunai.py EXPORT NEW_FILE` for the grip trial. Always start with the authored export
and check texture isolation before submission. Neither tool replaces the Studio original.

## Repeating the study

Use an isolated copy of the original client and an approved local QA
account. Never distribute a study MPQ. Its high stock spell IDs are local
visual carriers. Never learn or cast those IDs, and never install this
overlay into the normal game. The study does not require adding hundreds
of spells to Core.

- Build Debug and Release. Run `tools/spell-studio-reel/run.ps1 -mode library -tag NAME -wait`.
  Check the count, unique names and absence of error files in
  `scratch/reel/NAME/studio-library`.
- Run `python tools/spell-studio-reel/vanilla_study.py DATA LIBRARY STUDY`
  against the same 5875 Data directory and a fresh output directory.
  Run `study-plans.ps1 STUDY` in a fresh pwsh with the same Release assembly.
  Use `pack-study.ps1 STUDY` to build the local overlay. Verify every
  member. The raw diagnostic deliberately isolates explicit edits.
- Run `python tools/spell-studio-reel/study_release.py STUDY TOP_KIT_OVERLAY RESOLVED`
  and pack RESOLVED separately. Supply the folder containing the highest
  priority kit DBC, normally STUDY/overlay. Do this before drawing conclusions
  about a missing release. Compare the raw first pass with the inherited
  replays and unchanged controls. Altered animation IDs are experiments.
- Only in the isolated client, load the raw overlay as patch-6. The test
  addon loads StudyManifest.lua then Study.lua. It is scoped to Trst on
  Barrens Local. Stage positions this QA actor 11.6 yards from Deputy
  Willem. Run/Stop plays explicit stages. Later records another view at
  61% nominal travel and 590 ms after expected arrival. Check the camera
  includes both actors. A fresh launch is required for changed archives.
- `study_report.py STUDY SCREENSHOTS` decodes the magenta-ended strip.
  It writes Retakes.lua for missing first-pass samples. Load that file
  after Study.lua and use Retry. For the comparison launch, layer RESOLVED
  as patch-8 and load Variants.lua before Study.lua. Pair replays the
  affected cases. For the spaced retest, load a Lua array named StudySpaced
  before Study.lua with the indices needing clearance. Use Spaced with that
  same overlay and pass the same indices as a JSON array to `--spaced FILE`.
  The strip ends in yellow on these samples. Never leave diagnostic overlays or elevated access active
  after QA.
- Use `run.ps1 -mode tomes -takes 'Name|Name' -tag parity001 -frames 120 -wait`
  for Studio references. Use distinct numbered tags for batches. Use
  `-mode archive -archiveData DATA -takes 'ID|ID' -tag NAME -wait` to
  load actual packed spell IDs without Studio positioning overrides.
  This offline mode uses the Workshop loop and cannot schedule Core events.
- For the MSUIClient library comparison, run `study_release.py STUDY TOP_KIT_OVERLAY JOINED --archive`.
  Pack JOINED and layer it above the raw archive in the separate offline Data directory.
  Run the archive probe with the main IDs from cases.json, `-frames 96` and
  `mount001`, `mount013` etc. as batch names. Add `--mounted` to the report command.
  For repeat takes use `retest001` etc. and add `--retest`. Keep one take per ID in each set.
- Run `study_report.py STUDY SCREENSHOTS --second --variants RESOLVED/variants.json --reels scratch/reel`.
  Inspect the generated report/index.html and coverage.csv. Each native
  frame is from the game's own screenshot facility. The local report links
  the original Studio JPEG reels, which must stay available. Keep client
  paths, credentials and generated game assets out of source control.
  The optional `--observations CSV` accepts this run's ledger only with matching export hashes.
  Use `--examples FILE` for local extra evidence keyed by export SHA-256. Each entry has
  `stills` mapping labels to TGA paths and `reels` mapping labels to a three-element array
  containing the take directory, first zero-based frame and count. These extra captures are
  excluded from the automated sample counts.
