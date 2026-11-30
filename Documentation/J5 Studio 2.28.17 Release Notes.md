# J5 Studio 2.28.17

This release covers the changes since 2.16.1, including the work first documented for 2.18.1.

## Fixes in 2.28.17

- Sequence and movie imports retain their selected robot and scenery by resolving portable references to installed models on the receiving computer.
- Whiteboard ink appends new segments in small chunks, avoiding rebuilding all previous ink during forward playback.

- Restored smooth Direct3D playback by correcting shared-image presentation locking.
- Corrected WPF eye-lens drawing so pupils remain dark.
- Cleaned up the caster cap, removed the blue actuator label, and corrected shoulder mount geometry protruding through the black cuffs.

## Highlights

- **CAD-aligned Light Weight robot.** The Desktop and VR downloads each contain Light Weight, with CAD-based dimensions and joint pivots, simpler treads, and updated head, neck and bellows detail. Medium Detail is a separate URDF download and appears as Medium Weight after installation.
- **Model-specific settings.** Choose a robot by name in Scene Setup or per sequence. Each model loads its own joint calibration, so normalized animation values map to that robot’s joint range. Finish, accessory selection and rendering settings also follow the model.
- **VR Player and VR Editor.** The Windows VR bundle includes both apps. The Player has separate Scene, VR and Tools tabs, Movie and Sequence pickers, editor-matched model names, a separate SteamVR control area, and Preview Output Settings for routing a preview to OBS.
- **More flexible scene editing.** Sequences can specify their own robot, starting backdrop, placement and camera. Change Background can switch scenery mid-sequence. Timeline props can be attached to a hand, released, repositioned, or assigned a reusable grip. Whiteboard markers leave animated ink, and compatible TV screens can show images and video.

## Animation and control

- Grouped editing, Group Ripple and Sequence Ripple make it easier to shift timeline moves together. The control legend filters markers and curves by body region.
- Buffered body-motion recording keeps local takes available for retry and recovery. Face Tracking adds mapping meters and Learn Range, and Desktop includes guided webcam overdub.
- The Disassemble animation lands parts on the floor and keeps head controls active independently of the body.
- The VR Player shows the robot, props and scenery at URDF scale. Supported scene and prop animation plays back in VR.

## Rendering and reliability

- The preview can retain its last image while idle and resume rendering on interaction. The idle-rendering setting and renderer selection are in URDF configuration.
- Optional curved-surface smoothing builds reusable caches per model. Loading and model switching cancel obsolete work.
- This release improves playback for tread animation, whiteboard ink and TV Return, and fixes a false shoulder collision caused by a hidden accessory.
- The Desktop Editor, VR Player and VR Editor display the same 2.28.17 version.

## Downloads

- **Desktop Editor** includes the self-contained Windows x64 app, Light Weight, standard scenery, props and a sample project.
- **VR Player and VR Editor** ship together in a separate Windows x64 ZIP with Light Weight. Headset use requires SteamVR and the relevant drivers.
- **Medium Detail URDF** includes the model, meshes and its model-specific setup. Install its MediumWeight folder under Config/Models/Robots to use it alongside Light Weight.
