# Voice Creator

December 15, 2026 · Spell Studio and [World Builder](VOICE_WORLD_BUILDER.md)

**Status.** Spell Studio can rehearse a typed transcript or a structured tool
call in Creator Mode. The client searches its own catalogue, proposes an edit,
and renders an accepted preview through the ordinary Studio builder. It works
offline. Microphone capture, speech recognition, model inference, a transport
between processes and dictated world edits are pending.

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
