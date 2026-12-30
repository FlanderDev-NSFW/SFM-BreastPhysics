# BreastPhysics - developer notes

Goal (user, 2026-11-24): "Currently the breasts are very jumpy. For example; when doing the Armpit Squat (currently on 5), they never are at rest.
I'd like the breast to behave more realistic (ideally make this a separate mod)."
Status 1.0.0: L3 (2026-11-24). First release 2026-11-26 (github.com/FlanderDev-NSFW/SFM-BreastPhysics): 1.0.0 includes the API
added after the L3 run (`HoldWithin`, `Offset`, `IsActive`, `Give`, used by NippleTether 2.1.0 and PaimonPiercings); nothing was published before.

## Why they jumped
PaimonPiercings turned `BreastRotateL/R` by how much its chain was too short. The game's DynamicBone (on `Breast_L/R` below) swung against that,
which changed how much was missing, and so on: a limit cycle of ~0.3 s, 4 - 8 mm a frame, 4 - 7 cm range. Found with `Recorder` (every frame, both
sides); the check before it sampled one side every 15th frame and missed it. `BreastRotate`'s pivot is also the *chest's middle*, so a turn
swung the whole breast across her chest.

## How it works
| Part | Where |
|---|---|
| Simulation | `Logic/BreastSim.cs`: the nipple's displacement from rest, damped stiffening spring (softer across than in and out), 240 Hz; chest acceleration (smoothed, saturating), gravity less the gravity the sculpted shape has; tethers and limits inside the steps; `Apart` |
| Shape | `Logic/Deform.cs`: root slides a share, the bone turns and is scaled along itself (thinner when longer) so that the nipple is exactly where it was simulated |
| Bones | `BreastController.cs`: `Breast_L/R` in LateUpdate. The game's DynamicBone is disabled (`enabled`), its fields are still followed: `m_Weight` 0 = hands on them (faded to the animation), `m_Stiffness` = clothes |
| API | `BreastApi.cs` |
| Measuring | `Recorder.cs`: `game call BreastPhysics.Recorder Begin "name" 300`, then `game get BreastPhysics.Recorder::Result` (CSV in `BepInEx/breasts-name.csv`) |

- A tether is a hard limit: not further than a length from a point, given with last frame's pose in the chest's frame and moved on by its speed. It is
  solved in the simulation, so nothing feeds back. It gives at 1.6 m/s at most; tissue drawn far is damped more, so it also lets go slowly.
- `HoldWithin(..., most)`: the same, but the nipple is drawn no further than `most` from where it rests (solved in the simulation, from the resting nipple:
  measured from a swinging ring end it trembles). `Offset(side)` is how far it is drawn now; a mod that wants to know where the nipple would be at rest takes it off.
  `Give(side, to)`: how much nearer to a point (from the resting nipple) the breast can come: its turn and length limits, less 10 % at the largest turn (the tether pulls along itself only, the breast slides back along its arc).
  Hold back a player or clamp a point by it, not by a fixed number, or the chain stretches or the breasts cannot be lifted.
- A mod whose chain bends round something gives the first bend as the point and the chain up to there as the length (PaimonPiercings `HeldBy`).
- The bone's base is what the game has: when the transform is not as written last, the game wrote it.

## Verified (L3, 2026-11-24, first save unless noted; `Recorder`: nipple in the chest's frame)
| | this mod | game's physics (control) | before (Paimon's pull) |
|---|---|---|---|
| Armpit Squat with chains, path a frame | 0.09 mm (30 / 60 / 144 fps: 0.18 / 0.09 / 0.07) | - | 4.3 / 7.7 mm |
| ... range in 400 frames | 2 mm (her breathing) | - | 4.1 / 7.1 cm |
| walking and turning, sharpest change a frame | 1.2 cm | 4.3 - 4.7 cm | |
| running and turning | 1.2 cm, with chains 2.0 cm | 5.3 - 5.7 cm | |
| standing | 0.05 mm a frame | 0.17 mm | |
- Crawling: hang 3.5 cm further. Closed coat: support 1.00, walking range 3.4 cm (bare 13). Nipple play: blend 0, as animated. Small save: range 0.9 cm walking.
- `Enabled` off: bone at rest, scale 1, the game's DynamicBone on again; on: takes over. After a map change still working.
- 29 tests (rest, settling, frame rates, gravity, tethers, limits, what they give, teleport, clothes, shape exact).

## Nipples (1.1.0)
Goal (user, 2026-12-29): the nipples are not well defined and of low quality, piercings look awkward on them, pulling could be better -
"Do all the fixes, make it part of the breast physics mod." (investigation: SFM `Agent-Docs/investigations/2026-12-29-nipples.md`).
Status 1.1.0: L3 (2026-12-29), not released.

