# Agent spell-building guide

How to build new Spell Studio spells in code: what a spell is made of, the
sculpting kit, a recipe for each kind of spell, worked examples from the
castle to the impaling bolt, the mistakes already made and how to check
your work. Written for an agent that has this page and the existing code.

Read [SPELL_WORKSHOP_HANDOFF.md](SPELL_WORKSHOP_HANDOFF.md) for current
state and [SPELL_STUDIO_SPELLBOOK.md](SPELL_STUDIO_SPELLBOOK.md) for what
already exists, so you don't build a second thunderhead.

## Build for both clients

Read [the 1.12 validity study](SPELL_112_VALIDITY.md) before choosing a delivery
mechanism. Write down what the player must see at charge, release, travel,
contact and cleanup. For each beat, identify the part that survives in the
M2, the kit slot and event that play it, and any behavior supplied by Studio
or Core. Treat Studio's 1.12 label as the first check. Several checks may apply.

Keep the approved recipe and camera as a reference. Test changes with the
normal MSUIClient playback of the packed assets as well as a fresh Studio
replay and a real 5875 capture. A tilted knife cannot pass on the strength
of a working damage event. When a compromise costs either client a defining
feature, retain the original, version the alternative and record the precise
difference. Do not silently flatten paths or remove branches across the library.

If a projectile seems absent, resolve the inherited launch kit first. Try release
animation 53 as a control with the same model, speed and target. For a ray, check
the connection separately from its endpoints. Record a clean scene, then repeat
at combat cadence to see what the previous cast obscures.

## Short route for a coding model with vision

