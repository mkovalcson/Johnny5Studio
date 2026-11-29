# Matrix Construct: detailed wingback chairs and console television

November 25, 2026. Scenery for J5 Studio Desktop, the VR Editor and the VR Player.

## What changed

A new backdrop, `Config/Models/Scenery/MatrixConstruct/MatrixConstruct_detailed.urdf`, is the
Matrix Construct room with its primitive props replaced by detailed models: the two leather chairs
by an oxblood leather wingback chair, and the television by a 1950s console set. Both are
modelled from photos of the real pieces.

The chair has:

- a tall back with an arched top, diamond tufting in rows that alternate four and three buttons
  (square diamonds turned 45 degrees), and pleats running over the top edge;
- smooth padded wings, level with the back's top edge at the back and curving down at the front,
  whose front edge drops straight onto the arm roll, with no gap between back and wings. Along the
  top and upper front each wing's outer face swells into a full, rounded edge that rolls outward
  (seen in the 360-degree GIF of the real chair); it is part of the wing's own surface, so there is
  no seam, and it eases out down the front edge towards the arm;
- rolled arms whose front is upright over the leg, slopes back above the post, and is upright
  again at the head;
- carved dark wood arm fronts: an upright post with raised panels and moldings, a sloped beam
  from inside the post top up to the lion head's chin, a leaf collar, and a lion head on the
  front of the arm roll;
