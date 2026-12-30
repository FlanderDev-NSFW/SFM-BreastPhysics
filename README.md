# BreastPhysics 1.1.0

Her breasts move more like the real thing in **Secret Flasher Manaka**: they have weight, swing on and settle by their size, hang when
she bends or crawls, bend and stretch softly from their roots (a breast drawn out gets thinner), and are held by clothes. It replaces
the game's own breast physics. Mods that tie something to the nipples can pull them properly through it.

From 1.1.0 the nipples get their own care: they stand out a little at rest, the areolas are repainted sharper (with fine bumps
that catch the light), and a pulled nipple is drawn out first - longer and thinner, the areola into a cone - before the breast follows.
For that her body mesh is rebuilt in memory when she first appears (about a second): an areola and a nipple bone on each breast and
finer skin round them. Nothing of the game is written to disk.

## Requirements
- Secret Flasher Manaka (tested with v1.1.3)
- BepInEx 6 for IL2CPP (tested with build 738)

## Install
Extract the zip into the game folder (the folder with `SecretFlasherManaka.exe`). You get `BepInEx/plugins/BreastPhysics/`.

## How to use
Nothing to do: it is on. `General.Enabled = false` gives the game's own physics back (applies live).

## Settings
`BepInEx/config/FlanderDev.SFM.BreastPhysics.cfg` (created on the first start); all apply live:

| Setting | Default | Meaning |
|---|---|---|
| Feel.Frequency | 2.3 | how fast large breasts swing (smaller ones faster); lower = heavier, softer |
| Feel.Damping | 0.2 | how quickly a swing dies down |
| Feel.Bounce | 0.8 | how much her movements make them bounce |
| Feel.Gravity | 0.8 | how far they hang when she is not upright |
| Feel.ClothesSupport | 1 | how much clothes hold them |
| Shape.Slide / KeepVolume | 0.22 / 0.7 | how much the whole breast slides on her chest / thins when drawn out |
| Shape.Longest / MaxAngle / Apart | 1.45 / 75 / 0.85 | how far one can be drawn out (x length), turned (degrees), and how near the nipples come |
| Nipple.Rebuild | true | rebuild her body with nipple and areola bones and finer skin round them (needed for all below but RestingShape) |
| Nipple.RestingShape | 45 | how much her nipples stand out at least while bare (the game's own nipple shape, 0 - 100; the game raises it further when it wants) |
| Nipple.AreolaRise | 60 | how much the areola rises a little above the breast (0 - 100) |
| Nipple.LocalPull / Give / Stretch | true / 0.55 / 1 | a pull draws nipple and areola out first / the share of a small pull they take / how far (1 = about 6 and 9 mm) |
| Nipple.Refine / Cone | 2 / 2.2 | how much finer the skin round the nipples is made (0 - 2) / how wide a pulled areola's cone reaches (x its radius); both rebuild |
| Skin.Detail / EdgeMm | 0.8 / 1.2 | how much the areolas are repainted (0 = the game's texture) / how wide their edge is |
| Skin.TextureSize / Bumps | 4096 / true | size of the repainted skin texture (2048 or 4096: ~21 / ~85 MB of video memory) / a normal map for the bumps |

## Good to know
- Small breasts hardly move, as in the game.
- During actions with her hands on them they follow the animation, as in the game.
- They do not collide with arms, furniture or the floor.
- Only how it looks; nothing is saved. The repainted skin and the rebuilt mesh live in memory only.
- The game's own nipple accessories still follow its nipple shape; under a bra or flattening clothes the resting shape is left to the game.

## For other mods
`BreastPhysics.BreastApi` (by reference or reflection): `Hold(owner, side, point, length, fixedAt)` every frame from `Camera.onPreCull` holds a
nipple within a length of a point, `HoldWithin(..., most)` draws it no further than that; also `Release`, `Offset`, `Displacement`, `Stretch`,
`Give` (how far a breast can be drawn towards a point), `Active` (`IsActive()`). From 1.1.0 (version 2) the nipples as drawn now:
`HasNipple`, `NippleTip`, `NippleAxis`, `NippleLength` (how far it stands out), `NippleRadius`, and a sphere fitted to the skin round it
(`SkinCentre`, `SkinRadius`); NipplePiercings 1.1, NippleTether 2.2 and PaimonPiercings 1.1 use them. See `docs/BreastPhysics.md`.

Single-player / offline only. Code: MIT licence (`LICENSE.txt`).

## Building from source
- .NET SDK 8, and a copy of the game with BepInEx 6 IL2CPP started once: copy `Directory.Build.local.props.example` to
  `Directory.Build.local.props` and set `GameDir`. Then `dotnet build src/BreastPhysics/BreastPhysics.csproj -c Release`.
- The source of the mod is `src/BreastPhysics` and its tests (`tests/`); `lib/SfmKit` is a copy of the shared
  [SfmKit](https://github.com/FlanderDev-NSFW/SfmKit) library; `docs/` holds the developer notes.
- Every push to `main` builds, tests and releases it (`.github/workflows/release.yml`, `build/ci.py`).
