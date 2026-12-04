# Horse art: Blender build scripts

Every model is generated from scratch by a Python script (Blender 5.2, `bpy`). Re-running
a script wipes the open file, rebuilds the asset deterministically (fixed seeds) and writes:

| Output | Where |
|---|---|
| FBX for Unity | `Unity/Assets/_Project/Art/Models/<asset>.fbx` |
| Blender source | `Art/Source/<asset>.blend` |
| Preview (camera from above at 60°, in-game light) | `Art/Source/<asset>_preview.png` |

## Running

```bash
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P Art/Scripts/build_all.py
```

```bash
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P Art/Scripts/SM_Tile_Mimic.py -- --theme crypt
```

Options after `--`: `--theme dungeon|crypt|frost`, `--no-render`, `--no-export`, `--no-save`
(the `HORSE_THEME` environment variable also sets the theme). A script can also be opened
in Blender's Text Editor and run with **Run Script**.

Check the exports (re-imports every FBX, exit code 1 on failure):

```bash
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup -P Art/Scripts/check_exports.py
```

## Assets

| Script | Objects in the FBX | Tris | Budget |
|---|---|---|---|
| `SM_Tile_Floor.py` | `SM_Tile_Floor_00` whole, soft chips only, single material: the main tile (~70% of the floor); rarer cracked `_01` worn corner, `_02` split, `_03` shattered (one FBX each) | 240 / 210 / 240 / 316 | 200–500 |
| `SM_Tile_Rune.py` | `SM_Tile_Rune` (plate) → `SM_Tile_Rune_Glyph` (raised rune, own mesh + `M_Rune`) | 188 + 112 | 200–500 |
| `SM_Tile_Mimic.py` | `SM_Tile_Mimic` (frame + throat + one amber eye) → `_JawFar`, `_JawNear`; take `A_Mimic_Bite` | 1600 | 1–2k |
| `SM_Wall.py` | `SM_Wall`: 1 m modular segment, 1.6 m tall, tiles seamlessly in X | 782 | ≤ 1k |
| `SM_Torch.py` | `SM_Torch` (gold sconce) → `SM_Torch_Flame` (cold turquoise round a white core, pivot at the flame base) | 318 + 172 | ≤ 1k |
| `SM_Knight.py` | `SM_Knight` (empty root) → `SM_Knight_Body` (whole piece); take `A_Knight_Land` | 3344 | 3–5k |
| `SM_Column.py` | `SM_Column`: hall pillar, square chamfered shaft, gold bands, turquoise glow slits, 2.45 m | 850 | ≤ 1k |
| `SM_Bridge_Edge.py` | `SM_Bridge_Edge`: 1 m bridge edge, stone parapet (curb + merlon), rock drop to -1.6 m | 408 | ≤ 1k |
| `SM_Sarcophagus.py` | `SM_Sarcophagus` (closed gabled lid, gold diamond + laurel) → `SM_Sarcophagus_Candles` (separate, can be switched off on weak phones) | 816 total | ≤ 1k |
| `SM_Tile_Soft.py` | `SM_Tile_Soft`: jelly board tile (vision-v1), rounded cube, 8×8 top grid for shader sag, smooth normals, `M_Jelly` | 478 | 300–600 |
| `SM_Tile_Mimic_Dream.py` | `SM_Tile_Mimic_Dream_Eyelid` and `SM_Tile_Mimic_Dream_Maw`; retracting jelly lids with an amber iris or a gold-toothed mouth | 1394 / 1798 | 1–2k |
| `SM_Cloud.py` | `SM_Cloud_01..04`: Parrish-style cumulus (8–16 m), flat base, smooth normals, `M_Cloud` (one FBX each) | ~1000 each | — |
| `SM_Island.py` | `SM_Island_01..03`: low floating garden terraces, flat warm lawns, eroded rock shelves and cypress groves | 1334 each | 400–1500 |
| `SM_LevelMap.py` | level map: `SM_LevelIsland` (+ `_Socket_Number`, `_Socket_Star_1..3` empties, 1 = left as the game camera sees it) and `SM_LevelIsland_Boss`; `SM_LevelPath` (1 m glowing segment, pivot at its start, scale along length); `SM_Star` (faceted gold) | 668 / 948 / 30 / 40 | ≤ 1k |
| `Themes_Preview.py` | preview only: the whole set in every theme → `Art/Source/Themes_preview.png` | | |
| `SM_Enemy_Boggle.py` | `SM_Enemy_Boggle` (empty) → `Body`, `Pool` (oil and glue, flat on the floor), `Portal` (pivot in the swirl's centre, its axis tilted 0.65 rad up) | 1318 + 105 + 46 = 1469 | ≤ 1490 |
| `SM_Enemy_Quickling.py` | `SM_Enemy_Quickling` → `Body`, `Dagger_L`, `Dagger_R` (pivot in each fist), `Wake` (four ribbons, pivot on the floor centre) | 1140 + 86 + 86 + 80 = 1392 | ≤ 1490 |
| `SM_Enemy_Magmin.py` | `SM_Enemy_Magmin` → `Body` (basalt plates over lava seams), `Flame_1..6` (pivot at each flame's base), `Embers` (floor cracks), `Burst` (death blast) | 1034 + 6 × 40 + 35 + 60 = 1369 | ≤ 1490 |
| `SM_Enemy_MimicChest.py` | `SM_Enemy_MimicChest` → `Body`, `Lid` and `Fangs` (pivot on the back hinge), `Throat`, `Tendril`; modelled closed | 304 + 158 + 262 + 408 + 192 = 1324 | ≤ 1490 |
| `SM_Enemy_Darkling.py` | `SM_Enemy_Darkling` → `Body` (rags, hood void, mask, claws, veins), `Eyes`, `Dagger` (pivot in the fist) | 1382 + 4 + 94 = 1480 | ≤ 1490 |
| `SM_Enemy_Gargoyle.py` | `SM_Enemy_Gargoyle` → `Body`, `Wing_L`, `Wing_R` (pivot in the shoulder blade, modelled open), `Eyes` | 1196 + 2 × 116 + 6 = 1434 | ≤ 1490 |
| `SM_Enemy_WillOWisp.py` | `SM_Enemy_WillOWisp` (pivot on the floor) → `Core`, `Shell`, `Face`, `Wisps`, `Arcs`, all pivoting in the orb's centre 0.55 m up | 80 + 464 + 220 + 184 + 204 = 1152 | ≤ 1490 |
| `SM_Enemy_PackA.py`, `SM_Enemy_PackB.py` | runners: Pack A builds Boggle, Quickling, Magmin, Mimic; Pack B builds Darkling, Gargoyle, Wisp and then the Gambit relics (`GambitEye`, `GambitHeart`) | | |

`horse_art.py` is the shared toolkit (themes/materials, mesh primitives, export, preview).
`enemy_kit.py` adds the enemy tools on top of it (sculpted clay, stone plates, preview rig).

## Standard

* Metres. Tile 1 × 1 m, 0.3 m thick. Blender is Z-up; a model's front faces **-Y**.
* Pivot at the bottom centre; rotation/scale are identity (nothing to apply). Exceptions:
  `SM_Torch`'s pivot is its bottom, centred in X, **on the wall plane** in Y (y = 0 is the
  back of the mounting plate). On `SM_Wall` the brick face is 0.25 m in front of the pivot.
  `SM_Bridge_Edge`'s z = 0 is the **tile base level** (deck top at 0.3 like the tiles; the
  rock hangs below to -1.6); its track side faces -Y, the abyss +Y, and beside a track tile
  its centre sits 0.8 m out, rotated so +Y points away from the track.