- a loose seat cushion with piping on its top and bottom edges, over a padded front apron;
- turned front legs under the carved posts, and plain, nearly square back legs at the rear
  corners (their outer faces flush with the chair's side and back), tapering slightly to the floor
  and raked back so the foot sits behind the top, as on the real chair.

The television (added the same day) follows a photo of an AWA "Deep Image" Radiola, with square
90-degree cabinet corners (the photo's tapering is parallax):

- a mahogany cabinet (top, sides, back and bottom) with a tan laminate front, edged in brass;
- a deep lavender-silver mask tapering about 15 cm back to a large, nearly square-cornered CRT
  face of domed dark glass, with a gold "Deep Image" badge on the mask's lower left;
- a mahogany control panel with two large dials (fluted cream rings, black faces with ticks,
  chrome centres) and a chrome escutcheon holding three small cream knobs;
- "Radiola" on the bottom rail;
- four splayed, tapered mahogany legs with brass feet;
- a rabbit-ear antenna sitting on top: a dark domed base, an upright round loop antenna (outer and
  inner ring), and two telescoping chrome rods in three sections with ball tips, spread 34 degrees
  each side and tipped slightly back.

The set is built at the photo's proportions (0.66 m wide, 0.50 m deep, 0.88 m tall) and then
scaled 20% (`SCALE` in `matrix_tv_model.py`): the cabinet is 0.80 m wide and its top is 1.056 m
above the floor, and the rods reach about 1.69 m. It is about 39,600 triangles and stands where
the primitive TV stood (cabinet centred at -10.905, 0), facing the chairs. The badge lettering uses VTK's plain vector font,
slanted, not the original script.

The original `MatrixConstruct_backdrop.urdf` is unchanged and is still the default scenery.

## Using it

Choose **Matrix Construct Detailed** from the background library
(`Config/LibraryBackgrounds/Background-Matrix Construct Detailed.json`, a copy of the Matrix
Construct entry pointing at the new URDF), or pick `MatrixConstruct_detailed.urdf` as the scenery
in the URDF settings.

## Files

| File | Purpose |
|---|---|
| `ServoAnimator/tools/matrix_chair_model.py` | The procedural chair model (all shapes and dimensions). |
| `ServoAnimator/tools/render_matrix_chair_preview.py` | Preview renders, including the old chair beside the new one. |
| `ServoAnimator/tools/matrix_tv_model.py` | The procedural television model. |
| `ServoAnimator/tools/render_matrix_tv_preview.py` | TV preview renders, including the old TV beside the new one. |
| `ServoAnimator/tools/build_matrix_construct_detailed.py` | Builds the URDF and meshes from the original backdrop. |
| `Config/Models/Scenery/MatrixConstruct/MatrixConstruct_detailed.urdf` | The new backdrop. |
| `Config/Models/Scenery/MatrixConstruct/Meshes/WingbackChair/chair_*.stl` | One mesh per material (leather, piping, buttons, carved wood, legs), shared by both chairs. |
| `Config/Models/Scenery/MatrixConstruct/Meshes/ConsoleTV/tv_*.stl` | One mesh per material for the television (ten files). |
| `Config/LibraryBackgrounds/Background-Matrix Construct Detailed.json` | Background library entry. |
| `ServoAnimator/ServoAnimator.Checks/MatrixChairChecks.cs`, `Program.cs` | `--matrix-chairs` check group. |

Previews are in `ServoAnimator/DevelopmentArtifacts/Previews/matrix-chair-previews/`
(`chair-photo-angle.png`, `chair-current-vs-new.png`, `scene-current.png`,
`scene-detailed-smooth.png` and others).

## Rebuilding

Both scripts run with the CAD Python environment, which has VTK:

```
ServoAnimator/tools/cad-bolts-env/Scripts/python.exe ServoAnimator/tools/render_matrix_chair_preview.py
ServoAnimator/tools/cad-bolts-env/Scripts/python.exe ServoAnimator/tools/build_matrix_construct_detailed.py
```

The build script reads the original backdrop, removes every `backdrop_chair_*` and `backdrop_tv_*`
link and joint, adds ten mesh links for the television at the old TV cabinet's position, and
adds five mesh links per chair at the original chair positions (left chair at -9.38, 1.55 turned
-128.9 degrees, right chair at -9.38, -1.55 turned +128.9 degrees, on the floor at -1.078381).
Before overwriting earlier outputs it copies them to
`Archive/DesktopChanges/matrix-construct-detailed-<date>/`.

The full model is about 320,000 triangles per chair. The build reduces the leather to about 52,000
and the carving to about 26,000 (about 89,000 per chair). The editors shade STL meshes per triangle;
at this density that looks the same as smooth shading, even close up (compare
`scene-close-flat.png` and `scene-close-smooth.png`), so no editor code changed.

## Checks

`ServoAnimator.Checks.exe --matrix-chairs` (run from the workspace root, headless) loads both
backdrops through the editor's URDF loader and checks that:

- the primitive chairs are gone from the detailed backdrop and still present in the original;
- each chair loads its five meshes (89,378 triangles);
- each chair stands on the floor (bottom within 1 cm of -1.078 m), is about 1.25 m tall, and is
  centred where the primitive chair stood;
- the primitive TV is gone; the television loads its ten meshes (39,636 triangles), stands on the
  floor, has its cabinet top at 1.056 m and a 0.80 m wide cabinet, is centred between the chairs,
  faces them, and has its antenna rising from the cabinet top to about 1.69 m;
- the other 98 visuals of the room are identical in both backdrops.

Result on November 25: 15 assertions passed, again after the back legs were restyled, 22 after
the television was added, 24 after it was scaled 20% and given its antenna, and 24 again after the wing roll and the square
back legs. The whole checks project did not compile that day
because of unrelated errors in `BreakSplineChecks.cs`, `PersistentCommandGroupChecks.cs` and
`Program.cs` line 725 (other work in progress), so the group was compiled on its own against the
installed `AnimationEditorPlayer.dll` to run it.

## Backups

`Archive/DesktopChanges/matrix-construct-detailed-20261125/` holds the previous checks `Program.cs`,
`Documentation/README.md`, and the first build of the URDF and meshes (with the original square
back legs), saved by the build script before it rebuilt them, and `tools/matrix_chair_model.before-wing-roll.py`,
the chair model before the wing roll and the square back legs. The build script never overwrites a
backup, so the same-day builds in between are not kept. Everything else is new.
