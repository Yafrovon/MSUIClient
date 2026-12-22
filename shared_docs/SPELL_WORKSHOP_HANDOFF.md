# Spell Workshop handoff · December 20, 2026

## December 20 · Card Master (fifteen new spells, with sound)

Nico asked for an original class, "Card Master": fifteen spells, five per
invented spec, the obvious ideas of the genre done well, and fidelity past
the current starters. Studio now has 257 starters. The
[spellbook](SPELL_STUDIO_SPELLBOOK.md#card-master) lists them.

- **Where.** Recipes in `Engine/UI/StudioCards.cs`. Art in
  `Creator/Sketch/StudioSketch.Cards.cs`: the card kit (`Card`, `LooseCard`,
  `Dealt`, `Flutter`), the Card and Chip flights, the Deal and Arcana gathers,
  the Hole cards ward and landings 121 to 134. Card art and the chip are
  materials in `StudioSurfaces.cs` (`CardArt`).
- **Conjured cards.** Nico's first look: opaque cards "don't feel conjured".
  The stock is now see-through and the print and gilt rim solid. That needed
  a new blend, `SketchBlend.Glass`: alpha blending that still writes depth, so
  the far side of a card does not paint over the near side.
- **Endings and tint.** Nico's second look: "many of the cards just turn into
  more cards", and cards and chips should keep a "magical tint". Every card is
  now tinted by its spec's light and stands in an additive glow (`CardAura`).
  `Shred` ends a card: outward into burning scraps (`CardShred`) with rays, or
  inward to its heart, with a ring and motes of its light. Loose cards remain
  only where they are the idea itself (the spring, the pour, the house coming
  down), and those burn away too. Chips carry a rim of light and go up in it.
- **Bone limit.** A piece that jitters takes a second bone. The Wheel reached
  164 of 160 and crashed the client in the renderer: `SketchWriter` only
  refused above 255. It now refuses above `M2Animator.MaxBones`, so the build
  reports the failure. Count two bones for each scrap.
- **Sound.** A stage carries one sound, so each card gather, throw and landing
  has one cue timed to its beats. `Creator/Sketch/StudioSounds.cs` mixes them at
  startup from the game's own samples and registers them as sound entries
  910000 and up, served through the archive override. Nothing is on disk.
  A first pass of pure synthesis was rejected: "super arcadey", "nothing from
  Azeroth". Synthesis now only adds weight and air, and every cue shares one
  short room. `StudioSounds.For(plan)` attaches the cue that belongs to the
  card art in a recipe.
- **Checks.** `spell-emitter-lab --studio-sounds <config> <folder>` writes
  every cue as a WAV and fails on a sample it cannot read or a silent or
  clipped cue. `--sound-search <config> WORD...` lists the game's sounds by
  name or file.
- **Checked.** Release and Debug build. Emitter lab exit 0, 257 starters,
  147,584 checks, the same 18 unresolved models. Voice 52,349 checks. The
  workflow probe, shared docs and ImGui policy pass. Sound check: 22 cues, no
  unread samples. Films on NICOMAIN, ignored `scratch/sig5/video`:
  `Card-Master.mp4` (first cut) and `Card-Master-2.mp4` (163 s, glow and new
  endings): every spell at full speed with sound, then a half-speed close-up.
- **Not checked.** The agent cannot hear: the rebuilt cues were measured, not
  auditioned, and Nico had not yet reviewed them. All frames are from one side
  view. No export, server or stock-client test. Slopes, interiors and moving
  targets are unchecked.
- **Open.** A published Card Master spell would point at sound ids the patch
  does not contain. The Completer needs to write the SoundEntries rows and the
  WAVs first. `Glass` is untested on the original client. The Wheel's winning
  card and the Reaper's sweep direction were reasoned, not measured.

## December 20 · Polish pass on the weak starters

Nico asked for the starters that fall short of stock Fireball and Frostbolt
to be lifted, with [Windcut Kunai](SPELL_VISUAL_LANGUAGE.md#windcut-kunai) as
the bar. He had named two faults: clock parts that were flat on the caster and
at the impact, and modelled props that were flat in colour. Names, recipes and
indices are unchanged, so saved spells reopen.

| Starter or part | Was | Now |
|---|---|---|
| `Clock` gather (nine starters) | One flat dial, lost in profile | A leaning bezel with standing hours, two solid hands at two depths, an escape wheel behind and a gimbal ring |
| Clock strike landing (Minute hands, Strike twelve) | Hands and marks drawn on the ground | A bezel at the waist, standing hour studs, solid hands sweeping at chest and knee height |
| Bell form | A straight cylinder | A flared wall, rounded shoulder and thick lip in polished metal |
| Dead weight | Flat pale fill | Forged iron with a lit flank, alternate dark links, a roped wooden stock |
| Ossuary | Flat cream ribs | Heavier ribs in painted bone, one continuous shaft |
| Grindworks | Three dull, flat-lying rings | Brass, blued steel and copper on steeper axes with larger teeth |
| Murder of crows | Flat chevrons sliding sideways | Whole birds on two opposed rings: body, head, beak, eye, tail, four beating wing feathers |
| Three fates | Two of three cards edge-on | All three ride one slow wheel |
| Crescendo | Thin staves, dark heads | Heavier staves, lit heads on white stems |
| Last grain | Pale frame, flat dial | Polished brass, amber sand, twelve standing hours that light in turn |
| Tomahawk | A small pale wedge | A larger forged head, bound haft, glint on the edge |
| Grenadier | A dim red shell | A forged bomb with a brass collar, a rolling fireball with tongues, a heavier cap |
| Fairy ring, Benediction | Flat caps and candles | A lit and a shaded side, warts on the caps |

- **Materials.** `Forged` and `Bone` are new painted surfaces in
  `StudioSurfaces.cs`. `Stud` is a dot mask and was never opaque: the bola,
  net and javelin weights now use `Forged` too.
- **Where.** `StudioSketch.Wonders.cs`, `.Shots.cs`, `.Reactions.cs` (case
  115), `.Volleys.cs` (`ClockGather`), `.Forms.cs` (Bell), `.Tomes.cs`.
- **How it was tuned.** One offline Studio window per build, driven by
  `tools/spell-studio-reel/live.py`. This machine has no PowerShell 7, so
  `scratch/reel/live-launch.ps1` stands in for `run.ps1 -mode edit` and
  `scratch/reel/shots.py` tiles a few frames into one sheet. Both are scratch.
- **Checked.** Release and Debug build. Emitter lab exit 0, 242 starters,
  141,743 checks, the same 18 unresolved models. Voice 45,728 checks. The
  workflow probe, shared docs and ImGui policy pass. Frames were read from the side for every row
  above, and from behind for the clock gather.
- **Not checked.** No film with sound, no full-speed review by Nico, no
  export, server or stock-client test. Slopes, interiors and moving targets
  are unchecked. The crows, cards and clock were judged from one or two
  camera angles each. The bola, net and javelin weights and the Grenadier's
  softer cap glow changed after their last look.
- **Left alone.** Landings 52 to 91 still run `Finish` twice, so Burst width,
  Fade time and Intensity over-respond there. The Ranged recipes were tuned
  on that behaviour, so fixing it needs their values squared first. The
  `Seal` wheel still has a flat face. Quiet vow is deliberately quiet.

## December 19 · Workshop art review

The art pass revisits 100 of the 242 starters. Reopen the named starter
to see its current recipe. The [spellbook](SPELL_STUDIO_SPELLBOOK.md)
lists examples to compare, including the three ward styles and the new
impact choices. Existing saved recipes can still use the earlier settings.
Shared components such as Lotus also change wherever a recipe uses them.

On Nico's laptop, open `scratch/art/index.html` for the paired Studio
recordings. Keep the referenced `scratch/reel` folders alongside the review.
The earlier `5875-study.csv` and packed casts describe the previous art.
When the cross-client study resumes, regenerate the affected plans and
compare fresh recordings before attributing a difference to either client.

## December 19 · Original client test on local WSL

The WSL realm on Nico's laptop is **Barrens Local**. It has a separate
spell store from the VPN realm. Verify the configured WSL address on the
machine before any new work. The December 19 run used 169.254.124.26.
The local Completer published **Windcut Kunai 40024** (visual 10002) and
**Rapid Fire Cannon 40025** (visual 10003). Both names resolved in the
running WSL Core after the template reload. Reuse those entries on that
realm when updating these designs. Never assume IDs match across realms.

The isolated original build 5875 lives in `scratch/studio-og/WoW` on this
machine. The ten-round channel uses **Rapid Fire Cannon Round 40026** and
patch-3 SHA-1 `592deeffa4c129e68456d2d16ca94a1129f09737`. Retire the earlier
`f7d3b35e` build. It could crash on Kunai charge. See the
[1.12 validity study](SPELL_112_VALIDITY.md) for what each run proves and
the test-only overlays. Both original release kits borrowed BackStab_Cast_Base with different
tints at one stock path. The corrected entries in `scratch/studio-og`
include the donor M2s with separate texture references to
`Spells\Custom\WKRelease.blp` and `Spells\Custom\RCRelease.blp`.
Keep this isolation on re-export. Check the actual rebuilt archive before
launching. The unmodified client install and the VPN realm were left alone.

## December 19 · Live conversation in Spell Studio

For ongoing work, use the [live editing instructions](agent-spell-building-guide.md#live-edits-during-a-conversation).
The latest Rapid Fire Cannon window uses tag `marksman`. Revision 4 is now
the starter default. Its live draft includes relative moves already folded
into the new tracer geometry. Use the same window
for feedback, capture a few frames when needed and keep the final reel for
review. The local export includes the Sketch artwork. The ten launches and
individual impact placements are driven by Studio playback. Vanilla parity
for the volley remains open.

## December 19 · Windcut Kunai, visual study 002

Open Arsenal → Ranged → Windcut Kunai. See [visual language](SPELL_VISUAL_LANGUAGE.md#windcut-kunai)
for the seven takes and what the player meant by splitting the air. The player found
revision 4 much closer and liked revision 7, including the precast and
impact left to the artist. Use the [whole-spell review standard](SPELL_VISUAL_LANGUAGE.md#high-fidelity-is-the-default)
on the first pass of future spells, even when the brief is open-ended.
The [starter](../MSUIClient/Engine/UI/StudioArsenal.cs) uses a one-second Hone gather,
the Kunai form and the Shear impact. Studio releases on the hand swing after 0.25 s
and supplies a 20-yard practice target unless the artist has selected a creature.
Both are preview choices. The rule remains the original unit bolt.

The knife and its two moving air surfaces are ordinary Sketch meshes. The faint
trace behind the ring uses a SoftWide ribbon with the Air wake option.
Its special age shading is an MSUIClient effect. Keep trail lifetime separate
from the shield dimensions. The emitter lab checks save/reopen, the leading
position, layer speeds, trail toggle and expiry. The lab now checks the existing
Radial spark as generated art because it has no donor record to transplant.

Hone uses the right-hand slot for this throw. Studio keeps the knife aligned
with the target through the cast gesture and stows the actor's equipped props
on a preview copy. Shear contracts the pressure skin into the cut. AirCurl
is a folded surface on a cylinder shared by the intake and the escaping air.
Studio aligns Shear with the horizontal line from caster to target. Other
landings retain the target's facing.

Debug and Release built. The offline archive lab passed 78,962 checks with the
same 18 unresolved archive models. Voice passed 38,670 checks. The workflow
reopened 241 starters. Both wire checks passed. The local review film is
`scratch/reel/video/Windcut-Kunai-07.mp4`. At 24 fps inspect frames 27–33 of the
profile take for release, 60–66 for compression and 69–78 for the fading folds.
Reviewed four camera setups. No server, publishing or stock-client test.

## Resume here · December 19 · Building from a visual brief

Start with the [short route in the guide](agent-spell-building-guide.md#short-route-for-a-coding-model-with-vision).
Design each stage in scope before polishing the most detailed part of the brief.
Review the weakest stage before presenting the spell.
Run `--studio-reference "Ossuary"` in the emitter lab to see a recipe,
piece counts and the current next landing index. Use PowerShell 7.4+
and a new tag for each capture. With `-wait`, the runner checks the probe
result and writes the take list to `reel.json` for sheets and movies.
Keep these artifacts under ignored `scratch/reel`.

## December 19 · Arsenal (forty spells)

Nico asked for forty new spells that are not recolours: some signature
grade, many on physical attacks (melee, and thrown, bow and gun shots)
and some plain casts. He called the Stormfront thunderhead "gorgeous",
so eight casts are weather. Studio now has 240 starters. The
[spellbook](SPELL_STUDIO_SPELLBOOK.md) lists all forty under **Arsenal**.

- **Where.** `Engine/UI/StudioArsenal.cs` holds the recipes (Melee 12,
  Ranged 10, Casts 18). Art is in `StudioSketch.Arms.cs` (swings and
  melee landings 52-63), `StudioSketch.Shots.cs` (nine missile forms,
  landings 64-73) and `StudioSketch.Wonders.cs` (landings 74-91).
- **Melee.** New plan field `Attack` (`StudioAttack`). Slash, Heavy and
  Special on a strike make it melee: Studio keeps a sparring target at
  1.94 yd, the cast plays the attack animation (17, 18 or 57) and the
  hit lands 0.4 s later. `MeleeSwing` draws the cut on the caster in the
  cast stage. `Cut` is the shared arc helper.
- **Weapon glow and trail.** Nico's first look: the effects sat beside
  the sword, with nothing on the weapon. A melee attack now lights the
  equipped main hand with the infusion shell and
  `AttachedItemRenderer.InfusionTrail` draws sixteen fading afterimages
  of the blade over the last 0.2 s. Studio preview only.
- **Ranged.** Bow, Gun and Throw set the cast animation (46, 49, 107) on
  a shaped flight. The character holds no bow or gun model.
- **Weather helpers.** `CloudBank`, `Fall`, `Puffs`, `Scatter`, `Stain`.
  Additive clouds blow out fast: keep the tint near (.3, .35, .45).
- **Blood tithe.** Nico found the serpent disjointed from the orb and
  drain. It is now a strike: blood spirals out of the target into an orb
  just overhead, veins join the two and the drain runs with its coil.
- **Guide and tools.** [agent-spell-building-guide.md](agent-spell-building-guide.md)
  explains how to build each kind of spell. The capture runner, contact
  sheets and film cutter are now tracked in `tools/spell-studio-reel`
  (they need ffmpeg: `MSUI_FFMPEG`, PATH or `pip install imageio-ffmpeg`).
- **Checked.** Release and Debug build. Emitter lab exit 0, 240
  starters, 80,317 checks, the same 18 unresolved models. Voice check
  37,592 checks. Workflow probe, shared docs and ImGui policy pass.
  Films on NICOMAIN, ignored `scratch/sig5/arsenal`: Arsenal-melee (87 s),
  Arsenal-ranged (93 s), Arsenal-casts (225 s).
- **Not done.** No export, publication, server or stock-client test.
  Melee range and the attack animation are preview behaviour; the
  exported rule is still the plain strike. Landings assume the target
  faces along the line to the caster. Slopes, interiors and large or
  moving targets are unchecked.

## December 19 · Tome pass

Nico asked for the mid FE8 tomes to be lifted. Nine got a modelled
subject. Names, sequences and the FE8 pairing are unchanged, so saved
spells reopen. Code is in `StudioSketch.Tomes.cs`.

| Tome | Now | New part |
|---|---|---|
| Daybreak | Shards of light fall, ring and break | landing 45 Lance |
| Gleam | A spinning star sheds glints | landing 46 Star |
| Benediction | Seven candles send their light inward | landing 50 Votive, Palms gather |
| Kindle | A fire of crossed logs | landing 47 Bonfire |
| Gale feather | A solid white plume, larger funnel | form Plume |
| Stormfront | A thunderhead strikes down | landing 51 Thunderhead |
| Undertow | Bubbles boil out of a whirl | landing 48 Mire |
| Black crescent | A horned moon of dark glass | form Moon |
| Blood tithe | Drops feed an orb over the target | landing 49 Tithe, beam coil |

- **Stray trail lines.** The Seal form's ribbon sat on a tooth of its
  turning carrier. It now leaves the rim. This fixes Vesper choir,
  Gleam, Sun sling and Oathwheel.
- **Wyrm trail.** The ribbon leaves a still tail point. On Corkscrew the
  donor ribbon still draws in straight pieces, so Blood tithe uses the
  lowest Wake (.4).
- **Shared strike.** `SkyStrike` draws the cloud and bolts for both
  Stormhenge and Stormfront.
- **Left alone.** High noon, Ivaldi, Kiln heart, Fimbulvetr, Excalibur,
  Totality, Fenrir, Gleipnir and Naglfar already read well. Thunderclap
  is still three arcs and a crackle. It is the plainest tome left.
- **Checked.** Release and Debug build. Emitter lab exit 0, 200 starters,
  78,752 checks, the same 18 unresolved models. Workflow probe, shared
  docs and ImGui policy pass. Film: `scratch/sig5/video/Ten-tomes.mp4`
  (local, git-ignored).
- **Not checked.** Slopes, interiors, large or moving targets, a server
  or a stock client. Nothing is exported or published.

## December 19 · Eleven more sculpted signatures

Nico accepted the first five and asked for the eleven I proposed. Studio
now has 200 starters. Each old signature stays as the alternate for its
tree. The [spellbook](SPELL_STUDIO_SPELLBOOK.md) lists all sixteen.

| New | Tree | Replaces |
|---|---|---|
| Hooded asp | Rogue · Assassination | Glass venom |
| Pounce | Druid · Feral Combat | Briar claw |
| Jawtrap | Hunter · Survival | Briar trap |
| Great eagle | Hunter · Beast Mastery | Wind caller |
| Widow | Warlock · Affliction | Silk hunger |
| Kraken | Priest · Shadow | Ink tide |
| Signet | Paladin · Protection | Oathwheel |
| Grimoire | Mage · Arcane | Mirror script |
| Hellgrasp | Warlock · Destruction | Hell fissure |
| Evensong | Priest · Discipline | Quiet vow |
| Stormhenge | Shaman · Elemental | Cloud serpent |

Code: `StudioSketch.Creatures.cs` and `StudioSketch.Relics.cs`. Appended
choices: shapes Panther, Eagle and Glyph, gather Grimoire, landings Cobra,
Maul, Snare, Widow, Kraken, Signet, Clench, Censer and Henge, materials
Folio, Pawprint and Web. `Sculpt.Hinge` gives a joint about any axis from
three nested carriers, and `Pose` aims a flat piece along two directions.
The cobra's lunge, the trap's jaws, the tentacles, the hand's knuckles,
the book's covers and the censer's swing all use it. A stage holds one
Sketch, so a gather's release half is skipped when a shaped projectile
owns the cast stage. The Grimoire's book therefore ends with the cast.

Evidence on NICOMAIN, ignored `scratch/sig5/video`:
`Eleven-signatures.mp4` (130 s, 720p, eleven chapters, normal speed with
the game's sounds, then a half-speed close-up) and one clip per spell.
The first five are in `scratch/sig5/video5`. Debug and Release build with
no errors. The workflow probe reopened all 200 starters. The emitter lab
passed with the same 18 unresolved paths. Shared-docs and ImGui policy
checks pass.

Nico watched the eleven and likes them all. He asked for the spell's own
colours to spiral around the channel beam on Widow and Kraken while the
beam keeps its colour. `StudioPlan.Coil` turns it on, the Sequence page
has the tick box, and `SpellChainBeamRenderer.DrawCoil` draws it. His
first look rejected two wide bright strands that overrode the beam. It is
now one strand in the palette's main colour, wound close to the beam and
no wider or brighter than it. Beams are additive, so the strand carries
its side offset and depth per vertex and the shader drops it where it
crosses behind the beam's core. Motes slide from the strand into the
beam. It is a Studio preview effect:
the follow-up is the stock Drain Life or Mind Flay, whose visual the
Studio spell does not own, so a live cast would need a rule of its own.

Not done: No export, publication, stock
client or server test. Sounds are the donor spells' own. The Great eagle
borrows the existing Plumes landing. Pieces that sit to one side of the
target (the cobra, the paws, the press) follow the target's facing, not
the caster's line. Slopes, interiors, large and moving targets are
unchecked. Hellgrasp and Kraken use over 110 of the 128 pieces a Sketch
allows, so add to them with care.

## December 18 · Sculpted signatures

Nico asked for five new spells at the fidelity of the bow, gun, sword and
hammers, none of them a floating weapon, in place of the five weakest
signatures and without removing any. Studio now has 189 starters. The
replaced trees were chosen from their recipes and a baseline reel:
Crosscut, Red wake, Iron keep, Second spring and Tide pool had no shaped
flight or conjuration, and four of them shared two landings. They stay as
alternates beside **Snake
eyes**, **Bloodhorn**, **Bastion**, **Heartwood** and **Wellspring**. The
[spellbook](SPELL_STUDIO_SPELLBOOK.md) describes each one.

Code: `StudioSketch.SetPieces.cs` holds all five builders and a small
sculpting kit. New choices were appended: shapes Dice and Aurochs, gather
Totem, landings Jackpot, Gore, Rampart, Bower and Geyser, path Gallop
(level, on the terrain) and six materials (Stud, Ivory, Mint, Masonry,
Bark, Carving). `BuildStudio` adds the totem's release to the cast stage
so the pole the gather raised stays, answers and sinks. A ribbon on a
piece that rides a carrier draws stray lines, so riders use painted
streaks. `SPELL_CREATOR_IDE.md` §6 covers the reel options.

Evidence on NICOMAIN, ignored `scratch/sig5`: `video/Five-signatures.mp4`
(64 s, 720p, five chapters, each a normal-speed pass with the game's own
sounds and a half-speed close-up) plus one clip per spell. Debug and
Release built with 31 warnings and no errors. The workflow probe reopened
all 189 starters. The emitter lab passed 78,164 checks after the
December 19 changes (78,165 before) with the same 18 unresolved paths.
Shared-docs and ImGui policy checks pass.

**December 19 review.** Nico accepted all five from the video and asked for
three changes, now made. Bastion's portcullis drew over the near tower:
blended pieces never write depth, so the last piece added won. Modelled
parts now use the new **Solid** blend (alpha key, depth writing) and the
mesh renderer draws a Sketch's solid parts with the opaque geometry while
they are fully shown. Stock models keep their pass. Bastion's charge trail
is blue: a dash now recolours its ribbon image as well as its hue. The
totem read as an electrical transformer. It is the same size in timber:
cedar and pine logs on a stump, rope bindings, carved wing boards (new
Plank material) and only a low swirl of water at the foot.

He also asked which of the other 23 deserve the same treatment. Proposed
from a capture of all 23, not yet built: first Glass venom, Briar claw,
Briar trap, Wind caller, Silk hunger and Ink tide, which put almost
nothing on screen. Then Oathwheel, Mirror script, Hell fissure, Quiet vow
and Cloud serpent. First light and Ashwing can stay. The ten references
stand. Wait for his pick before building.

Not done: no export, publication, stock client or server test. The
sounds are the donor spells' own. The dice,
keep and tree have no stone, coin or wood layer of their own. The two
horns stand either side of the target's facing, so side on they read as
one. Impacts on slopes, interiors, large targets and moving targets are
unchecked. Keep the vanilla warning at the bottom in force.

## December 18 · Body and motion

Studio now has 184 starters. Try **By class → Warrior → Iron resolve**
for the body shell on a moving character, **Mage → Rime spindle** for a
spiral into a stock missile and **Warlock → Hollow breath** for the
transition to a channel. Iron resolve uses the existing ward rules.

For visual review, compare **Winter orrery** with **Volleys → Abyssal
glass → Event horizon**. Check the silhouette, dark areas, independent
movement and the handoff from cast to flight. Revisit the remaining
repeated shapes in small groups. Keep the older signatures intact.
Ground-hit and equipped-body checks in live combat are still pending.

## December 18 · Volleys

**Starters → Featured → Volleys** adds 84 recipes to the 97 already in
Studio. The [spellbook](SPELL_STUDIO_SPELLBOOK.md) lists all twelve groups.
Try Sixfold dawn, Sun bearer, Crucible and Festival night. Smaller ground
circles trade coverage for higher base damage. Use Sequence to pick a spot
or to swap between unit and ground delivery. No live publication this round.
Next, verify casts against a moving enemy stepping into and out of a circle
on the server, then tune the damage and timing. Leave existing spells alone.

## Charged rays · December 18

**Spell Studio → Starters → Featured → Charged rays** brings the total to 97.
Watch Cinder zenith, Winterglass and Night seam in Slow. Each spends most of
the cast moving energy to the point that will fire the beam. Cinder zenith
draws on the owner's Kiln reference. The others use folding crystals and a
closing rift. See the [spellbook](SPELL_STUDIO_SPELLBOOK.md) for controls.
These use the existing timed single-target strike. Live publication and
stock-client playback remain unverified. No FPS project changes are needed.

## Resume here · December 15

**Spell Studio → Voice** opens the [typed dictation rehearsal](VOICE_CREATOR.md).
Try Growing sword, Preview, Change the swing, Preview and Undo.
Run `dotnet run --project tools/spell-emitter-lab -- --voice-check` for offline
coverage and `MSUI_STUDIO_PROBE=voice` for the Creator stage check.
Live speech, the model adapter and the World Builder connection are pending.

Start with **Starters → Tomes** for six Light, seven Anima and seven Dark
themes. **Basics** adds Live wire, Ice needle, Hot coal, Mending rain and
Infuse. The 28 signature options are intact. See the [spellbook](SPELL_STUDIO_SPELLBOOK.md)
for the reference list and controls. Each Tome card identifies its FE8
inspiration. `StudioBooks.Inspirations` feeds the picker and the optional
`fe8` vocabulary field. Keep the saved starter names stable.

For the revised review use `Tomes-FE8.mp4` (Light at 0s, Anima at 24s,
Dark at 52s) and `Mending-Rain.mp4` (normal speed and a half-speed detail)
in `scratch/studio-1215`. The earlier two reels predate the impact changes.
Open `Tome-Review.html` beside both new videos to jump to a spell by
Workshop name or FE8 name and optionally repeat its four-second clip.
Vesper choir, Ivaldi, Fimbulvetr, Excalibur, Fenrir, Gleipnir and Naglfar
have stronger finishes. **Finish → Extra layer on impact** adds Upwell,
Glacier, Tempest and Fangs. The Mending rain starter uses Upwell with the
Glacier colour. Spell rules are unchanged by these revisions.

Storm stitch now represents a wisp.
Live wire, Thunderclap and Stormfront connect immediately with two, three
and four strands. Reuse Crackle, Sanctum, Cyclone, Bindings, Eclipse and
Rift from Finish. Session defaults for Strands and Infusion are both zero.

Infuse previews a 20-second self charge and a single melee hit. Test **Wait
for my strike** in Sequence. The shader expands the actual equipped main-hand
mesh with three pulsing layers. MSUI draws it in hand while the state marker
is present. Offline outfits can omit the equipment slot, so keep the
inventory-type fallback. Auto picks a colour by display ID. The default
bonus is +40 before resistance. The practice swing uses a timed impact,
while the gameplay hook waits for bonus damage. No gameplay publication
or live acceptance this round. Verify moving casts, server validation of
the generated rules, misses, resisted procs, weapon swaps, multi-target
abilities and expiry in a separately authorized test.

Local evidence in ignored `scratch/studio-1215` includes the labelled
`Infuse-and-Lightning.mp4` and `Tomes.mp4` reviews. Debug and Release built
with zero errors. The Creator probe reopened 94
starters, checked visual lanes and tested manual spend and simulated
expiry. The emitter lab passed 59,995 checks. The 18 unresolved archive
paths and five stock area losses (2,172/2,177) remain. No server changes.
Preserve the vanilla warning below.

## Earlier variety pass · December 15

Started from cleaned main `35985531`, including the travel PC changes. No transfer
patch needed. Nico asked for variety across the whole cast, restrained options
alongside spectacle, a visual signature per vanilla spec and useful names for future
local voice control. The repeated orbiting half moons prompted the change. Keep
the ten original examples. See the [spellbook](SPELL_STUDIO_SPELLBOOK.md) for the
27 primary signatures plus Moonstring and the new controls.

The local working tree now has 69 starters. The six flight starters use different
generated shapes. `StudioSketch.Forms.cs` builds the new held gathers, routed
models and landings. Missing Form and Gather fields mean Orb and None. See
`SPELL_CREATOR_IDE.md` §6 for preview modes and the optional `LAB_STUDIO_WORDS`
export. Run that separately from `LAB_ROUNDTRIP=1`, which exits early. Voice
inference and speech capture are future work.

Offline evidence on NICOMAIN in ignored `scratch/studio-1215`: Flights.mp4
(504 frames) and Signatures.mp4 (720 frames, six examples) at 30 Hz. Use the
final reels only. Earlier capture mode accidentally switched to Stormcarver
at frame 60 of the first long take. The swing comparison now runs only in
`swing-reel`. Both final builds had 31 warnings and zero errors. The Creator
workflow reopened 69 starters and passed undo, manual handoff, ground and
swing checks. Emitter lab passed 59,091 checks with 18 unresolved paths.
Independent round trip preserved 2,172/2,177 visuals. The same five area model
losses remain. No publishing, gameplay changes or server work.

Next, review the reels with Nico and audition the rest with `watch-specs`.
Check wing motion edge-on, short casts, camera framing, impacts on uneven ground,
interiors and moving targets before judging visual acceptance. Keep the vanilla
warning at the bottom of this document in force.

## December 14 checkpoint · historical

Nico paused for a PC swap after the first six projectile styles. The new Release client played all six in offline Creator. The next job is to **review the six flights in motion with Nico**, check framing and trails, then refine the controls from that evidence. No gameplay or balance changes were requested. Do not restart services or publish anything for this review.

**Git warning.** GitHub main was rewritten to remove captures. At handoff its cleaned tip was `7836cd39`. The travel PC still had old main `eaba816` plus Nico's text-only `c421422` and a subsequent test fix and documentation. Carry only the file changes onto cleaned main. Never merge or force-push the old history. Check whether the new files already exist before applying a transfer patch. Keep captures, local installs, exports, credentials and generated previews out of Git. Nico owns commits and pushes.

## The brief and decisions

Build an in-world 3D spell studio in MSUIClient Creator Mode. An ordinary player should make an original, polished spell in 5–15 minutes through visual choices. Basic offers a deliberately limited set of combinations that actually work. Fine tune holds intensity, glow, density, shape, trails, timing and other artistic properties. Advanced Workshop retains individual models, emitters, tracks, bones, materials and gameplay rules. Save a guided copy before manual edits, which detach the recipe. Undo can recover it.

Nico wants visual ambition and editor accessibility to advance together. Explore original procedural forms beyond stock remixes. Use existing art and proven recipes to supply good defaults. Think in connected moments from gathering, construction and release through travel, contact, secondary motion and dissipation. A visual path, ground crack or split does not add damage, targeting, collision or extra hits. Verify actual mechanics on Core separately. Longer term, expose reusable materials, constructions, formations, staged actions and visually selectable origins. These are future directions.

Vanilla is the minimum visual standard. Aim for modern RPG weight, texture, silhouette, layered light, depth and purposeful secondary motion. Avoid blown highlights, flat geometry, arbitrary particle density and scale as a substitute for impact. Preserve the ten approved references. Stormcarver grows during its swing with a fixed grip. Dawnbreaker and Worldsplitter share the swing. Starforge and Moonstring track the target above and behind the caster, release from the tip and fly straight. The bowstring and shot must agree. Winter Orrery, Eye of Ruin, Wildheart, Ascension and Midnight Fan demonstrate moving structures. Stormwing was the earlier lightning-core and edge-first crescent idea. Nico liked the current signatures and specifically requested sharp zigzags and near-vertical launches with shaped acceleration.

## What shipped in the working tree

Open **Creator → Spells → Spell → Spell Studio → Starters → Featured → New flights**. The previous 45 starters remain, now 51. Under **Sequence** choose flight path and timing independently. For a borrowed missile switch **Art → Flight → Orb** to use these controls. Generated orbs also work with travelling ground casts. The projected hunter shots and anchored swings retain their own motion.

| Starter | Path | What to inspect |
|---|---|---|
| Storm stitch | Zigzag | Four distinct changes of direction with a readable wake |
| Skyfall | Skyfall | Almost vertical rise, crest and accelerating plunge |
| Sun sling | Slingshot | Orbit around the caster and transition into forward travel |
| Night stalker | Predator | Flank, hesitate, strike |
| Triune frost | Converge | Three separate twisting visuals and trails, one impact |
| Skipping spark | Ricochet | Two visual terrain contacts before the hit |

Timing offers Auto, Steady, Speed up, Slow down, Bell curve and Pounce. Auto selects Speed up for Skyfall, Pounce for Predator, Bell curve for Converge and Steady otherwise. Bell curve shapes velocity. Fine tune exposes path width, height or radius at 40–160% and timing effect at 0–100% when applicable. Travel still sets the deadline. Ricochet samples nearby terrain with a fallback, not collision geometry. Inspect slopes, interiors, moving targets, short/long shots and camera angles before declaring visual acceptance.

Code map: `SpellStudioLaw` owns recipes and validation. `GameLoop.Creator.StudioUi` and `GameLoop.Creator.Studio` own choices and composition. `StudioSketch.Orb`, `SketchModel`, `SketchJson` and `SketchWriter` carry tuning through cloning, save and the internal cast M2 name. `SpellMissileLaw` computes progress and tangent. `SpellEffectSource` shares one gameplay instance across mesh, emitter and ribbon branches. `GameLoop.Net` supplies terrain height. Enum values were appended for existing saves. MSUI understands the extension. Stock 1.12.1 uses ordinary missile travel.

## Reproduce and verify

Use local MPQs and an isolated Creator settings file, working directory and dump location. Disable auto-connect, set `MSUI_SETTINGS_PATH`, `MSUI_WORLDPACK_SYNC=off` and `MSUI_SPELLPATCH_SYNC=off`. Use `LaunchMode=Creator`. Confirm paths on the new machine. See `GameLoop.SpellStudioProbe.cs` and `SPELL_CREATOR_IDE.md` §6.

1. **Watch first without pictures.** Set `MSUI_WB_BACKGROUND=0` and `MSUI_STUDIO_PROBE=watch-flights` for six seconds per new starter, or `watch` for all ten signatures. Recording in the viewing run caused severe lag. Nico is fine with two QA clients when faster.
2. Record separately with `MSUI_WB_BACKGROUND=1` and `MSUI_STUDIO_PROBE=flights` (6 × 84 frames at 30 Hz) or `signatures` (10 × 60). Verify actual PNG counts. A minimized window can yield JSON alone despite PASS. Inspect full motion, launch, impact and fade before presenting results. The six-flight recording and multi-angle review remain pending.
3. `MSUI_STUDIO_PROBE=1` exercises guided save/reopen, undo, handoff, ground and swing checks. `proof` samples the signatures. `export` plus `MSUI_STUDIO_STARTER` creates a local entry only. Never confuse a preview with live proof.
4. Build the client in Debug and Release. Run `dotnet run --project tools/spell-emitter-lab -- MSUIClient/client-config.json` from the repository root. The sibling MangosSuperUI checkout enables the independent reader. Use `LAB_ROUNDTRIP=1` for the separate visual export census, then unset it.

**Evidence on the travel PC.** Debug and Release built with 31 warnings each and no errors. Both watch runs and the 51-starter workflow passed. All 600 original signature frames were verified and the 20-second reel remained local under ignored `scratch/studio-1214`. Stormcarver briefly clips the top of the frame. The expanded emitter lab passed 56,847 checks after a test variable rename, including pacing, M2 persistence, sloped bounces and one-hit convergence. It found 18 unresolved model paths. Earlier local baseline was 41,855 versus 43,588 reported on the other PC, cause unconfirmed. The independent round trip preserved 2,160 of 2,165 stock visuals. IDs 1, 37, 89, 115 and 188 lost an area model.

## Server and vanilla cautions

Nico authorized one deployment only. SuperUI `481cdfd` and VMaNGOS development `07732dbf3` were built, restarted and verified on the main development realm. The prior w35garrhound candidate and logs were retained under `~/deploy-stage/studio-1214-481cdfd`. The 40 raid bots were left disconnected. Leave the roster, BWL Lab and unrelated services alone. No new flight was published or tested live. Follow the current AGENTS rules.

**Do not cast 40039 on a fresh vanilla install with the old published patch.** The previous Starforge export crashed build 5875 with error #132. Corrected isolated patch-4 and patch-5 overlays were proven on the previous machine. Regenerate or verify the exact overrides first. Moonstring was a local visual swap on 40039, not a verified separate publication. Vanilla uses a baked 14-yard approximation. Preserve MSUI live aiming. See `SPELL_SKETCH.md` §13 and the end of `SPELL_CREATOR_PLAN.md` for the writer changes, limitations and evidence. Also read `SPELL_IDE_MAP.md` and `SPELL_STUDIO_SPELLBOOK.md` before the next design pass.
