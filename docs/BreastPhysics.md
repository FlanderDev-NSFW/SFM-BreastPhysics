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

## Known limits
- No collisions with arms, floor or objects. Feel (how soft) is a matter of taste: L4 is the user's.
- NippleTether from 2.1.0 pulls through this (`HoldWithin`); before that it turns `BreastRotate` on top of this.