| Part | Where |
|---|---|
| Rebuild | `NippleBody.cs`: bakes `Selestia_body` (blend weights 0), moves each bone by a world step and bakes again (`Logic/Skin4.cs`: a bone's share = what moves with it less what moves with its skinned children), un-skins to bind pose with the readable bindposes, bakes each blend-shape frame for its deltas. Then per side: the nipple found on her body *as shaped now* (the breast-size shapes move it by centimetres), its radius from the `Chikubi` shape's profile (out to 12 mm: the shape raises the nipple on a mound), the areola's radius from the texture; finer skin (`Logic/Refine.cs`: red-green splits, curved midpoints); weights shared to `Areola_L/R` (child of `Breast_L/R` at the nipple's base) and `Nipple_L/R`; a `BP_Areola` shape (the rise); a sphere fitted to the skin round it. Assembled into a new readable mesh with the same blend shapes in the same order plus `BP_Areola`. Cached for the session (by the game's mesh and the settings). |
| Paint | `SkinPaint.cs` + `Logic/AreolaPaint.cs`: the skin's texture (the material of the submesh the nipple is on - material 0 is a womb-crest overlay) read back through a RenderTexture, measured in rings round each nipple, the areola repainted (sharp, uneven edge; the texture's own variation kept), glands and grain, a normal map from the bump heights. 2048 or 4096, trilinear, 8x aniso. Only in memory. |
| Runtime | `Nipples.cs`: puts the mesh and the bones on, restores the game's on `Enabled` off / `Rebuild` off; `Chikubi` = max(game, `RestingShape`) while bare (bra / flattening clothes / hidden boobs: the game's); the bones' pose from the pull; the nipple measured each frame (tip, axis, length, radius) by skinning its tip and ring exactly. |
| Pull | `BreastController.LocalPull`: springs in series - while a tether is taut the nipple and the areola take their share (`Logic/Nipple.cs` `NipplePull.Split`, up to `NippleMost` / `AreolaMost`), the breast's `Deform` the rest; the piercing point (`PiasPosition`) is carried with the nipple bone and ends where the simulation has the nipple. |
| API 2 | `BreastApi`: `HasNipple`, `NippleTip`, `NippleAxis`, `NippleLength`, `NippleRadius`, `SkinCentre`, `SkinRadius` (world, by side). |

- First found: 18,601 vertices, 78 bones, 42 shapes measured in ~500 ms; the skeleton's root (`Armature`) moves 1.0000 with a step; weights sum
  to 1 within 0.002. The re-skin check in the log (0.001 mm) only shows the weights are self-consistent, not the bake-to-world transform.
- The game's mesh at rest is **not** where the piercing point is: her breast-size blend shapes move the nipple 3 cm; searched on the unshaped mesh
  the nearest skin was 3 cm off ("no nipple near the piercing point"). Measured on the mesh with her current blend weights (the nipple's own 0).
- Default body: nipple r 5.6 mm, 1.3 mm out at `Chikubi` 0; areola r 12 - 15 mm; 4.2 mm out at `RestingShape` 45. Refine 2: +7.4 - 9.6 k vertices
  (26 - 27 k), 82 bones; built in 1.2 - 1.6 s; painted at 4096 in ~0.45 s.

### Verified (L3, 2026-12-29, new game, Apartment)
- Rebuild, paint and normal map on, 0 errors; `Rebuild` / `Detail` / `Bumps` / `LocalPull` toggled live both ways.
- Close-ups: a defined areola edge, fine bumps and grain; at normal distance no seams or shading breaks, the nipples a little more defined.
- NippleTether shortened to 54 cm (breast 5.8 cm off): nipple 3.4 mm + areola 6.8 mm drawn, the nipple 6.0 mm out (from 4.2) and 4.9 mm
  thick (from 7.3); side views show a cone where it was a stretched blob.
- NipplePiercings 1.1 ring: "tip 1.5 cm below, 0.0 cm aside", through the nipple 1.5 mm behind the tip (half its 3 mm); before, on the
  game's body: 1.2 cm aside, lying out flat. Barbell through the nipple, both balls showing.
- 49 tests (weights from moves, refine without cracks / curved / attributes, finding the nipple, shares, rings, sphere fit, the pull's split, paint).

## Known limits
- No collisions with arms, floor or objects. Feel (how soft) is a matter of taste: L4 is the user's.
- Nipples: another mod that swaps her body mesh, or a game update that changes it, is rebuilt from (a new mesh = a new build); a build
  that fails leaves the game's mesh on and logs why.
- Not checked: the game's nipple accessories (bandage, pasties) carry their own `Chikubi` shape and follow the game's value only; with one
  on and `RestingShape` above the game's value, a gap may show (covered breasts - bra, flattening clothes, hidden by a costume - are left to
  the game).
- NippleTether from 2.1.0 pulls through this (`HoldWithin`); before that it turns `BreastRotate` on top of this.