* FBX: Apply Scalings = FBX Units Scale, Forward -Z, Up Y, triangulated, flat normals.
  The axis conversion is baked into the data ("Apply Transform"), so every object arrives
  in Unity with a (0, 0, 0) rotation and scale 1. Blender -Y becomes Unity +Z.
* The in-game camera looks along Unity +Z, i.e. toward Blender **-Y**. Previews use that
  view (yaw 0). That is why the rune is drawn with its top at -Y, and why the mimic's
  `JawFar` (the -Y jaw, Unity +Z side) opens wider and shows its teeth to the camera.

## Enemies

The seven bestiary villains (`Art/Enemies/Concept/01..07`) are one script each,
`SM_Enemy_<Name>.py`, built from scratch with fixed seeds. They write
`Unity/Assets/_Project/Art/Models/Enemies/SM_Enemy_<Name>.fbx`, `Art/Source/SM_Enemy_<Name>.blend`
and `Art/Source/SM_Enemy_<Name>_preview.png` (game camera at 51°, in-game light, dark blue
background; the other panels show the concept's angle or another pose).

* **Front faces +Y** (toward the game camera, Unity -Z), unlike the props. **L/R** in object
  names mean the side the player sees: `_L` is on screen-left = Blender **+X**.
* Fits its 1 × 1 m cell (|x|, |y| ≤ 0.5), no pedestal, pivot at the bottom centre. The
  Wisp hovers: nothing under it, its root still on the floor.
* The root is an empty named like the file; everything the game moves, hides or tints is
  its own child object with its pivot where it turns (fists, hinge, shoulder blades, flame
  bases). Emissive parts are their own roles (`M_Iris`, `M_Lava`, `M_Ice`, `M_Amber`, ...),
  so they can be dimmed or switched off without touching the body.
* At most 1490 triangles each (the 1500 board budget less the prefab's contact-shadow quad):
  the script stops with an error over budget, outside the cell or under the floor.
* Bodies are SDF clay meshed by surface nets, then decimated to the budget and snapped back
  to the clay; smooth parts keep sculpted normals, stone (Magmin, Gargoyle) is flat shaded.
  AO is baked into the vertex colours like the rest of the set; no lights in the FBX.
* `Horse/Ride Surface` is opaque. The Wisp's shell is therefore drawn from the inside (its
  faces look inward): the near half is culled, the far half glows behind the core and skull.
* `GargoyleEnemy` folds the wings back by turning `Wing_L` +42° and `Wing_R` -42° round
  Unity's up axis; the preview shows awake, folded (the concept's pose) and the statue.
