# Vision tagging brief: building INTERIORS (World of Warcraft 1.12)

You describe what the INSIDE of a building is, so that a person can later ask for "an inn with the bar set up",
"an empty barracks", "a cave with a campfire". You are given one batch.

## Inputs

- `scratch/model-tags/inside/batches/NN.facts.json`: keyed by sheet id `<census index>-<set>`. Per sheet: `index`,
  `path`, `furnishingSet` (the furnishing set shown: `Set_$DefaultGlobal` is the always-on default, others are
  named variants of the SAME shell such as set_Inn, set_Barracks, set_Abandoned), `allFurnishingSets`,
  `roomsYards` (sizes of the interior rooms), `blizzardNames`, `sizeYards`, `zonesUsedIn`.
- `scratch/model-tags/inside/sheets/<sheet id>.jpg`: four views in a 2x2 grid, taken from ONE standing point in
  the middle of the largest room, looking in four directions (0, 90, 180, 270 degrees).

## What the picture shows

The camera stands inside the building at eye height. Windows and open doors look out onto black (there is no
world outside) or onto a pale desert ground: that is not part of the building. A small robed figure with purple
shoulder armour may fill part of a view: it is the camera's own character, ignore it. If all four views are black,
solid colour, or clearly OUTSIDE the building or stuck inside a wall, say so: write the entry with
`confidence: "low"` and `usable: false`.

## Output

Write ONE file: `scratch/model-tags/inside/batches/NN.tags.json`, a JSON object keyed by sheet id, one entry per
sheet in your batch:

```json
{
  "5846-0": {
    "usable": true,
    "function": ["inn", "tavern", "common room"],
    "furnishings": ["bar counter", "tables and chairs", "fireplace", "staircase", "barrels"],
    "furnished": "furnished",
    "look": ["timber beams", "plaster walls", "plank floor"],
    "caption": "A warm inn common room with a bar, tables, a fireplace and stairs to an upper floor.",
    "confidence": "high",
    "note": "optional"
  }
}
```

- `function`: 1-4 plain nouns for what the room is used as, from what you SEE (inn, tavern, bedroom, kitchen,
  smithy, forge, stable, barn, chapel, town hall, barracks, shop, bank, library, mage tower room, prison, cellar,
  mine tunnel, cave, crypt, tomb, throne room, empty room ...). The furnishing set name is a strong hint.
- `furnishings`: 0-8 things you can see (bar counter, beds, anvil, bookshelves, crates, cobwebs, rubble ...).
- `furnished`: exactly one of: furnished, sparse, empty, wrecked.
- `look`: 1-3 short phrases for walls, floor, light.
- `caption`: one sentence, plain words. No file names.
- `confidence`: high, medium or low. `usable`: true or false. `note`: optional.

Work through the whole batch: read the facts file, read each sheet with the Read tool, write the file with the
Write tool (valid JSON, UTF-8). Do not edit any other file, run no builds, no git. When done, reply with: entries
written, how many unusable, how many low confidence.
