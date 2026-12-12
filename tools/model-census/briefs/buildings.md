# Vision tagging brief (World of Warcraft 1.12 building models)

You tag building models so that a person can later ask for them in plain speech ("a small abandoned human
farmhouse", "an orc watchtower"). You are given one batch.

## Inputs

- `scratch/model-tags/batches/NN.facts.json`: the models of your batch, keyed by census index. Per model: MPQ
  `path`, `sizeYards` [x, y, height], `hasInterior`, `doorwaysOrOpenings`, `furnishingSets`, `blizzardNames`,
  `stockPlacements`, `zonesUsedIn` (zone -> count).
- `scratch/model-tags/sheets/<index>.jpg`: one image per model with TWO views side by side (opposite corners).

## What is in the picture and what is NOT the model

The model stands on a pale cracked desert flat. NOT part of the model, ignore them: the desert ground, the red rock
mesas and stone pillars in the background, the sky, the sea on the horizon, any scorpion, basilisk, bone pile,
vulture or other creature, their round shadows, and the small robed humanoid figure with purple shoulder armour
standing in the foreground. That figure is about 2 yards tall: use it only to judge scale.

If the model is not visible at all, or is cut off so badly you cannot tell what it is, still write an entry with
`confidence: "low"` and say so in `note`. Never invent details you cannot see.

## Output

Write ONE file: `scratch/model-tags/batches/NN.tags.json` (same NN as your facts file), a JSON object keyed by
census index (string) with one entry per model in your batch, every model included:

```json
{
  "5857": {
    "function": ["farmhouse", "house", "cottage"],
    "race": "human",
    "condition": "intact",
    "size": "small",
    "look": ["white plaster and timber frame", "blue slate roof"],
    "features": ["red brick chimney", "stone foundation", "dormer", "front steps", "lit window"],
    "caption": "A small human farmhouse: timber frame, blue slate roof, red brick chimney on a stone foundation.",
    "confidence": "high",
    "note": "optional: anything a human reviewer should double-check"
  }
}
```

Field rules:

- `function`: 1-4 plain nouns a player would say, most specific first (inn, tavern, farmhouse, barn, stable,
  blacksmith, lumber mill, chapel, town hall, house, hut, tent, watchtower, guard tower, mage tower, wall section,
  gate, bridge, dock, pier, shipwreck, ruin, shrine, moonwell, mine entrance, cave entrance, crypt, tomb, barracks,
  windmill, well, platform, stairs, statue, altar, burrow, den, tree house ...). Use what you SEE first; the file
  name and Blizzard's names are strong hints, not proof.
- `race`: exactly one of: human, dwarf, gnome, night elf, orc, troll, tauren, undead, goblin, ogre, centaur,
  quilboar, furbolg, gnoll, kobold, murloc, naga, dragonkin, qiraji, silithid, titan, high elf, draenei, pirate, natural
  (caves, dens, rock), neutral (unclear or generic).
- `condition`: exactly one of: intact, weathered, abandoned, ruined, burnt, under construction.
- `size`: exactly one of: tiny, small, medium, large, huge. Judge from `sizeYards`: longest horizontal side
  under 8 = tiny, 8-20 = small, 20-40 = medium, 40-80 = large, over 80 = huge.
- `look`: 1-4 short phrases for materials and colours (walls, roof).
- `features`: 0-6 short phrases for distinctive parts you can see (chimney, steeple, porch, stilts, tusks, banner...).
- `caption`: one sentence, plain words, what a person would see. No file names.
- `confidence`: high (clear view, sure of function and race), medium (some doubt), low (guessing or poor view).
- `note`: optional. Use it when the picture and the file name disagree, or the view is poor.

Many models are the same shell re-skinned per zone (Elwynn / Duskwood / Redridge / Westfall ...). Still write
every entry; describe the skin's colours and condition as you see them for each.

Work through the whole batch: read the facts file, then read each sheet image with the Read tool and decide
its tags. Write the file with the Write tool (valid JSON, UTF-8). Do not edit any other file. When done, reply
with: how many entries you wrote, how many are low confidence, and the indexes whose picture was unusable.