* Built and checked with Blender 5.3.0.

## Vision v1 ("surreal chess dream")

`Docs/vision-v1.md` replaces the dungeon art direction. The new assets (`SM_Tile_Soft`,
clouds, islands) render with the `dream` preview theme (deep cobalt, warm gold light):
`--theme dream` is their default. `SM_Tile_Soft` is one material; the black/white board
squares are tinted in-engine. Its object-space z (0 at the base, 0.3 at the top) works as
a softness mask for the wobble shader. Clouds use decimated metaballs. The three garden islands use stepped coastal contours
and rounded rock shelves. Both use smooth normals and bottom-centred pivots.

The two Dream Mimics are separate FBX choices. Both use the exterior faces, original
normals, UVs and `M_Jelly` of `SM_Tile_Soft`. Both export `A_Mimic_Bite` (frames 0–24 at
60 fps) on `_LidFar` and `_LidNear`. The previews show frames 0, 6 and 10 at 60°.
`check_exports.py` compares the closed FBX against the soft tile from this view at
both endpoints, checks iris / fang visibility at peak and compares all 25 poses.
When selecting a variant for Dream, assign its prefab and its own clip together.
Map the exterior `M_Jelly` slots to the active square's jelly material. At rest
the lid meshes share the tile origin, including their local shader coordinates.

## Baked ambient occlusion (vertex colours)

