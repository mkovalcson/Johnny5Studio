# VR Player and VR Editor

- [VR Player system requirements](VrSystemRequirements.md)
- [Desktop Editor system requirements](DesktopSystemRequirements.md)

Use **J5 Studio VR Player** to enter SteamVR. The Player can play saved movies and sequences by itself. Open **Editor → Open / resume VR Editor** to edit a timeline or use body tracking. Select the same Config folder used by J5 Studio Desktop to share models, scenes, and sequences. Use matching Player and Editor builds when installing an update.

These guides are also available in the Desktop Editor for reference. The headset controls and live body calibration run in VR.

- [Body calibration](VrCalibration.md): guided poses, alignment gauges and wrist pivot.
- [Follow controls](VrFollowing.md): controller mappings, neutral pose, tuning and travel extents.
- [Rehearsal and recording](VR-Rehearsal-Panel.md): record or overdub, replay a draft, keep or discard.
- [TipToe](UrdfTipToe.md): pose or animate both tracks and the caster linkage.
- [Prop library](URDF-Prop-Library.md): add URDF objects to a saved 3D backdrop.
- [Preview Output Settings](VR-Clean-Output.md) and [overlay capture](VR-Clean-Output-Overlays.md): route the preview to another display for OBS.
- [Tracking and timing diagnostics](VrDiagnostics.md): what to collect when movement stutters or calibration stalls.

## Start playback from the desktop window

1. To switch projects, open **Tools > Choose Config folder…**. The Player scans the selected folder for models, scenery, movies and sequences.
2. In **Scene**, choose the robot by name. New Player settings prefer **Light Weight** when available. Use **Use the sequence’s saved scene** to apply the sequence’s saved setup during playback.
3. Choose **Movies** or **Sequences** in the library, then select the item to play. To use a headset, choose **Start SteamVR** in the lower left. The connection status appears above **Start SteamVR** and **Stop VR**.
4. For OBS, open **Tools > Preview Output Settings…**. Enable **Preview Output**, choose the physical or virtual display, then apply the output. Capture that display in OBS.

## Expressive movie idle

In either editor, right-click a movie sequence and choose **Expressive idle after
sequence**, then a mood. The hourglass replaces the loop badge. That sequence
plays once and waits for **Next**, with subtle eye, head and flap movement.
Save the movie to keep the setting. The VR Player uses the same saved moods.
During standalone idle, Pause idle holds the current pose and Resume idle
continues it. Next advances separately. Next on the final block keeps idle
running; Stop ends it.
