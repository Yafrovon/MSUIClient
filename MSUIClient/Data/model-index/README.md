# Model index

What every building (WMO) and world prop (M2) of the stock game is, in words a person would use.
Design: `shared_docs/VOICE_WORLD_BUILDER.md` §4.5. Every file is keyed by the model's MPQ path and sorted by it.

| file | who writes it | how |
|---|---|---|
| `census.json` | generated | `dotnet run -c Release --project tools/model-census` - measured size, interior, doorways, furnishing sets, Blizzard's names, and where the stock world places the model. Never hand-edit. |
| `agent-tags.json` | generated | a vision pass over rendered images; `python tools/model-census/merge-agent-tags.py <batch files>` merges its results. Safe to regenerate. |
| `interior-tags.json` | generated | the same vision pass, standing INSIDE each building, once per furnishing set; `merge-agent-tags.py --interiors <batch files>`. Keyed by building path, then by furnishing set name. |
| `ground.json` | generated | `dotnet run -c Release --project tools/model-census -- --ground` - every terrain texture the stock world paints: size, average colour, how many chunks use it, in which zones. Never hand-edit. |
| `ground-tags.json` | generated | the vision pass over the ground textures; `merge-agent-tags.py --ground <batch files>`. Keyed by texture path. |
| `owner-tags.json` | the owner | Creator Mode → Tags. The owner's own words, verbatim (`said`), and a verdict (`confirmed` / `junk`). Only the tagging station writes it; nothing automated rewrites it. |

`agent-tags.json` entry: `function[]`, `race`, `condition`, `size`, `look[]`, `features[]`, `caption`, `confidence`
(`high` / `medium` / `low`), optional `note`, `source`.

`interior-tags.json` entry (per furnishing set): `usable`, `function[]`, `furnishings[]`, `furnished`
(`furnished` / `sparse` / `empty` / `wrecked`), `look[]`, `caption`, `confidence`, optional `note`.
`ground-tags.json` entry: `surface`, `words[]`, `colour[]`, `mood`, `made`, `detail[]`, `caption`, `confidence`.

The pictures the vision pass reads are rendered by the tagging station from World Builder scripts and are thrown
away after tagging. The scripts come from `tools/model-census/`: `family-script.py` (props in numbered rows of the
same folder and scale), `redo-props.py` (a second pass over rows that came back untagged, unsure or badly framed),
`ground-sheets.py` (ground textures as numbered contact sheets) and `sheets.py` (shots into one sheet per model).
`run-stage.sh` renders one stage in a hidden client, and `briefs/` holds the instructions given to the vision agents.
The full how-to and the current state are in `shared_docs/VOICE_WORLD_BUILDER.md` §0.

Spoken input reaches the station as text lines in `scratch/model-tags/inbox.txt` (git-ignored, transient). Audio is
not stored.