The knight, `SM_Tile_Soft`, both mimic families, the islands, the clouds, the level-map
pieces and the seven enemies carry baked AO in the vertex colour **`Col`**: RGB = AO (the same value in all three
channels, linear 0..1, 1 = open), A = 1. Unity multiplies the **albedo** by it, not the
emission (the mimic's eye sits deep in the throat and must keep glowing).
`horse_art.bake_ao()` casts deterministic cosine-weighted rays from every vertex, with a
linear falloff, an optional floor for contact shadow (knight and soft tile), a minimum
(0.3; clouds 0.45) and one smoothing pass. The mimic frames are baked with the jaws/lids
open, the jaws/lids only against themselves, so their undersides don't go black when they
open. The FBX export writes vertex colours as linear values. `check_exports.py` verifies
every one of these files has AO.

Less "perfect" shapes (budgets unchanged): low-frequency noise on the silhouettes of islands
and clouds (`horse_art.roughen`, flat bases kept flat), chisel facets on the knight's flanks
and an uneven, slightly leaning mane, a ±3 mm uneven top on `SM_Tile_Soft` (which also
reaches the Dream mimics built from it).

## Materials and themes

Materials are named by **role**, never by colour: `M_Stone`, `M_StoneDark` (crack floor,
mortar), `M_Rune`, `M_Flesh`, `M_Throat`, `M_Teeth`, `M_Eye`, `M_Wood`, `M_Metal`, `M_Cloth`,
`M_Flame`, `M_FlameCore`, `M_Glow`, `M_Trim`, `M_Wax`, `M_CandleFlame`, `M_Knight_Body`,
`M_Knight_Accent`. Each is a Principled BSDF: base colour + roughness, plus metallic or
emission where the role needs it. Colours live in `horse_art.THEMES`.

PBR targets of the default `dungeon` theme, after the concept art (`Art/Concept/`), in
Unity terms (Smoothness = 1 - roughness; emission = colour x intensity):

| Role | Colour | Metallic | Smoothness | Emission |
|---|---|---|---|---|
| `M_Knight_Body` glossy ivory | `#F3E9D6` | 0 | 0.88 | none |
| `M_Knight_Accent` polished gold (mane, eyes, collar) | `#E9B44C` | 1 | 0.82 | none |
| `M_Trim` gold (column bands, emblem, sconces) | `#D9A441` | 1 | 0.75 | none |
| `M_Rune` amber | `#FFB146` | 0 | 0.65 | ×1.2 |
| `M_Eye` amber (mimic) | `#FFA93A` | 0 | 0.75 | ×1.5 |
| `M_Flame` cold turquoise | `#3FE0C4` | 0 | 0 | ×2.5 |
| `M_FlameCore` white core | `#EFFFFC` | 0 | 0 | ×4 |
| `M_Glow` column slits | `#3FE0C4` | 0 | 0.5 | ×2 |
| `M_CandleFlame` | `#FFB13B` | 0 | 0 | ×3 |

The previews give glossy rays a soft studio gradient so gold and ivory read as polished;
in Unity that comes from reflection probes / the skybox. Themes:

* `dungeon` (default): teal stone and amber runes, matching the in-game "Dusk" palette
* `crypt`: sandstone, mint runes, green fire
* `frost`: pale blue stone, violet runes, blue fire

To change a theme: run with `--theme`, or inside an open `.blend` run
`import horse_art; horse_art.apply_theme("crypt")`. Add a theme by adding a dict with the
same roles. In Unity the role names stay stable, so the FBX materials can be remapped
project-wide (Model importer → Materials → Search and Remap) to per-theme `.mat` assets.

## Mimic animation

`A_Mimic_Bite`: 60 fps, frames 0–24 = 0.4 s: closed → jaws open (f0–8) → hold (f8–10) →
bite snap (f10–13) → rebound (f13–15) → settle closed (f15–24). Rigid transform animation
on the two jaws only;
the root is never keyed, so the clip doesn't move the tile. In Unity: Rig → Generic (or
Legacy), Loop Time off.

Closed (first and last frame) the mimic is exactly the rune tile's plate: top 0.300 m,
same outer bevel, inside 1 × 1 × 0.3 m. The jaws rise above it only in frames 1–21.
The throat holds one large amber eye (`M_Eye`), a wide almond with a slit pupil in a flesh
lid rim, the same shape as the HUD "Oko". It sits in the back half of the throat, tilted
toward the 60° camera, and is hidden under the jaws when the tile is closed.
`check_exports.py` verifies all that, and that teeth, gums and jaws never pass through each
other or the throat over the whole bite.

## Knight

`SM_Knight`: a chess knight 1.24 m tall to the ear tips, head toward -Y (Unity +Z). It's a
spline side profile, extruded with bevels; the flanks are bulged into facets; the muzzle
is narrower than the neck. On top: two ears, an accent mane along the crest (what the
camera behind the hero sees) and accent eyes, all on a turned pedestal with an accent
collar. Pivot is the centre of the pedestal base; the muzzle overhangs it toward -Y.

`A_Knight_Land`: 60 fps, frames 0–9 = 0.15 s: squash (1.14, 1.14, 0.78) at f2 → rebound
(0.95, 0.95, 1.07) at f5 → settle. Keys are on `SM_Knight_Body` only, scaling round the
base. The root `SM_Knight` is never keyed, so game code can move and jump it freely.

## Unity integration notes

* Tiles have their top at y = 0.3 (pivot at the bottom). `RibbonView` currently builds its
  tile strip with the top at y ≈ 0 and marks at y = 0.05, so a tile prefab needs a -0.3
  offset (or the row needs raising).
* `RibbonView.ApplyOverride` assigns **one** material to every renderer of
  `ThemeData.tileModel`. That would flatten the floor's dark crack material and the rune
  glyph to the tile material. Keep per-role materials when wiring these models in.
