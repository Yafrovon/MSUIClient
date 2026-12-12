# Vision tagging brief: GROUND TEXTURES (World of Warcraft 1.12 terrain)

You describe the textures the terrain is painted with, so that a person can later say "paint a dirt road",
"make this snowy", "dark swamp mud here", "cobblestones for the square". You are given one batch.

## Inputs

- `scratch/model-tags/ground/batches/NN.facts.json`: keyed by texture index. Per texture: `sheet` (the picture it
  is on), `path` (its file - the folder is the zone it was made for, a strong hint), `averageColourRGB`,
  `chunksPainted` (how much of the world uses it), `asBaseLayer` (how often it is the bottom layer),
  `zonesUsedIn`.
- `scratch/model-tags/ground/sheets/<sheet>`: 12 textures in a 4 x 3 grid. Each tile shows ONE texture repeated
  1.5 times in each direction (so you can see how it tiles); its index is painted in yellow on black in the
  tile's top-left corner. These are flat ground textures seen from straight above.

## Output

Write ONE file: `scratch/model-tags/ground/batches/NN.tags.json`, a JSON object keyed by texture index (string),
one entry per texture in your batch:

```json
{
  "117": {
    "surface": "dirt",
    "words": ["dirt path", "trail", "bare earth"],
    "colour": ["warm brown", "tan patches"],
    "mood": "dry",
    "made": "natural",
    "detail": ["small pebbles", "wheel ruts"],
    "caption": "Dry brown packed dirt with small pebbles, the kind used for country paths.",
    "confidence": "high"
  }
}
```

- `surface`: exactly one of: grass, dirt, mud, sand, snow, ice, rock, gravel, cobblestone, paved stone, brick,
  wood planks, farmland, forest floor, leaves, moss, swamp, ash, lava rock, lava, cracked earth, roots, rubble,
  flowers, water bed, slime, bones, metal, carpet, other.
- `words`: 1-4 plain phrases a person would SAY to ask for this ground, most specific first.
- `colour`: 1-3 colour phrases.
- `mood`: exactly one of: lush, dry, dead, corrupted, frozen, scorched, wet, neutral.
- `made`: exactly one of: natural, man-made.
- `detail`: 0-4 short phrases for visible details (pebbles, cracks, grass tufts, flagstones, moss between stones).
- `caption`: one sentence, plain words. No file names.
- `confidence`: high, medium or low. `note`: optional (for example: "looks like a road edge blend, not a full
  surface").

Work through the whole batch: read the facts file, read each sheet with the Read tool, tag every texture. Write the
file with the Write tool (valid JSON, UTF-8). Do not edit any other file, run no builds, no git. When done, reply
with: entries written, how many low confidence.
