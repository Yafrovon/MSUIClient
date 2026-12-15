# Spell Workshop handoff · December 14, 2026

## Resume here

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
