# Build a movie and run cues

Stop timeline playback completely before opening Help.

## Build a movie and run cues

1. Create/open a Movie, then insert Sequence files into the Movie Timeline.
2. Drag blocks to reorder them or use their context-menu operations. Remove a sequence from the movie without deleting its file.
3. Set looping cues where needed and Save Movie. Save any edited Sequence separately.
4. For many numbered audio files, use File > Create Movie from Audio Files and review the generated sequence order.
5. Start the movie. If background arrows are wanted, enable Movie Playback in Focus Control.

Expected result: a saved cue list. Background arrows stay reserved until the movie transport is released; the Focus Control topic explains each key.

## Switch between the physical robot and URDF

Right-click a movie block and choose **Hardware Output**. **URDF Only** previews the animation and leaves physical movement and lighting at their last commanded state. **Hardware + URDF** also sends that block to connected hardware if **Drive HW** is armed. **Use Movie Default** inherits the setting under **Movie Default Output**. New and older movies without a saved setting start with **URDF Only**.

A blue TV marks URDF Only. An amber Johnny 5 head plus TV marks Hardware + URDF. Hover for the effective setting and check the transport's **HW ON/OFF** status during playback. Changing block output requires stop. Save the movie to keep the settings.

For a filmed handoff, end the physical cue in a deliberate pose and start the virtual cue at the same pose. Set the return cue to Hardware + URDF, starting from the pose where the physical robot was left, and start it when ready.

For saving and export choices, see [Save, export and reuse your work](Saving.md).
