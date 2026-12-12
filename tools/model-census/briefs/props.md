# Vision tagging brief: PROPS (World of Warcraft 1.12 world objects, .m2)

You tag props so that a person can later ask for them in plain speech ("a barrel", "a dead pine", "an orc
banner", "a street lamp"). You are given one batch of FAMILY ROWS.

## Inputs

- `scratch/model-tags/<stage>/batches/NN.facts.json`: the rows of your batch, keyed by row id. Per row: `folder`
  (the race or zone folder the props come from) and `members`: `number` (the number painted in the picture),
  `index` (census index - your output key), `file`, `sizeYards` (three extents, axis order unknown),
  `stockPlacements`, `zonesUsedIn`.
- `scratch/model-tags/<stage>/sheets/<row id>.jpg`: ONE picture of the whole row.

## What the picture shows

Black background, a pale cracked desert ground disc. The props stand in a row from left to right. In front of each
prop, on the ground, is its NUMBER in yellow on a black tag (1, 2, 3 ... left to right). At the far left stands a
small robed humanoid figure with purple shoulder armour: it is about 2 yards tall, it is NOT a prop, use it only for
scale. The ground and the black background are not part of any prop.

The number tags can sit a little off to one side of their prop: the ORDER left to right is what counts (member 1 is
the first prop right of the figure, and so on). Rows hold at most 6 props.

A prop may be missing from the picture (nothing above its number), invisible (an effect or a light with no solid
shape), or too small to read. Then still write its entry with `confidence: "low"` and say what happened in `note`.
Never invent details you cannot see; the file name is a strong hint for the function, not proof.

## Output

Write ONE file: `scratch/model-tags/<stage>/batches/NN.tags.json`, a JSON object keyed by CENSUS INDEX (the member's
`index`, as a string), one entry per member of every row in your batch:

```json
{
  "700": {
    "function": ["barrel", "cask"],
    "race": "human",
    "condition": "intact",
    "size": "tiny",
    "look": ["weathered wood staves", "iron hoops"],
    "features": ["standing upright", "open top"],
    "caption": "A wooden barrel with iron hoops, standing upright.",
    "confidence": "high"
  }
}
```

- `function`: 1-4 plain nouns a player would say, most specific first (barrel, crate, sack, haystack, cart, wagon,
  fence, fence post, gate, lamp post, lantern, torch, brazier, campfire, sign, signpost, banner, flag, statue,
  fountain, well, bench, table, chair, bed, bookshelf, anvil, forge, tent, tree, pine tree, dead tree, stump, log,
  bush, shrub, fern, flower, mushroom, vine, grass tuft, rock, boulder, cliff rock, crystal, bones, skeleton,
  skull, totem, altar, gravestone, coffin, cage, weapon rack, boat, shipwreck piece, bridge piece, rubble, pillar,
  ruin piece, waterfall, smoke, fire, light beam ...).
- `race`: exactly one of: human, dwarf, gnome, night elf, orc, troll, tauren, undead, goblin, ogre, centaur,
  quilboar, furbolg, gnoll, kobold, murloc, naga, dragonkin, qiraji, silithid, titan, high elf, draenei, pirate,
  natural (plants, rocks, bones, water, fire), neutral (man-made but no clear maker).
- `condition`: exactly one of: intact, weathered, abandoned, ruined, burnt, under construction, dead (plants),
  living (plants).
- `size`: exactly one of: tiny, small, medium, large, huge - longest of `sizeYards`: under 2 = tiny, 2-6 = small,
  6-15 = medium, 15-40 = large, over 40 = huge.
- `look`: 1-3 short phrases for materials and colours.
- `features`: 0-4 short phrases for distinctive visible parts.
- `caption`: one short sentence, plain words. No file names.
- `confidence`: high, medium or low. `note`: optional, when picture and file name disagree or the view is poor.

Work through the whole batch: read the facts file, then read each row picture with the Read tool and tag every
member. Write the file with the Write tool (valid JSON, UTF-8). Do not edit any other file, run no builds, no git.
When done, reply with: how many entries you wrote, how many are low confidence, and the row ids whose picture was
unusable.

## Second pass

This is a second pass over rows whose first picture was poor. `earlierGuess` in the facts is the caption a first
pass wrote from a bad picture (or null): ignore it unless the new picture agrees. Invisible effects (sounds, light,
fog, collision helpers) stay low confidence: say `invisible effect` in `note`.
