# Voice Creator

December 15, 2026 · Spell Studio and [World Builder](VOICE_WORLD_BUILDER.md)

**Status.** Spell Studio can rehearse a typed transcript or a structured tool
call in Creator Mode. The client searches its own catalogue, proposes an edit,
and renders an accepted preview through the ordinary Studio builder. It works
offline. The [Model panel](#model-panel) supports typed prompts and visual
review directly in Studio. The [external runner](#local-visual-design-runner)
uses a separate catalogue-based workflow. Voice is still a local rehearsal
without microphone capture or speech recognition.

## Model panel

Open **Creator → Spells → Spell Studio → Model → Configure**. The first
visit opens settings. Use an OpenAI-compatible API base URL including the
version prefix, for example `http://127.0.0.1:8080/v1`. The client appends
`/chat/completions`. Loopback HTTP, HTTPS and the keyless HomeAI address below are supported. Set the exact
model ID. Leave authentication blank for an open local server, or enter
the name of an environment variable or the path to a single-line bearer
key file. Use only a trusted endpoint. The client sends the key to it
with each request, including connection tests. Redirects are disabled.

**Test connection** asks for a short text response in text mode. With
**Vision review** enabled, it checks five randomly ordered colors sent as
a JPEG. A wrong answer fails the check even if the server accepts images.
**Save settings**
writes `local-model.json` beside `settings.json` (or the file selected by
`MSUI_SETTINGS_PATH`). It is git-ignored and stores the key reference.
Only enable **Request thinking off** on compatible servers. The server
needs to return a non-streaming chat completion with JSON in the message
content. Start the server and load a model separately.

For HomeAI, load **Qwen4 35B-A3B Vision (Q8_0)** in the HomeAI switcher.
Select **Use HomeAI (Qwen4 Vision)** in Configure, test, then save. The preset
uses `http://192.168.0.201:5300/v1` and `qwen4-35b-a3b-vision`, clears key
references and requests thinking off. Prompts and review images travel over
plain HTTP on the trusted LAN. The client never starts or switches the engine.
The llama.cpp profile uses the Q8_0 weights with the matching ggml-org
`mmproj-Qwen4-35B-A3B-Q8_0.gguf` via `--mmproj`. The separate Strata
profile has no projector configured.

For Relay use the **Vision · Spell Studio · 128K** profile,
`http://127.0.0.1:18640/v1` and `loaded-model`. The key stays in Ubuntu.
There is no Python, Relay or WSL dependency in the client.

1. Type a brief. **Create spell** requests an original recipe. The model
   chooses unit missile, ground missile, direct strike, heal or ward.
   The supported vocabulary is in `Creator/ModelSpell.cs`. The client
   validates the fields, chooses legal donors and builds native Sketches.
   Enable **Build projectiles from shapes** for a missile test without the
   starter catalogue. The model picks the placement, motion, colours and
   geometry of the charge, projectile and impact, including optional detail
   layers. **Connect hands to charging shapes** is opt-in. The client supplies
   the animation routines, trails, hand effects
   and legal game data. Each outgoing path emits a separate projectile,
   independent of how many shapes combine during the charge.
2. With **Vision review** enabled the configured endpoint receives a JPEG
   sheet of twelve game frames before ImGui is drawn. The middle two pictures
   in each row are close-ups. First the model describes
   the charge, flight and impact without the brief or name. Then it compares
   the pictures, timing and design facts to the request, checks the name
   and flags disconnected effects. A KEEP verdict can end the loop early.
   The next design request includes the review, sheet, brief and recipe.
   Each revision plays on stage. Text only builds one take with no screenshots.
   The panel retains up to four takes in RAM. **Takes** limits attempts per
   request. A fifth replaces the oldest unselected take. Review is advisory. Overlapping
   shapes can make counts ambiguous and scenery can confuse the reviewer.
3. **Stop** cancels the client request. A backend may finish processing.
   Select a take to replay it or type another instruction to refine it.
   **Back** and **Discard** return to the previous design. Late responses
   cannot overwrite a changed document. No model call saves or publishes.
4. **Copy recipe** copies compact JSON. Paste it in the prompt box and press
   **Preview recipe** to reconstruct it offline without a model request.
   **Keep draft** opens Finish. **Save to session** is the normal explicit
   write to `spell-session.json`. Studio keeps no automatic image archive.

### Refining a single part

Select a shape-based take, then choose **Charge**, **Flight** or **Impact**.
Describe the change in ordinary language and press **Refine selected take**.
For example, “Let the fire move under the surface. Keep some of the dark
red visible.” Each take remembers the brief and follow-ups for that branch.
Selecting an older take starts from its own history. Choose **Whole spell**
to change the name, delivery, school or shared launch position.

**Limit changes further** selects one or more actions within the phase.
For example **Inside** leaves travel and timing untouched. Clear the
selection to allow the entire phase. The same action map drives the menu,
model guidance and validation. A single charging shape can grow at its fixed
release point. Multiple shapes can grow in place before starting to travel.

An individual edit sends that phase's settings and four preview frames,
the player's requests, the name and a short read-only description of the
adjacent stage's material, shape, size and palette. An extra effect with
a saturated hue far outside that palette triggers a continuity warning.
The model can explain an intentional change. The hue check is advisory,
and does not detect every change in perceived colour, scale or meaning.
An impact can continue the arriving shape and animation as it expands or
collapses. **Impact → Light waves** controls the release independently.
Zero keeps the original ending. One to four waves hold a luminous core
and send translucent spheres outward in sequence. For an implosion the
core peaks as the incoming shell finishes shrinking. The last review
frame follows the final wave. Check volume from a second angle before
approving a design. Inspect the curvature, nearby objects and where the
surface meets the ground. Reserve flat layers for intentional surface marks
and supporting light such as flares. Imported recipes use a fresh local capture before the first
visual edit. With vision off, only text is sent.
The response is a list of changes. Fields outside the selection are rejected.
Colour, shape, rotation and size can differ between stages. The client plays
the whole result to show how the transitions look. A change to cast duration
or missile speed naturally shifts the start time of later phases. Imported
recipes have no saved pictures or chat history. Keep or discard ends the conversation.

### Sphere study 001

[Captured Sun](../MSUIClient/Data/SpellComponents/captured-sun.json) is a working
component. It contains appearance values, their intended effects and feedback
from the trials. The example is embedded in the client. A matching solar
request gets the values and their meanings as an optional starting point.
Changes to that file take effect after a rebuild. The client does not train
the model or add recordings to this file automatically.

Use **Charge** or **Flight** and **Limit changes further** for comparisons.
**White core** sets the average seconds per pulse (zero turns it off).
`pulseStrength` scales the white centre from 0.05 to 1. Its square scales
the wider glow, so reducing the peak leaves more detail near the edge.
`pulseVariation` varies the interval and peak together from 0 (regular)
to 1 (most uneven). Both layers share one rhythm. **Surface plasma**
selects Crawl, Stream or None. **Core particles** controls an independent
radial emitter and defaults to zero. Set only one control at a time when
checking how its value changes what a viewer perceives. A saved recipe pasted
into **Preview recipe** reproduces the selected settings offline.

**Dark patches** is independent of the light controls. The recipe value
`marks` accepts `None`, `Spots` or `Crust` on a sphere. Spots recess the
surface and soften the shadow toward its rim. Crust shades a curved layer
with fractured islands. `markOpacity` sets their opacity multiplier from
0.05 to 1. With Spots, raising `spotVariation` from 0 to 1 lets three groups
of shadows soften and deepen independently. The same recipe always gives
the same timing. Compare both against None with the same camera and at the same
point in the pulse. The two treatments remain unapproved study options.

Under **Solar light and loops**, `outerVariation` controls how far the two
outer currents and each plasma arch fade independently. Zero retains their
original steady opacity and flowing texture. At 1 an arch can fade away
completely. This setting leaves the white pulse, the surface strands and
the recessed shadows on their own schedules.

`outerFlow` controls deformation separately, from 0 (rigid) to 1 (full
motion). The two orange surfaces lift and twist locally. The plasma arches
bend more at their crowns than at their roots. In Charge or Flight, set
`spin` and `outerVariation` to zero to isolate this motion from rotation
and fading. The writer bakes the motion into weighted child bones in the
M2. In a crowded cast, the available bone budget goes to the outer surfaces
first and arches second. Parts without room for two bones stay rigid.

`outerRadius` moves the orange layers and the arch bases radially. The
range is 0.65 to 1.3, with 1 preserving the original distance. When the
orange edge reaches too far, adjust the radius independently of the flow
strength, timing, opacity and overall sphere size.

For a reproducible offline client QA run, configure the local endpoint first,
build Release and use PowerShell 7.4+ with a fresh tag. This diagnostic
explicitly persists the brief, recipes, reviews, frames, private client copy
and standalone draft in `scratch/reel/<tag>`. Clean up the run after review.
Passing a compact recipe as the brief exercises discard and reopen locally.
Use `-cam '1.46,0.87,14.4'` to see the saved replay from above. The
model's review frames still use the standard camera.
Use `-sculpt` for the shape tools or `-modelTakes 1` for a single attempt.
For a two-step visual test use `-awaitRefine`. After the first take, write
`{"phase":"Charge","brief":"Make the centre darker."}` to `refine.json`
in the run directory within five minutes. The probe clicks the selected
phase and checks the other two Sketch documents for exact equality.
The probe keeps the last draft for inspection even if its review says REVISE.
PASS confirms the Workshop workflow and reopening, not artistic quality.

```powershell
./tools/spell-studio-reel/run.ps1 -mode model -tag model-check -brief "A falling star splashes into a pool of light" -wait
```

## Try it in the client

Open **Spell Studio → Voice**. Start on an empty stage for this example.
Type one line or choose an example. The panel shows the proposed recipe,
its source and up to five alternatives. Expand **Tool call** to see the exact
request. Picking a different match changes the proposed base. Typing again
clears that override. **Preview** applies the proposal to the working design.
**Clear** discards the unsent text. **Back** exits the rehearsal and clears it.

| Say or type | Expected result after Preview or Send |
| --- | --- |
| A giant sword that grows as my character swings it towards the enemy | Dawnbreaker, Huge. The hand attachment, growth and reach come from the swing animation. |
| Make it icy, swing horizontally and shatter on impact | Same blade and size, Glacier palette, Sweep motion and Shatter impact together. |
| Use the impact from Fimbulvetr | Only the impact layer changes to Glacier, the breaking ice crown. |
| Undo that | Restore Shatter in one undo. |
| Four bolts of lightning with crackle on impact | A discharge with four strands and Crackle. |
| Cyan rain rising from the ground to heal an ally | Mending rain with Upwell. |

The first preview creates the initial design. Undo starts with the first
**change** to that design. Replacing its starter keeps the open design's name
and history but replaces its recipe, including the underlying rule template.
Omit the starter to refine a design in place. Studio blocks regeneration of
a draft with advanced edits outside its guided controls. Saving and publishing
remain manual.

The rehearsal uses a small English keyword matcher. It can miss a clause or
pick a plausible but unintended recipe. Review the proposal before accepting.
A rejected structured call leaves the typed text available to correct.
“Twice as thick” chooses the nearest allowed **overall size**, capped at Huge.
Independent thickness, arbitrary new geometry and custom growth curves are
open capabilities. The preview summary shows the resulting size.

## How a spoken turn should work

These are the intended controls once capture is connected.

1. **Start** explicitly opens a listening session in the focused Creator editor.
   Show an unmistakable microphone state, live words and current matches.
   A small companion process owns capture and transcription. The client owns
   editor state. Spell Studio and World Builder will have separate tool sets.
2. **While speaking**, replace the current hypothesis on each new revision.
   Pauses mean the creator is thinking. Keep the text. Refresh local matches
   immediately. Debounce optional read-only model lookups and discard stale
   results. “Fire … actually ice” should produce one ice edit.
3. **Send** or configurable **Space** marks the last audio sample for this
   request. Ignore key repeat, empty turns and shortcuts outside voice focus.
   Leave Space alone while typing or controlling the game. Ask the recognizer
   for its final correction through that sample. Freeze those words exactly
   once. Audio after the boundary belongs to the next buffer. Listening stays
   on. The typed rehearsal uses the Preview or Send button today.
4. **Resolve** against the current editor context. The proposed local model
   is Qwen4 35B-A3B in non-thinking mode. The host, runtime, chat template,
   speech recognizer and actual tool calling behaviour still need testing.
   Supply the few relevant matches and tool descriptions. Ask for more data
   only as needed. A model may request validation and repair an invalid call.
   Only the client may apply an accepted proposal.
5. **Preview** one complete edit and replay it. A single Undo restores the
   previous design. For ambiguity that changes the spell's identity or rules,
   show alternatives. For a missing capability, explain the gap and let the
   creator choose whether to try the closest supported effect.
6. **Escape** cancels the pending turn. **Stop** releases the mic and retains
   unsent text for review. Neither submits. Leaving Creator ends capture,
   invalidates outstanding responses and clears the rehearsal. A spoken
   “Astra, build it” is a possible later alternative to pressing Send.

### Boundaries for the future adapter

- Tag messages with a session, editor, tool version, turn, revision and
  design ID/version. The client assigns these. Bind replies to that snapshot.
  Serialize edits. If the user changes the design or switches editors while
  the model is working, reject the stale proposal and offer to retry.
- Before Send, expose only read operations. After Send allow one accepted
  action for that turn. Duplicated responses must be harmless. A timeout
  keeps the draft and restores the words for review without losing newer input.
- Today `VoiceDraft` tracks active state, turn ID and monotonically increasing
  revisions. It accepts replacement text up to 1,024 characters and rejects
  stale revisions. The synchronous UI uses this to clear a successful turn.
  Audio cutoffs, queued responses and cross-process version checks are future work.
- Keep audio local. Leave transcript recording off by default. Use timings,
  result codes and the selected catalogue IDs for diagnostics. Allow the
  creator to deliberately save examples of missing vocabulary for later work.
- Keep the model away from source files, shell commands, credentials and
  server operations. World edits must use the existing audited World Builder
  operations and grouped undo described in the world plan.

## Vocabulary and tools available today

`StudioVoiceLaw` generates the index from all 240 starter recipes including
the class signatures, Basics, 20 Tomes, three Charged rays, 84 Volleys,
sixteen sculpted signatures and forty Arsenal spells. For an offline
authoring lookup, use `dotnet run --project tools/spell-emitter-lab -- --studio-reference "Ossuary"`.
It reads the same search index and reports constructor fields and piece
counts. This is a developer tool. The nine voice tool contracts stay unchanged.
The class recipes include Iron resolve for a body shell, Rime spindle for
a swirl into a Frostbolt and Hollow breath for a shadow gather into Drain Life.
Try “six beams curve up from my hands and converge” for Sixfold dawn or
“throw the whole sun overhead” for Sun bearer. Radius is part of the chosen
recipe and remains adjustable in Sequence. Try
“Swirling flames charge an overhead plasma globe then fire a laser” to
select Cinder zenith. The index combines starter names,
descriptions, class/spec, book, FE8 inspiration, delivery, form, motion,
palette, gather, impact and hand-authored aliases. “Lightning” selects Live
wire. “FE8 Lightning” names the Light tome Daybreak. A swing and a projectile
may share a colour or impact while supporting different motions.

A phrase like “growing sword” retrieves the hand-to-target swing. Its recipe
already knows how to animate. The model can ask what can change, then request
one edit. It should preserve every field the creator didn't mention.

| Tool | Arguments and behaviour |
| --- | --- |
| `get_context` | Empty object. Return the current guided recipe summary and controls, if present. Actor, target, equipment and editor revision are future context. |
| `search_spells` | `query` returns up to five matching cards with names, cues and attribution. |
| `inspect_spell` | Optional exact `starter`. Read delivery, cast duration, source, follow-up, attachment and available controls. |
| `get_capabilities` | Optional exact `starter`. List valid field values for this recipe. |
| `validate_spell` | Check a proposed starter and/or changes. Return a summary or a reason for rejection. |
| `preview_spell` | Same arguments. Produce a proposal for the client to build. |
| `replay`, `undo`, `redo` | Empty object. Request playback or one ordinary history operation. |

The tool envelope takes an exact name and an arguments object with unique
string values. The dispatcher limits input to 4,096 characters. Example calls,
one per line, for creating and then refining a spell follow.

```jsonl
{"name":"search_spells","arguments":{"query":"growing sword"}}
{"name":"get_capabilities","arguments":{"starter":"Dawnbreaker"}}
{"name":"preview_spell","arguments":{"starter":"Dawnbreaker","size":"Huge"}}
{"name":"validate_spell","arguments":{"colour":"Glacier","motion":"Sweep","impact":"Shatter"}}
{"name":"preview_spell","arguments":{"colour":"Glacier","motion":"Sweep","impact":"Shatter"}}
{"name":"undo","arguments":{}}
```

`SpellVoiceTools.Definitions()` emits function schemas with the union of
available options. Always narrow them with the recipe's capabilities.
The editable fields are `colour`, `size`, `motion`, `form`, `gather`, `impact`,
`shake` and `strands`. A timed cast can gather. A swing can sweep or come
down overhead. A routed projectile can change form and route. Unsupported
keys, combinations and raw damage edits reject the entire tool call.
`SpellStudioLaw.Supported` and the normal Studio builder remain authoritative.

## Repeatable checks and next steps

From the repository root, the first three commands require no game archives,
GPU, model or microphone. The interactive lab advances an in-memory recipe
per line and writes JSON responses. It never renders a spell.

```powershell
dotnet run --project tools/spell-emitter-lab -- --voice-check
dotnet run --project tools/spell-emitter-lab -- --voice-tools
dotnet run --project tools/spell-emitter-lab -- --voice
```

For the full archive lab, set `LAB_STUDIO_WORDS` to a new scratch JSON path
and supply `MSUIClient/client-config.json` as its argument. The resulting
vocabulary is for inspection and adapter development. The client builds its
index from tracked code. Run the isolated offline Creator with
`MSUI_STUDIO_PROBE=voice` to check read-only suggestions, the actual growing
blade, one multi-field edit, rejection without mutation, Undo and Redo.

Next, drive the same calls through a simulated asynchronous session with
late replies, cancellation and manual edits. Then connect the local service
and replay the typed examples through its actual tool format. Add capture
and cutoff tests with corrections, long pauses and two back-to-back requests.
Measure recognition finalization, model time, tool round trips and first frame
separately. Report median and p95 Send-to-visible-preview latency for warm and
cold runs. Under two seconds warm is a design target, still unmeasured.

## Local visual design runner

On Nico's Windows machine, load **Vision · Spell Studio · 128K** in
[Relay](http://127.0.0.1:18640/). Wait for Ready. Open
`QwenTests\Spell Studio.cmd` beside the MSUIClient checkout and press N.
The runner never starts a model. From the MSUIClient root, the equivalent
commands are

```powershell
dotnet build MSUIClient -c Release
dotnet build tools/spell-emitter-lab -c Release
python -B tools/spell-studio-reel/design.py "An icy phoenix dives onto one enemy" --starter Moonstorm --passes 2
python -B tools/spell-studio-reel/design.py --list
python -B tools/spell-studio-reel/design.py --storage
```

Requires Windows Python 3.12 with Pillow, PowerShell 7.4+, the configured
client game data and Nico's Ubuntu-24.04 Relay. Omit the starter for
catalogue search. The default is two takes, with a range of one to five.
The driver checks randomized colour squares, asks for a recipe, validates it
through the lab and runs an offline client. Qwen receives nine timestamped
frames as JPEG pixels over loopback. It critiques those frames without the
brief before seeing the goal again for revision. It picks a winner from a
comparison of the rendered takes. A selected draft still needs human review.
The model can change supported recipe fields. This runner gives it no shell,
desktop, filesystem tools or publish action.

### Storage and cleanup

All run artifacts live under `../QwenTests/SpellStudio/spell-*`. Read
`result.json` for the selection and `comparison.jpg` for the visual summary
of multi-take runs. Each take keeps its request, review, contact sheet and
standalone session. For an interactive preview, paste the selected
`request.json` into Spell Studio → Voice and press Preview. Do not overwrite
the player's session. The standalone `--check` replaces its two check files
at the output root. The empty `studio.lock` file prevents concurrent writes.

Before each render the runner checks for 256 MiB of headroom within a
1 GiB Windows folder budget and on disk. This is a preflight check, not an
OS quota. The private client copy, raw frames and logs in `take-N/render`
are removed on completion or handled failure. An interrupted run may still
contain them. Use F to open the folder, S to inspect shared WSL storage,
or D and the exact folder name to permanently delete a run after confirmation.
The CLI equivalent `--delete RUN` takes the exact name from `--list` and
deletes immediately. Older runs stay until you remove them.

WSL stores shared model weights, a reusable vision projector, temporary image
encodings and Relay data outside this budget. The storage report includes
these separately. Use Relay's Unload model button to end the engine session.
