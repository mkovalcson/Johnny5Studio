# VR rehearsal panel

In the VR Editor, open **Playback → Compact transport panel**. You can also start Record or Overdub from the body recording menu, which brings up the rehearsal panel automatically. The panel can be moved by its top bar while idle.

1. Choose **Record** or **Overdub** from the current timeline cursor. For Overdub, the cursor must be before the end of the sequence. Capture uses the armed groups from **Choose recording groups**; the three tracked head axes remain off by default.
2. Release the trigger and stand upright with arms relaxed. Once tracking is ready, the panel counts down **3, 2, 1**. Cancel or press Right B to abort before it starts.
3. The panel shows the recording duration. Select **Stop** or press Right B to review the draft.
4. **Replay** plays the draft at 1× with existing sequence audio and unarmed motion. It stops at the end of the take, or use the panel's Stop. The original cursor and playback rate return after replay. The draft stays available for repeated review.
5. **Keep** adds the take as one undoable timeline edit; save the sequence afterward. **Discard** clears the draft without writing commands.

Replay uses temporary playback data and does not drive physical hardware. The scene bridge update requires the matching VR Player and VR Editor from the same package. Existing Config, calibration and sequence files are not replaced.


## Record microphone audio with VR body motion

Open **Body recording / overdub → Microphone and Applio settings…** in the headset, or **Config → VR Body Recording Audio…** in the VR Editor. Turn on microphone capture, select a device, and save the settings. The microphone is off by default. Save and name the sequence before starting a voice take.

With **Overdub**, the existing sequence plays while the microphone records. Use headphones to keep that audio out of the mic. The draft replay previews the captured voice using the editor's usual single-source audio playback, where the latest active cue wins. Keep adds the new audio and body commands to the timeline without deleting existing audio cues; if a Play cue occupies the recording start, the new voice cue starts at the next free millisecond.

Enable **Automatically Convert Voice when Recording Finishes and you select "Keep Take"** to process the recorded microphone WAV in Applio. Keep finalizes the draft and starts conversion in the background. The converted WAV replaces the active cue when ready, and the source WAV is retained. Right-click a recorded audio handle and select **Convert Voice with Applio…** to preview alternatives or retry with a different pitch. Save the sequence after the cue updates. Sequence and Movie exports include the referenced original and converted files.