**Aim for signature quality in every requested spell.** An open brief gives
you responsibility for the artistic choices. Read the [first-pass and review
standard](SPELL_VISUAL_LANGUAGE.md#high-fidelity-is-the-default) before
choosing a reference. A player can leave an entire stage to your imagination
and still expect it to be as carefully designed as the stage they described.

Use [Windcut Kunai revision 7](SPELL_VISUAL_LANGUAGE.md#windcut-kunai)
as the player's reference for coherence. Watch the whole cast at playing
speed. Before adding another effect, name what it helps the eye follow or
what it makes the viewer feel. A complete spell can be visually quiet.

Work on one spell at a time. Keep this section, the matching recipe and
one builder in context. Read section 1 first. Use section 7 for the
kind of effect you need and section 12 for setup and final checks.

**Find a working example.** From the repository root, run these commands
with the .NET 8 SDK. This lookup needs no game data or model service.

```powershell
dotnet build tools/spell-emitter-lab
dotnet run --no-build --project tools/spell-emitter-lab -- --studio-reference "bone"
dotnet run --no-build --project tools/spell-emitter-lab -- --studio-reference "Ossuary"
```

A phrase returns up to three examples. A matching name returns just one.
An empty list exits 1. Try a shorter noun from the spellbook. Use
`recipe` for the actual constructor fields, `pieces` for the cost of
each generated Sketch and `nextBurst` for the next free landing index.
Rebuild the lab after editing. A lookup with `--no-build` reads the
previous build. Check the new name with an exact lookup before filming.

**Trace a real example.** Ossuary is in `StudioArsenal.cs`, Casts.
Its 1.5 s Shroud is 49 pieces. Its 108-piece landing is a separate
budget. Follow `Burst:85` through `SetPieceLanding` to `case 85` in
`StudioSketch.Wonders.cs`. Six paired ribs rotate about their feet and
close over the spot. In a side view, look for the first pair lifting
near frame 42, the last pair closing near 60 and a clear floor by 110.
Allow a few frames for the donor. If the ribs only blink into place,
check the hinge pivots and start times before adding any more light.

**Make the next spell.** Plan one visible action per stage in scope and
choose a feature the eye can follow between them. Decide what would make
each action specific to this spell. Choose the closest delivery. Keep its
donors and build one stage at a time. Compare the silhouette, timing and
direction of travel with the example. Changing only the tint leaves all
three unchanged. Use an opaque body, a restrained highlight and moving
accents at different depths. Reserve simultaneous motion for deliberate
beats such as a volley converging. A simple projectile can follow a
complex gather. Review the simplest stage on its own before showing the
whole spell. For a limited edit, leave the other stages intact.

**Inspect two views.** After the Release build and FFmpeg setup in
section 12, replace the name below. Each run uses a fresh tag. This
captures the same spell twice and produces two small contact sheets.

```powershell
$spell = 'Ossuary'
$tag = 'study-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
.\tools\spell-studio-reel\run.ps1 -tag $tag -takes "$spell|$spell" -frames 120 -cam "0.3,0.23,10|1.6,0.18,12" -wait
.\tools\spell-studio-reel\sheet.ps1 -tag $tag -width 320
```

Open the two printed JPG paths with the vision tool. Read across each
row, then down. For each view, report the frame where the subject first
reads, the frame of contact and the frame where it clears. Check for
clipping, a flat edge-on view, washed-out highlights and a jump between
stages. If a beat is missing, sample around it with `-from` and `-step 2`.
Change one cause, capture again and compare the same frames. A successful
probe verifies playback. Only claim visual review after opening the images.

## 1. Ground rules

- **Visuals only.** A Studio starter rides an ordinary rule: one hit, one
  heal, a ward or a named channel. You are drawing, not designing combat.
- **Never commit, push or branch.** The owner does git.
- **Build Debug and Release** after any code change.
- **Nothing is published.** Do not export, restart a server or cast these
  on a stock client. The vanilla warning in the handoff stays in force.
- **Append, never reorder.** Enums and name tables are saved in spells.
  Add new forms, gathers and landings at the end.
- **Starter names are unique** across every shelf, and saved spells use
  them. Don't rename an existing one.
- **Prove it with frames.** A build that compiles proves nothing about how
  a spell looks. Capture it, look at it, fix it (section 12).

## 2. Where everything lives

| File | What it holds |
|---|---|
| `MSUIClient/Engine/UI/SpellStudioLaw.cs` | `StudioPlan` (the recipe), `StudioForm`, `StudioGather`, `StudioAttack`, name and hint tables, `Supported`, palettes, the class and signature shelves |
| `MSUIClient/Engine/UI/StudioBooks.cs` | The twenty tomes and Basics |
| `MSUIClient/Engine/UI/StudioArsenal.cs` | Arsenal: Melee, Ranged, Casts. The simplest shelf to copy |
| `MSUIClient/Engine/UI/StudioCards.cs` | Card Master: a whole invented class on one shelf |
| `…/StudioSketch.Cards.cs` | The card kit, two flights, two gathers, a ward and fourteen landings |
| `…/StudioSounds.cs` | One cue per stage, mixed from the game's samples at startup |
| `MSUIClient/Engine/UI/StudioVolleys.cs` | Volleys |
| `MSUIClient/Creator/Sketch/StudioSketch.cs` | `Landing(plan)` entry point and landings 1–3 |
| `…/StudioSketch.Forms.cs` | `GatherBase`, `ShapedLanding` (4–30) and `ShapedFlight` |
| `…/StudioSketch.Volleys.cs` | `VolleyGather` and the held missile for Hurl and Vault |
| `…/StudioSketch.SetPieces.cs` | **The kit** (`Sculpt`, `On`, `Brief`, `Sprout`, `Arrive`, `Arc`, `Aim`, `Pose`, `Finish`), the landing dispatch `SetPieceLanding`, the `Release` hook, castle, dice, bull, tree, totem |
| `…/StudioSketch.Creatures.cs` | Cobra, panther, eagle, spider, tentacles, hand. Hinge examples |
| `…/StudioSketch.Relics.cs` | Trap, signet, grimoire, censer, standing stones |
| `…/StudioSketch.Tomes.cs` | Tome landings and `SkyStrike` (cloud and bolts) |
| `…/StudioSketch.Arms.cs` | Shared helpers (`Flash`, `Ripple`, `Stain`, `Scatter`, `Puffs`, `Rays`, `Cut`, `Thrust`, `Polar`), melee swings and melee landings |
| `…/StudioSketch.Shots.cs` | Missile forms (arrow, quarrel, slug, hatchet, bola, bomb, net) and their landings |
| `…/StudioSketch.Wonders.cs` | Weather (`CloudBank`, `Fall`) and the other casts |
| `…/StudioSketch.Reactions.cs` | Landings 93–120, the three sculpted wards, and `Upright` for vertical pivots |
| `…/StudioSurfaces.cs` | Materials. `Opaque()` lists the ones that draw solid |
| `…/SketchModel.cs`, `SketchWriter.cs` | The piece model and the compiler to M2. Read, rarely change |
| `MSUIClient/GameLoop/CreatorMode/GameLoop.Creator.Studio.cs` | `BuildStudio`: turns a plan into stages |
| `MSUIClient/World/Units/SpellMissileLaw.cs` | Flight paths |
| `tools/spell-studio-reel/` | Capture, contact sheets and the film cutter |

## 3. How a spell goes together

A starter is one line: a name, a description and a `StudioPlan`.

```csharp
("Ironbolt", "A heavy quarrel goes straight through",
    new(403,0,8676,0,78, Speed:24, Palette:1, Form:StudioForm.Quarrel,
        Burst:66, Attack:Gun, Lightning:false, Size:1.4f)),
```

`BuildStudio` turns that into up to four moments. Each moment borrows a
stock spell's art (a **donor**) and may add one **Sketch**: a small model
your code builds from pieces.

| Moment | When | Donor field | Your Sketch |
|---|---|---|---|
| Precast | While the cast bar fills (`CastMs > 0`) | `Charge` | The **gather** (`plan.Gather`), on the caster |
| Cast | The release | `Release` | The **flight** when there is a custom missile. Otherwise the **release** (`StudioSketch.Release`): melee swings, the totem sinking |
| Missile | Travel to the target | `Flight` (0 = yours) | The flight Sketch is the missile |
| Impact | On the target or the spot | `Hit` | The **landing** (`plan.Burst`) |
| State | Around the wearer | `Hit` | Set `WardArt` to Rime, Cloister or Rosette on a ward for a held Sketch. None keeps the original aura or armour path. |

Only **one Sketch per stage**. A custom flight, projection, ray recoil
and release Sketch all use the cast slot. Choose one. A ward uses State
in place of Impact. Its Hit donor needs State art.

**Review at playing distance.** Use a small target as well as an empty
landing spot. The legs can hide the first flash. A rushing caster can
hide the next half second too. Give the player something to follow outside
the silhouette, such as a separating seam or a turning arc. Check the
opposite failure with a ward by watching the wearer's hands and face
through a full turn. Check the contact and the residue in separate frames.
For a volley, verify that each mark is at its own contact point.

For a held ward, use one whole number of turns over the loop length.
Check the rest pose as well as the seam. Use `Upright` for a moving frame
that turns around +Z. It cancels the mount with an opposite roll before
attaching the artwork. A full revolution alone can still leave the
artwork lying across the floor. Keep the donor sound and animation
when the Sketch supplies all visible parts. On an impact, `SoloLanding`
clears borrowed models that could conceal it.

### 3.1 The first five numbers

`new(Source, Charge, Release, Flight, Hit, After)`. Each is a spell id.

| Field | Meaning |
|---|---|
| `Source` | The delivery template. It decides the rules (table below) |
| `Charge` | Donor for the precast art and animation. 0 for an instant |
| `Release` | Donor for the cast art, sound and animation. Never 0 |
| `Flight` | For a projectile, 0 builds a custom missile and a nonzero ID borrows one. Ignored on a strike or placed landing |
| `Hit` | Donor for the impact art and sound. Never 0 |
| `After` | Optional follow-up or channel |

| `Source` | Delivery | Notes |
|---|---|---|
| 403 | **Bolt**: a missile to a unit | `Flight: 0` plus `Form` and `Path` for your own missile |
| 585 | **Strike**: lands on a unit with no missile | The workhorse for landings. With `Attack` it becomes melee |
| 1906 | **Dash**: the caster runs to the target | No cast time |
| 13900 | **Ground** | Both versions aim at terrain. `Place: true` skips the flight. An aimed missile can use `AimRadius` of 3, 5 or 8 yards |
| 2050 | **Heal**: lands on an ally | Same shape as a strike |
| 324 | **Ward**: a shell on the caster | Uses the State stage. No landing Sketch |

Donors that are proven to work (their kits have art and leave room for a
Sketch). The palette recolours donor art, so pick by shape and sound.

- **Release:** 585 Smite, 133 Fireball, 116 Frostbolt, 421 Chain
  Lightning, 686 Shadow Bolt, 5176 Wrath, 2812 Holy Wrath, 2060 Greater
  Heal, 331 Healing Wave, 774 Rejuvenation, 1449 Arcane Explosion, 8092
  Mind Blast, 6353 Soul Fire, 8921 Moonfire, 3600 and 2818 (traps and
  poison), and for physical attacks 8676 Ambush, 2098 Eviscerate, 1680
  Whirlwind, 100 Charge, 6343 Thunder Clap, 20271 Judgement.
- **Hit:** 78 Heroic Strike, 2098, 8676, 1680, 6343, 408 Kidney Shot, 853
  Hammer of Justice, 120 Cone of Cold, 2136 Fire Blast, 8042 Earth Shock,
  2643 Multi-Shot, 686, 8092, 1449, 2812, 2060, 774, 1064 Chain Heal,
  348 Immolate, 2944 Devouring Plague, 8921, 14914 Holy Fire, 26573.
- **Charge:** 116, 133, 421, 585, 635, 686, 1064, 1449, 2060, 2812, 5176,
  5185, 6353, 172.
- **After:** 8042, 2136, 8056 (a second hit), 689 Drain Life and 15407
  Mind Flay (a channel beam). Ground only: 10, 5740, 16914.

If a donor has no art for a stage, or its art already fills the floor
slot, the build fails with a message such as "No visible Cast for that
spell" or "That hit already fills the floor". Pick another donor.

### 3.2 The dials you will use

| Field | Values | Effect |
|---|---|---|
| `CastMs` | 0, 1000, 1500, 2500 | Cast time. Above 0 the precast and gather play |
| `Speed` | 5, 8, 14, 24 | Missile yards per second |
| `Palette` | 0-7 | Original, Storm, Ember, Venom, Glacier, Sun, Dusk, Rose. Gives `main` and `light` |
| `Burst` | index into `LandingNames` | Which landing Sketch. 0 = none |
| `Form` | `StudioForm` | Missile shape (custom flight only) |
| `Path` | `SpellFlightPath` | Straight, Lob, HookLeft, Skyfall, Convergence, Ricochet, Gallop, Vault… |
| `Gather` | `StudioGather` | Precast Sketch |
| `Size`, `HitSize` | .7, 1, 1.4, 1.9 | Missile and impact scale |
| `Reach`, `Afterglow` | .5-1.9, .5-1.75 | `Finish` scales landing positions and fades by these |
| `Wake` | .4-1.8 | Trail length |
| `Shake` | bool | Camera shake on impact |
| `Place` | bool | Ground spell lands on a chosen spot |
| `Coil` | bool | A spiral around the channel beam (needs `After` 689 or 15407) |
| `Attack` | Slash, Heavy, Special, Bow, Gun, Throw | Weapon attack (sections 7.4 and 7.5) |

`SpellStudioLaw.Supported` rejects a plan outside these ranges with
"This combination isn't available in Studio." Read it when a probe says
that: every rule is one line.

Three traps in the dials:

- Gathers **Furnace, Lattice and Rift** turn a timed strike into a charged
  ray. Don't use them as ordinary gathers.
- `Attack` melee needs `Source: 585`, `CastMs: 0`, no `After`, no strands.
  `Attack` ranged needs your own missile on an ordinary path.
- `Strands` (lightning between two bodies) is for strikes only, 2 to 4.

## 4. Where a Sketch draws

All units are yards. Z is up. A human is about 1.9 tall and the practice
kobold about 1.3, so the chest is near z = .85.

| Sketch | Origin | Axes |
|---|---|---|
| Gather, release, melee swing (`"precast"`, `"cast"`) | The caster's feet | **+X forward**, +Y left |
| Flight (`"cast"`, built with a speed) | The missile | **+X is the heading** |
| Landing (`"impact"`) | The target's feet, or the chosen spot | The target's facing. In Studio that lies along the line to the caster, but you don't know which way |

Because a landing cannot know where the caster stands or where the camera
is, build it to read from any side:

- Prefer solids and face-the-camera lights over flat planes.
- If a thing must be flat (a rainbow, a constellation, a wave), lay it
  along the diagonal `(1, 1, 0)`. It then shows from the side and from
  behind the caster.
- Don't put something "behind the target". Make it symmetric.

## 5. The kit

For a standalone landing, add a method inside the existing partial
`StudioSketch` class in `StudioSketch.Wonders.cs`. This example uses
the imports and helpers already in that file. Three cracks radiate from
one point. The first version used one straight row of spikes. The side
view hid them behind one another. With three arms spaced 120° apart,
at least two read clearly from any horizontal angle.

```csharp
private static SketchDoc IceSeam(StudioPlan plan)
{
    var s = new Sculpt("impact");
    var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
    var ice = Vector3.Lerp(main, Vector3.One, .48f);
    Sprout(s.Limb("Heart", default, Up * 2.8f, .87f, ice, Ivory, kind: Cone), 0, .18f);
    for (int arm = 0; arm < 3; arm++)
    for (int i = 1; i <= 4; i++)
    {
        float t = .075f * i;
        var axis = Polar(arm * Tau / 3 + .09f * (i % 2), 1);
        var foot = axis * (.75f * i) + Up * .04f;
        var tip = foot + Up * (2.6f - .37f * i) + axis * (.22f * i);
        var shard = s.Limb($"Shard {arm}/{i}", foot, tip, .68f, ice, Ivory, kind: Cone);
        Sprout(shard, t, .17f);
        Brief(s.Streak($"Vein {arm}/{i}", foot, tip, .92f, main, .68f), t, .55f, .2f);
        Brief(s.Light($"Gleam {arm}/{i}", tip, 1.2f, light, Starburst, .85f), t + .17f, .24f);
    }
    Flash(s, "Split", Up * .6f, 2, light, 0);
    s.Hold(1.3f);
    return s.Doc;
}
```

Wire it using section 7.1. For example, if `nextBurst` is 92, append
`"Ice seam"` and a hint, dispatch `92 => IceSeam(plan),` and add
`("Ice seam", "Three cracks race outward and sprout ice", new(585,0,116,0,120,Palette:4,Burst:92))`
to Casts. This is an exercise. Check names and numbers against your checkout.
Return the raw document. `SetPieceLanding` already calls `Finish` once.
Calling it inside the builder scales Reach and Afterglow twice.

A flight is built into a document the caller made:
`new Sculpt(doc, plan.Speed)`. Its pieces travel with the missile and loop.

### 5.1 Adding pieces

| Call | Makes |
|---|---|
| `s.Add(name, kind, at, w, h, tint, surface, euler, glow)` | Any piece. `glow` (0-1) makes it additive light. Without it a solid in an opaque material draws solid |
| `s.Limb(name, a, b, width, tint, surface, glow, kind)` | A cylinder (or `Cone`, `FacetedBlade`) from `a` to `b`. It pivots and grows from `a`. A cone's point is at `b` |
| `s.Ovoid(name, centre, axis, width, length, tint, surface, glow)` | A sphere or egg |
| `s.Streak(name, tail, head, width, tint, alpha, surface)` | Two crossed lit planes: a ray, a slash, rain. Readable from any side except end on |
| `s.Light(name, at, diameter, tint, surface, alpha)` | A camera-facing glow: `Starburst` flash, `Spark` soft dot, `Smoke` cloud puff |
| `s.Floor(name, at, diameter, tint, surface, alpha)` | A flat decal: `Wave` ring, `Fracture` cracks, `Sundial`, `Accretion` swirl |
| `s.Hub(name, at)` | An unseen carrier. Children ride its travel, spin and swing |
| `s.Hinge(name, pivot, axis)` | A joint. Returns `(mount, turn, arm)`: parent pieces to `arm`, animate `turn` |
| `s.Hold(seconds)` | Minimum length of the stage |

Motion helpers and geometry utilities

| Helper | Does |
|---|---|
| `On(piece, hub)` | Parent to a carrier |
| `Late(piece, t)` | Appear at `t` seconds and stay |
| `Brief(piece, t, life, growFrom)` | Show for a window, growing from `growFrom` and fading out |
| `Sprout(piece, t, time, from)` | Grow from a fraction of its size (about its origin) and stay |
| `Arrive(piece, offset, t, time)` | Travel in a straight line from `origin + offset` to its place |
| `Arc(piece, a, b, height, steps)` | Writes the path and returns void. Call `Brief(piece, …)` separately |
| `Aim(direction)` | Euler angles that point a solid's length along a direction |
| `Pose(width, height)` | Euler angles for a flat piece from the two directions it spans |
| `Polar(angle, radius, z)` | A point on a circle |

Effect helpers (each adds several pieces):

| Helper | Use |
|---|---|
| `Flash(s, name, at, size, tint, t)` | The white pop at a moment of contact |
| `Ripple(s, name, size, tint, t)` | An expanding floor ring |
| `Stain(s, name, size, tint, t, surface)` | A dark mark that stays: scorch, shadow, cracks |
| `Scatter(s, name, n, kind, from, reach, height, w, h, tint, surface, t)` | Chips, stones, droplets thrown on arcs |
| `Puffs(s, name, n, centre, radius, size, tint, t, life, rise, alpha, dark)` | Dust or smoke that swells and rises. `dark: true` for black smoke |
| `Rays(s, name, n, centre, reach, lift, a, b, t)` | A burst of lines |
| `Cut(s, name, c, x, y, radius, from, to, edge, body, t)` | A blade's sweeping wake along an arc |
| `Thrust(s, name, from, to, edge, body, t)` | A stab |
| `CloudBank(s, name, n, centre, radius, size, tint, t)` | A cloud that gathers and stays |
| `Fall(s, name, n, radius, top, length, a, b, t, span)` | Rain, hail or embers falling in turn |
| `SkyStrike(s, main, light, strike, height)` | A thunderhead with forked bolts and ground arcs |
| `ArrowParts(s, name, point, heading, length, fletch)` | A whole arrow, returned as parts |

### 5.2 Motion fields

Set these on `piece.Motion` after the helper calls.

| Field | Meaning |
|---|---|
| `StartAt`, `Duration` | When its one move begins and how long it takes |
| `EndAtDuration` | Disappear when the move ends (`Brief` sets it) |
| `Path` | Points to travel through. Timed by distance along the path |
| `Direction` + `Distance` | A straight drift: `Up`, `Forward`, `Left` or `Custom` with `CustomDirection` |
| `Ease` | `Out` (default) or `Linear`. Use `Linear` for falling things |
| `SwingDegrees` | One turn about its own normal over `Duration`. A hinge's `turn` swings its riders |
| `SpinDegreesPerSecond`, `SpinAboutForward` | Continuous spin |
| `GrowFrom`, `GrowTo` | Scale at the start and end of the move |
| `FadeIn`, `FadeOut` | Seconds |
| `OrbitRadius`, `OrbitTurnsPerSecond`, `OrbitAxis` | Circle about its own origin |
| `JitterDegrees`, `JitterYards`, `JitterRate`, `JitterSmooth`, `JitterSeed` | Shake or sway. Smooth for flames and flags, sharp for a stuck arrow |
| `FlashEvery`, `FlashOn` | Blink: period and lit time |

Extras: `piece.Extras.Trail.Preset` (`ThinWhite`, `SoftWide`, `Glow`) with
`Colour` and `Length`, and `piece.Extras.Sparks.Preset` (`Embers`,
`Sparkle`, `Smoke`, `Flare`, `Motes`, `Crackle`) with `Colour`, `Rate`,
`Speed`, `Size`. `piece.Look.UvScroll` slides a texture.
`piece.Look.Image = @"Spells\Lightning3.blp"` on a `Plain` streak gives
forked lightning.

A piece makes **one** move. For two moves, parent it to a hub and give
each a move (the hub falls, the piece shakes), or use two pieces.

### 5.3 Shapes, materials and blends

**Shapes** (`SketchShapeKind`). Solids: `Sphere`, `Cylinder`, `Cone`,
`Torus` (`Shape.Thickness` is the tube as a fraction of the ring),
`BevelBlock`, `FacetedBlade`, `Beam`. Flat: `Disc`, `Rect`, `Ring`,
`Crescent`, `Star`. Round solids clamp `Shape.Segments` to 6–48.
Use 6 for a rough stake and 20 for a smooth ball. A value of 4 still
renders six sides. Torus thickness is clamped to .05–.9.

**Materials** (`SketchSurface`):

- *Opaque, for modelled parts:* `Masonry` stone, `Bark` wood, `Carving`,
  `Bronze`, `Ivory` ice or steel, `Mint` coin and sand, `Runestone`,
  `Plasma` (also the standard lit skin), `Machined` polished metal,
  `HonedSteel` blades, `Plank` and `Folio` (flat cut-out boards and pages).
- *Painted, for props that looked flat:* `Forged` iron and `Bone`. Each has
  a lit flank, a shaded flank and a second hue in the shade (cold iron with
  rust, amber in old bone), so one tint no longer gives one flat colour.
  Write `SketchSurface.Bone`: a `Bone` colour field hides the short name.
- `Stud` is a round dot mask for pips and spots. On a solid it draws an
  untextured, alpha-blended fill. Use `Forged` for iron.
- *Lit masks, for energy:* `Starburst`, `Spark`, `Corona` (a ring, not a
  glow), `Smoke`, `Flame`, `Wave`, `Fracture`, `Sundial`, `Accretion`,
  `Veil`, `Wake`, `Slipstream`, `Web`, `Feather`, `Iris`, `Plain`.

The tint multiplies the material. Steel is `Ivory` tinted pale blue-grey,
gold is `Bronze` tinted yellow, wax is `Ivory` tinted cream.

**Blends.** Additive light is the default for anything with `glow`. A
solid in an opaque material gets `SketchBlend.Solid`: it writes depth, so
it hides what is behind it. Dark things (smoke, shadow, scorch) need
`piece.Look.Blend = SketchBlend.Alpha`, because additive light cannot
darken a scene.

### 5.4 Hinges

A carrier turns only about its own normal. `s.Hinge(name, pivot, axis)`
gives a joint about any axis. Riders on `arm` turn right-handed about
`axis` through `pivot` when `turn` swings or spins.

```csharp
var (_, turn, arm) = s.Hinge("Tumble", default, Vector3.UnitY);
turn.Motion.SpinDegreesPerSecond = -560;                 // a hatchet end over end
On(s.Limb("Haft", new(0, 0, -.8f), new(0, 0, .55f), .11f, Wood, Bark), arm);
```

A swing goes from the drawn pose to the rotated pose. To have something
*close*, draw it closed, rotate the points open in code, and swing back
(the ribs in `Ossuary` do this with `TurnX`). Chain hinges for limbs: the
tentacles in `Kraken` use three per arm with growing bends.

## 6. Kinds of spell and what each needs

| Kind | Example | Recipe shape | Code you write |
|---|---|---|---|
| Borrowed art only | Moonstorm | Donors, no `Burst` | A recipe line |
| Landing on a strike | Bonfire, Ossuary | `585…Burst:n` | One landing |
| Landing on a heal | Fairy ring, Rainmaker | `2050…Burst:n` | One landing |
| Landing on a chosen spot | Eruption, Jawtrap | `13900…Place:true, Burst:n` | One landing |
| Gather then landing | Votive, Stormhenge | `CastMs` + `Gather` + `Burst` | Landing, maybe a gather |
| Shaped missile | Pinning shot, Gale feather | `403, Flight 0, Form, Path` | A form, usually a landing |
| Creature in flight | Bloodhorn, Great eagle | Same, with `Gallop` or `Skyfall` | A form with hinges |
| Set piece signature | Bastion, Heartwood | Any delivery, long landing | A big landing, many parts |
| Channel | Blood tithe, Widow | `After: 689` + `Coil` | A landing that stays for the drain |
| Melee attack | Reaver's arc | `585, Attack: Heavy` | A swing and a landing |
| Ranged attack | Ironbolt | `403, Attack: Gun` | A form and a landing |
| Weather | Twister, Snowbound | Strike or ground | A landing in three layers |

Scale the work to the rank. A basic cast gets 15 to 30 pieces and about a
second. A signature gets 60 to 120 pieces, several beats and two to three
seconds. The hard limit is **128 pieces per Sketch**.

## 7. Step by step

### 7.1 Add a landing

1. **Name it.** In `SpellStudioLaw.cs` append the name to `LandingNames`
   and one sentence to `LandingHints`. The two lists stay the same length.
   The index is the `Burst` number.
2. **Dispatch it.** In `StudioSketch.SetPieces.cs` add a line to
   `SetPieceLanding` above its fallback. Use the same new index in the
   switch and recipe. For a new case inside a group, route that index
   explicitly, e.g. `92 => WonderLanding(plan),`. Only extend a range
   if the new number immediately follows it and no other group owns it.
3. **Write the builder** in the file for its group, following section 5.
4. **Add the recipe** to a shelf, for example `StudioArsenal.Books["Casts"]`.
5. Build, capture, look, tune (section 12).

### 7.2 Add a missile form

1. Append to `enum StudioForm` and add a row to `SpellStudioLaw.Forms`
   **in the same order** (hint and search words).
2. In `StudioSketch.Forms.cs` add a `case` to the flight `switch`. The
   shot forms share one: `case >= StudioForm.Arrow and <= StudioForm.Net`.
3. Write the form with `new Sculpt(doc, plan.Speed)`. +X is the heading.
   Keep it within about 2 yards of the origin.
4. Recipe: `new(403, 0, release, 0, hit, Form:…, Path:…, Speed:…)`.

### 7.3 Add a gather

1. Append to `enum StudioGather` and `GatherHints`.
2. In `StudioSketch.Forms.cs`, add an explicit return in `GatherBase`
   **before** `plan.Gather >= StudioGather.Palms`. Follow `TotemGather`.
   For a gather that uses the 24-piece loop, add its case in
   `VolleyGather` in `StudioSketch.Volleys.cs` instead.
3. Build a standalone gather with `new Sculpt("precast")`. Use seconds
   from `plan.CastMs / 1000f`. For a one-way wind-up, hold past release
   with `s.Hold(seconds + .1f)` so it cannot restart during the cast.
4. If what it built should stay for the release (a totem, an open book),
   add a case to `StudioSketch.Release` that starts on the pose the gather
   ends on.

### 7.4 Add a melee attack

1. Recipe: `new(585, 0, release, 0, hit, Palette:…, Burst:n, Attack: Slash)`.
   `Slash` is a one-hand swing, `Heavy` a two-hand swing, `Special` a
   special attack.
2. Follow section 7.1 and route the new index to `MeleeLanding(plan)`.
   Add a `case n:` to `MeleeSwing` (the cut on the caster) and to
   `MeleeLanding` (the answer on the target) in `StudioSketch.Arms.cs`.
3. Studio does the rest: a sparring target at 1.94 yards, the attack
   animation, the hit 0.4 s after the release, the weapon lit in the
   palette colour with its afterimages along the swing. The close target
   and trail are preview features. The rule remains a strike.

The swing starts at t = .2 and meets the target near x = 2. Draw the cut
with `Cut`: a centre, the two directions that span its plane, a radius
and the start and end angles.

```csharp
case 52: // one wide level cut, right to left, at chest height
    Cut(s, "Cleave", chest, fwd, left, 2.35f, -85, 85, steel, main, t, width: .42f);
    break;
case 53: // a rising cut: the plane is forward and up
    Cut(s, "Rising cut", new(.2f, 0, 1), fwd, up, 2.2f, -35, 115, steel, main, t);
    break;
```

### 7.5 Add a ranged attack

The same as a missile form, plus `Attack: Bow`, `Gun` or `Throw` for the
animation. The character has no bow or gun model in hand, so the missile
and the landing carry the effect. Give the missile `Size: 1.4f`: at 12
yards a true-size arrow is a hair.

### 7.6 Add a flight path

Rarely needed. Append to `SpellFlightPath` in `SpellMissileLaw.cs`, map
its name, give it a default pace and an offset case, and add it to
`SpellStudioLaw.Routes`. `Gallop` is the model: level, on the terrain.

## 8. Worked examples

### 8.1 The castle (`Rampart`, `SetPieces.cs`)

A signature is a sequence of beats, each a loop over a ring.

1. **Floor first.** A `Sundial` seal that turns slowly and a `Fracture`
   footing. The floor tells the eye where the thing will stand.
2. **Walls rise in turn.** Eight `BevelBlock` stones on a ring, then a
   second course offset half a step. Each `Arrive`s from below ground
   (`-Up * 1.5f`): terrain hides the start, so it reads as rising out of
   the earth. Stagger the start by `.02f * i` so it sweeps round.
3. **Dust with every stone.** A `Smoke` light that swells and drifts up.
4. **Battlements.** Sixteen small blocks on top, a beat later.
5. **Towers as assemblies.** Each tower is a `Hub` that arrives from
   below. Its shaft, parapet, roof, finial, staff and pennant ride it
   with `On`, so one move raises all of them. The pennant sways with
   smooth jitter.
6. **Lights come on after.** Windows and a beacon appear `.34` s after
   their tower stands. Light that arrives late reads as someone home.
7. **The finish.** The portcullis is one hub with twelve bars and three
   bands. It falls in `.19` s, then a `Wave` ring, a `Starburst` and
   sparks land on the same frame.
8. `s.Hold(2.35f)`.

What to copy: build in rings, raise from below, stagger everything,
carry assemblies on a hub, and end on one sharp beat. All the masonry is
opaque and solid, which is why the gate sits correctly behind the near
tower.

### 8.2 The impaling bolt (`Quarrel` + `Impale`, `Shots.cs`)

A small spell is a missile with a silhouette and a landing with one idea.

The missile: a stock, an iron head, two leather vanes, a glint and a
streak of speed behind it.

```csharp
s.Limb("Stock", new(-.8f, 0, 0), new(.45f, 0, 0), .15f, Wood * .7f, Bark).Shape.Segments = 6;
s.Limb("Head", new(.4f, 0, 0), new(1.05f, 0, 0), .38f, Iron * 1.6f, Ivory, kind: Cone).Shape.Segments = 4;
Board(s, "Leather", new(-.6f, 0, 0), .5f, .14f, Hemp * .7f, x, Up);
s.Light("Glint", new(1.05f, 0, 0), .8f, light, Starburst, .9f);
s.Streak("Draught", new(-3.6f, 0, 0), new(-.2f, 0, 0), .5f, main, .6f);
```

The landing has one idea, "straight through", and is symmetric because it
cannot know which side the bolt came from: a line through the chest in
both directions, a ring punched out each way, sparks either side.

```csharp
Brief(s.Streak("Through", new(-3, 0, .9f), new(3, 0, .9f), .5f, light, .95f), 0, .22f, .3f);
for (int k = -1; k <= 1; k += 2)
{
    var ring = s.Add($"Punch {k}", Torus, new(.35f * k, 0, .9f), 1.5f, 1.5f,
        k < 0 ? main : light, Runestone, Pose(Vector3.UnitY, Up), .85f);
    ring.Shape.Thickness = .04f;
    Brief(ring, .03f, .3f, .15f);
    ring.Motion.Direction = SketchDirection.Custom;
    ring.Motion.CustomDirection = new(k, 0, 0);
    ring.Motion.Distance = .9f;
}
Flash(s, "Punch", chest, 3, light, 0);
Scatter(s, "Filing", 7, Cone, chest, 1.9f, .6f, .07f, .26f, Steel, Plain, .02f, .4f, .95f);
Ripple(s, "Stagger", 4.4f, main, 0);
```

It lasts one second. A fast shot gets a fast landing.

### 8.3 Weather (`Thunderhead`, `Twister`, `Snowbound`)

The owner called the thunderhead "gorgeous" because several things
happen at once. Every weather piece has three layers:

1. **A sky**: a `CloudBank` 5 to 7 yards up, or a dark disc with stars.
2. **Something coming down**: `Fall` for rain, drifting `Starburst`
   flakes, forked bolts, meteors on carriers.
3. **The ground answering**: frost creeping (`Fracture` growing),
   splashes, icicles sprouting, a scorch, dust.

Add a fourth small thing that moves across (a gust, a flicker in the
cloud) and stagger all of it over two to three seconds.

```csharp
CloudBank(s, "Snow cloud", 7, new(0, 0, 5), 1.8f, 3.8f, new(.3f, .34f, .42f), 0, .45f);
Late(s.Floor("Frost", new(0, 0, .08f), 6.4f, light, Fracture, .7f), .2f).Motion.GrowFrom = .15f;
// thirty flakes, each a small Starburst drifting down with smooth jitter
// eight icicles: s.Limb(..., kind: Cone) then Sprout from the ground
```

Keep a cloud's tint dark, near `(.3, .35, .45)`. Clouds are additive and
seven bright puffs stack into a white blob.

A funnel is a stack of `Torus` rings that widen with height. Give each
`OrbitRadius` that grows with height and the same `OrbitTurnsPerSecond`
and the whole funnel sways.

### 8.4 A channel that reads as one spell (`Tithe`, `Tomes.cs`)

The first Blood tithe sent a serpent, then showed an orb, then ran a
stock drain. Three ideas, and the owner called it disjointed. The fix was
one idea carried through every moment: blood leaves the target, gathers
just above it, and the drain runs from there.

- The landing starts at the wound and ends at the orb, with veins
  joining them. Nothing appears from nowhere.
- The orb sits at z = 2, close to where the beam ends, and its `Hold`
  outlasts the start of the channel.
- `Coil: true` winds the palette colour round the beam.

Rule: each moment should hand something to the next. If the gather
builds a thing, the release uses it. If the missile is a creature, the
landing is what that creature does.

### 8.5 A hinged closing (`Ossuary`, `Wonders.cs`)

Twelve ribs lie open on the ground and swing shut. Each rib is four
segments on one hinge whose axis runs along the spine.

```csharp
var foot = new Vector3(x, 1.5f * side, 0);
var (_, turn, arm) = s.Hinge($"Rib {i}/{side}", foot, Vector3.UnitX);
turn.Motion.StartAt = .2f + start;
turn.Motion.Duration = .32f;
turn.Motion.SwingDegrees = 72 * side;
// points are worked out for the CLOSED rib, then laid open by -72 degrees:
var seg = s.Limb(name, TurnX(prev, foot, -72 * side), TurnX(next, foot, -72 * side), …);
On(seg, arm);
```

### 8.6 Things falling and sticking (`Arrowfall`, `Shots.cs`)

Each arrow is built standing in its final place, parented to a hub, and
the hub `Arrive`s from high along the arrow's own lean in `.12` s. The
arrow's point is below ground, so it reads as buried. A dust puff and
every third a flash land on the arrival frame. Eighteen arrows at three
pieces each plus a hub and dust is about 100 pieces: near the limit, so
count before you add.

## 9. What makes it read

- **One idea per spell**, said in the hint in one sentence. If you cannot
  write the sentence, the spell is not designed yet.
- **A subject with a silhouette.** A flash is not a subject. A candle, a
  cone of rock, a rib, a gear is.
- **Beats.** Arrive, hold, finish. Put a `Flash` and a `Ripple` on the
  frame something lands.
- **Timing.** Try `t + .03f * i` to show direction. Align the parts
  that should read as one blow on the same frame.
- **Size for 12 yards.** The camera is far. Thin things vanish: a .1 yard
  bug, a true-size arrow, a .05 stem. Double it, then look.
- **Colour from the palette.** Use `main` and `light` for energy. Fix the
  colour of materials (stone, wood, bone) so they stay themselves.
- **Different from its neighbours.** Check the spellbook. A new spell
  should not be an old one in another colour.
- **Attach it to the body or weapon when it is physical.** A melee effect
  that floats beside the sword looks wrong. Studio lights the blade for
  you. Keep the cut close to the swing.

## 10. Mistakes already made

| What you see | Cause | Fix |
|---|---|---|
| Long stray straight lines | A ribbon `Trail` on a piece that rides a carrier or a looped path | Put the trail on a still piece, or paint a `Streak` |
| Angular trail on a tight path | The donor ribbon draws in straight pieces | Shorten `Wake` |
| A far part draws over a near part | Lit pieces don't write depth | Use an opaque material so it draws `Solid` |
| A white blob where a cloud should be | Additive puffs stack | Darker tint, fewer puffs, lower alpha |
| Smoke or shadow is invisible | Additive cannot darken | `Look.Blend = SketchBlend.Alpha` |
| A flat piece is a thin line on film | Seen edge on | Use a solid, a `Streak`, or lay it on the diagonal |
| A modelled prop is one flat colour | A near-constant material (`Ivory`, `Stud`, `Plain`) times one tint | `Forged`, `Bone` or `Machined`, and give neighbouring parts different tints |
| A dial, a card or a bird vanishes from the side | Everything lies in one plane | Lean the plane off the view line, stack parts at different depths, or ride a slow wheel (`Upright`) |
| A bell reads as a drum | A straight cylinder, whatever its material | Build the profile: flared wall, rounded shoulder, thick lip |
| A summoned object looks printed, not conjured | Fully opaque | `SketchBlend.Glass` with a see-through body and solid marks (the cards in `CardArt`) |
| A see-through object shows its far side over its near side | Alpha blending never writes depth | `SketchBlend.Glass` writes depth. Add the near part first |
| A blinking piece shows before its start | `FlashEvery` ignores the `Brief` window | Use two short `Brief` pieces for a double flash |
| A summoned thing ends as more of itself | The ending re-deals the subject (cards into cards) | End it by releasing what it is made of: `Shred` outward or inward, with its light left behind |
| The client dies with "skin array holds 160" | A jittering or orbiting piece takes a second bone | Count two bones for each. The writer now refuses the Sketch, so the probe reports it |
| A new sound is thin and "arcadey" | Pure synthesis: dry clicks and sine arpeggios | Build the cue from the game's samples in `StudioSounds`. Use synthesis only for weight and air |
| A "glow" draws as a ring | `Corona` is a ring | Use `Spark` or `Starburst` |
| Fletching or a blade looks like a disc | A near-square `Plank` board | Make it slender or try `FacetedBlade` |
| A feather refuses to turn | `FaceCamera` replaces its rotation | Set `SketchFacing.Custom` with a rest pose before adding swing |
| A whirlpool shows a square edge | A fully opaque texture fills a flat quad | Use `Veil` with alpha or a radial mask |
| Everything orbiting moves as one clump | Orbits start in phase | Different origins, radii, speeds and axes, or ride a spinning hub |
| A limb bends at one sharp corner | One hinge | Chain hinges with growing bends |
| A piece needs to fall and then shake | One move per piece | Hub falls, piece shakes |
| It grows from the wrong end | `Sprout` scales about the origin | A `Limb` pivots at `a`. Swap the ends or move `Place.Origin` and `Place.Offset` |
| "An item with the same key … Cast" | Two Sketches on one stage | A custom flight owns the cast stage |
| "Sequence contains more than one matching element" | A starter name already exists | Rename yours |
| "This combination isn't available" | `Supported` | Check dial ranges: `Wake ≥ .4`, sizes .7/1/1.4/1.9, speeds 5/8/14/24 |
| A piece never appears | NaN in a position (`Pow` of a negative, `Normalize` of zero) | Clamp before the maths |
| Voice check: "advertised strands=2" | The voice tool offered a choice the plan forbids | Guard it in `SpellVoiceTools.Choices` |
| The landing is cut short | A piece ends early or capture stops before the fade | Check `Brief`, `EndAtDuration` and the frame count. `Hold` sets a minimum for the stage |

## 11. Colour and timing reference

```csharp
var (_, main, light) = SpellStudioLaw.Colours[plan.Palette];
var steel = Vector3.Lerp(light, Vector3.One, .6f);   // bright edge
// shared material colours in StudioSketch.Shots.cs:
// Wood, Steel, Iron, Hemp, Dust, Soot
```

- A strike lands .08 s after the release. A melee hit lands .4 s after.
- A missile at `Speed: 24` crosses the Studio stage in about half a second.
  `Speed: 8` on a `Lob` takes about a second and a half.
- Film runs at 24 frames a second, so `CastMs: 1500` is 36 frames.
- Typical lengths: a fast hit 1 s, a normal landing 1.3-1.7 s, a
  signature or weather 2.3-2.9 s.

## Live edits during a conversation

When Nico wants to watch a spell evolve, keep the same offline Studio window
open. Look for an existing tag under `scratch/reel/*/live/state.json` first.
The most recent Marksman study uses `marksman`. Check the PID and recent
stdout before assuming an old draft still has a window. From PowerShell 7
at the repo root, start a fresh session only if one is needed.

```powershell
./tools/spell-studio-reel/run.ps1 -mode edit -tag marksman -takes 'Rapid Fire Cannon' -w 1440 -h 810
```

Use a fresh tag for each launch. Wait for the first state file. The world
runs at playing speed. Alt+Z toggles the panels. The artist can orbit the
camera and leave it there as the design changes. Read the current draft and
send a small change from the conversation. These are independent examples.

```powershell
$live = 'tools/spell-studio-reel/live.py'
python $live marksman status
python $live marksman edit '{"cannon":{"spread":0.62,"variation":0.085,"kick":0.09,"rounds":10,"rate":6}}'
python $live marksman edit '{"edits":[{"stage":"precast","name":"Barrel *","alpha":0.3},{"stage":"impact","name":"Contact","scale":0.94}]}'
python $live marksman picture --count 4 --interval 0.1
python $live marksman export
python $live marksman restore 1
```

- `status` shows the last accepted recipe. `live/sketches.json` lists the actual
  named pieces in precast, cast (including missiles) and impact. Each edit
  starts from the last accepted draft. The client regenerates the base once
  and reapplies the ordered changes, so offsets don't accumulate on replay.
- `plan` accepts existing scalar Studio controls such as palette, reach,
  afterglow, intensity, size and speed. Studio's allowed values still apply.
  Specifying `starter` starts a fresh draft for that named spell. `reset`
  restores the current starter. `restore N` makes draft N the new revision.
- Named edits use an exact name or a trailing star. Use `copy` to duplicate a
  single piece under a unique name. Use `move` with [forward, left, up] in
  yards to shift origin and path. Other fields include scale, width, height,
  colour (RGB 0–1), alpha, glow, surface, blend, start, duration, fadeIn,
  fadeOut, spin, growFrom, growTo, trail and sparks. See StudioLiveDraft.cs.
- The cannon also accepts scale, forward, side, height and gripSpacing.
  Spread is the radius of the shot group in yards. Variation scales and rolls
  the flash around its contact point. Kick is the upward receiver movement.
  The 128-piece limit allows 1–12 shots at 2–10 shots per second here.
- `view '[1.09,0.12,13.8]'` changes the orbit yaw, pitch and distance.
  `picture` samples the existing loop without resetting it. The optional
  delay is measured from the request. Use the full reel for final review.
- The client acknowledges a revision only after building the Studio design.
  Keep the live folder with the session. A revision can be replayed in a
  fresh window on the same build by piping the complete `draft-N.json` to
  `edit -`. Once changes become starter defaults, start from that starter
  to avoid applying relative moves twice. Editing
  the underlying design manually can diverge from the live draft. Restore
  the previous design before resuming so those edits aren't overwritten.
- `export` writes an isolated `live/entry-N.json` using BuildCreatorSpellEntry.
  The entry contains the editable design and compiled assets. It does not
  install a patch or publish a spell. Verify any runtime choreography
  separately on the intended client. New engine capabilities still require
  a build. Ordinary visual adjustments use the running editor.

## 12. Check your work

Use Windows, PowerShell 7.4 or newer (`pwsh`), the .NET 8 SDK and a
working client graphics setup. Run from the repo root. The client and
archive lab need a local `MSUIClient/client-config.json` with
`clientDataPath` pointing to installed game data. Use the example config
as a template only if the local file is missing. Never commit that file.

Capture itself needs no FFmpeg. For sheets and movies use FFmpeg on PATH,
set `$env:MSUI_FFMPEG` to the executable or install `imageio-ffmpeg`
in the Python environment. Movie cutting needs Python 3 and an FFmpeg
build with drawtext, libx264 and AAC. All output goes in ignored
`scratch/reel`. Use a new tag on every attempt to preserve earlier takes.

**1. Build.**

```powershell
dotnet build MSUIClient -c Release
```

**2. Capture.** Starters by name, separated by `|`. 24 frames is a second.

```powershell
.\tools\spell-studio-reel\run.ps1 -tag try -takes "Ossuary|Twister" -frames 168 -w 1920 -h 1080 -cam "1.6,0.18,12" -wait
```

Expect `[studio-probe] PASS` and 336 frames. On failure, read
`scratch/reel/try/stdout.log` and `stderr.log`. The probe requires exact
starter spelling and case. Use `-cam "1.65,0.16,7"` for melee (yaw,
pitch, distance). Use 24–600 frames per take. The default is 120.

**3. Look.** A contact sheet per take. Read the image.

```powershell
.\tools\spell-studio-reel\sheet.ps1 -tag try -width 320
.\tools\spell-studio-reel\sheet.ps1 -tag try -take 0 -from 40 -step 8 -cols 4 -rows 2 -crop '860:640:930:60' -width 400 -out try/close.jpg
```

With `-wait`, the runner writes names and frame counts to `reel.json`.
The sheet tool reads it automatically. Pass `-per 168` for an older
168-frame run without metadata. Both take and frame numbering start at
zero. `-from` skips the opening frames (36 frames for 1500 ms).
`-crop w:h:x:y` frames the target. Review the full cast at normal speed,
then isolate each stage. Find the weakest one. Could its opening or
consequence belong to almost any spell? In Windcut Kunai the answer was
yes even after the flight looked good. Rework that stage and recheck
both transitions. Use matching frames to compare the change. A polished
close-up of the main effect cannot establish the quality of the whole cast.

**4. Checks.** All must pass.

```powershell
dotnet build MSUIClient -c Debug
```

```powershell
dotnet run --project tools/spell-emitter-lab -- MSUIClient/client-config.json
```

```powershell
dotnet run --project tools/spell-emitter-lab -- --voice-check
```

```powershell
.\tools\spell-studio-reel\run.ps1 -mode 1 -tag wf -wait
```

```powershell
dotnet run --project tools/interface-wire-check -- --shared-docs-only
```

```powershell
dotnet run --project tools/interface-wire-check -- --imgui-policy-only
```

The lab prints the starter count and exits 0. The fourth reopens every
starter. Don't rebuild Release while a capture is running: each capture
copies the binaries when it starts.

**5. Film when requested.** This command cuts Ossuary from take 0 above.
The example uses a 1920 × 1080 capture. For your own film, copy the
shot list into scratch, match each name to its take and choose crop
origins in source pixels. Detail frame ranges exclude the end frame.

```powershell
python tools/spell-studio-reel/reel.py try 168 tools/spell-studio-reel/shots.example.json "My-spells"
```

Each clip is the cast at full speed, then a half-speed close-up of the
frames in `detail`. The film lands in `scratch/reel/video`.

**6. Clean up and write down.** Keep all films, copied sounds, sheets
and frames in ignored scratch. After review remove only disposable
captures from your run. Add the spell to the spellbook and record
what you built, checked and left unverified in the handoff.

## 13. Finish checklist

- [ ] Each stage in scope has a specific visual action, including those left to the artist.
- [ ] Reviewed the least developed stage on its own and refined any generic placeholder.
- [ ] Watched the complete action at playing speed, including transitions and clearance.
- [ ] Name is new. Enum and table entries are appended.
- [ ] At most 128 pieces per Sketch including hubs, hinges and the Hold clock.
- [ ] Reads from the side and from behind the caster.
- [ ] Captured and looked at, at least twice.
- [ ] Debug and Release build. Lab, voice check, workflow probe and both
      wire checks pass.
- [ ] Spellbook and handoff updated. Dumps deleted. Nothing committed.
