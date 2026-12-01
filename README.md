# Johnny 5 Studio

This shows all of the URDF animation features as of 11/29/2026
https://www.youtube.com/watch?v=toc5Yz9VbvQ

This repository contains J5 Studio Desktop, VR Player and VR Editor. Start with
[Development setup](DEVELOPMENT.md), [test fixtures](TestFixtures/README.md) and
[project documentation](Documentation/README.md). User Help is available in either editor.
The Desktop and VR releases include the Light Weight Johnny 5 URDF model.
A more detailed Medium weight URDF model can be downloaded separately.
The Animation sequence of the Full Test video and its assets can be downloaded as a zip that can be imported by the editor.

[Download J5 Studio releases](https://github.com/mkovalcson/Johnny5Studio/releases)

## Platform and requirements

J5 Studio Desktop, VR Player, and VR Editor are Windows applications built with .NET 10.
To build from source, install the .NET 10 SDK on Windows and follow the
[development setup](DEVELOPMENT.md). Self-contained Desktop Full and VR Full
packages bundle the .NET runtime. VR use requires SteamVR.

- [Desktop system requirements](Shared/UserHelp/DesktopSystemRequirements.md)
- [VR system requirements](Shared/UserHelp/VrSystemRequirements.md)

# What does the Johnny 5 Studio do ?

Johnny 5 Studio is a Windows suite for performing, recording, editing and playing back Johnny 5 animation. It brings together a Desktop Editor, a VR Player and a VR Editor, supporting both a virtual URDF robot and a compatible physical desktop Johnny 5.

The same workspace can be used to create an animated performance, rehearse a show, control a desktop robot live, or present Johnny 5 as an avatar in a virtual meeting. Longer-term development aims to extend animation export and playback to a full-size physical robot.

## Capture a performance

Animation can be recorded from several input sources, including webcam face tracking, Xbox controllers, Steam Controllers, and supported VR body tracking and hand controllers.

Webcam tracking translates head movement and facial expressions into robot controls. Configurable mappings let you adjust movement ranges, neutral positions, smoothing and sensitivity. Combined capture modes allow webcam tracking to handle facial animation while a controller operates other robot functions.

Recorded performances become editable animation commands. You can review a take, keep or discard it, smooth the movement, reduce unnecessary control points, and overdub selected controls while preserving the rest of the performance.

Microphone audio can be recorded alongside webcam or VR performance capture. Johnny 5 Studio also integrates with Applio for voice conversion, using an available voice model or one you have trained. Processed speech can be brought back into the sequence, with tools to adjust animation timing when the replacement audio changes length.

## Edit and refine animation

The Editor provides a timeline for combining robot movement, speech, lighting, sound and scene actions into a finished sequence. You can build an animation manually, start with a recorded performance, or combine recorded and authored movement.

Its editing tools include the following.

- **Control points and motion curves.** Set individual movements at precise times and use spline interpolation to create smooth transitions. Break Spline allows a control to hold its position before moving to the next point.
- **Grouped gestures.** Group related commands so a gesture can be moved, copied, deleted or retimed together.
- **Ripple editing.** Shift commands within a group or across the sequence to make room for new material and maintain timing.
- **Control filtering.** Focus the timeline and curves on selected controls or body regions when working on a complex performance.
- **Reusable poses and animation fragments.** Save poses and short sequences to a library, then insert them into other animations.
- **Audio editing.** Position and trim speech or sound effects, restore previously trimmed material, and replace audio with a processed version.
- **Undo, redo and recovery.** Refine performances through reversible edits, with recovery snapshots available after interruptions.

Playback starts at the timeline cursor, making it easy to rehearse a particular gesture or section repeatedly.

## Preview the robot and build a scene

The interactive URDF preview shows how the animation moves the robot. Pose controls let you arrange the robot visually and insert that pose into the timeline.

Robot models have their own configuration, including joint ranges, calibration, appearance and rendering settings. A sequence can specify its robot model, starting background, placement and camera. This allows different sequences to use different models and scenes.

The available models offer different balances of visual detail and rendering cost. The Lightweight model follows the CAD-based dimensions and joint pivots while simplifying geometry for faster rendering. Medium Weight and Full Detail provide additional detail.

Scenes can use a solid colour, an image background or a 3D URDF environment. Robot placement and camera movement can be animated, and scenery can change during a sequence.

For more elaborate performances, timeline props can be positioned in the scene, attached to a hand, released and moved again. Reusable grip poses help fit the fingers around props. Whiteboard markers can leave animated writing on a board, and compatible television screens can display images or video.

Supported robot effects include tread animation, laser actions and disassembly/reassembly, alongside the robot’s normal articulated controls.

## Assemble sequences into a show

A Movie combines saved sequences into an ordered performance. Sequences can be rearranged, repeated or assigned looping cues and triggers. This supports both continuous playback and presentations where the operator advances through prepared material.

Reusable sequences make it possible to build a library of greetings, reactions, gestures and spoken responses, then combine them into different shows.

## Perform in VR

The VR Player presents the robot, scenery and props at URDF scale. The VR Editor connects editing and performance capture to the VR session, allowing supported tracked body movements and controller input to drive the virtual robot.

Recorded VR takes can be reviewed and refined in the animation workflow. Microphone recording supports performances with synchronized speech, and buffered recording retains local takes for review and recovery.

## Use Johnny 5 in virtual meetings

Meeting mode turns the rendered robot into a live avatar. Webcam tracking moves its head and expressions, while microphone input animates the LED mouth. Audio response settings include gain, a noise gate and release time.

The presentation can use the current scene or a meeting-specific background, including a static corporate image. A clean rendered output window can be captured in OBS Studio, then sent through OBS Virtual Camera to meeting software such as Teams or Zoom. Speech uses the microphone selected in the meeting application.

## Control a physical desktop Johnny 5

Live Drive sends supported commands to a connected desktop robot. Combined webcam/controller modes allow facial movement and manual control during the same performance. A Stream Deck XL integration can trigger prepared sequences and play audio files.

Current physical control is intended for compatible tethered desktop Johnny 5 hardware. The Editor also exports animation JSON with sampled motion curves and physical control commands, providing a foundation for further robot integration.

## Share and reuse your work

Editable sequences and Movies can be exported as ZIP packages containing their associated audio, images, video and scene data. On another computer, import resolves their model references against installed robot and scenery models. URDF models can be distributed separately with their required meshes and animation assets.

<!-- Editorial note: “Steam Controller” follows the current application documentation. Confirm the intended Steam Deck controller setup before adding Steam Deck to the supported-device list. -->
