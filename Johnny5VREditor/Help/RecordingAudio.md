# Recording Audio

In Record from Controller / Webcam, check Record Audio and select a microphone. Refresh microphones rescans currently connected input devices. Selecting a microphone starts level monitoring, even before a take; it does not yet write audio to disk.

The peak meter shows dBFS: values closer to 0 are louder. CLIP latches red when samples reach the clipping threshold; click it to clear. Adjust the microphone’s Windows/input gain or your distance to avoid clipping. The window does not provide an input gain control for recorded WAV data. Meeting mouth gain is a separate visual adjustment.

## Files and timing

Capture is mono, 44.1 kHz, 16-bit PCM WAV. Unsupported device formats are reported. Name/save the sequence before arming an audio take. Files are created beside the sequence, named SequenceName_Take1.wav, SequenceName_Take2.wav, and so on without overwriting existing files. An available number can be reused after its discarded file is deleted.

Audio starts with the take, not when Ready to Record is pressed. A provisional Play command is added at the starting cursor. That command is excluded from current playback while its WAV is being written, preventing the recording from playing back into itself. Other existing timeline audio may still play; headphones help avoid microphone pickup.

Audio takes temporarily run the timeline at 100% speed so speech and motion share the same time base. Closing the recording window restores the previous playback speed.

## Review and cleanup

Replay Recording includes the take’s audio. Keep Take retains the WAV and its Play command alongside the movement edit. Discard / close removes that take’s WAV and Play command. Undo after Keep removes the timeline edit but leaves the WAV available for Redo. A microphone failure stops the take for review; reconnect/reselect the input before retrying.

Selecting or remembering a microphone can start monitoring when the recording window opens. Closing the window releases capture. No video file is recorded by this option.

## Reversible audio trims

Right-click an audio file's timeline handle to open Audio timing. Timeline start still moves the handle and following commands. **Skip to** and **End at** use seconds within the original audio file. Skip to initially suggests the current timeline cursor time (limited to the file length); End at initially uses the file's end. The waveform and sound reflect the committed bounds without modifying the WAV.

Each **Commit** button applies its value and scrub checkbox, then locks that row. Click it again to unlock the row; edit and click Commit once more to apply. Closing ignores uncommitted edits. Use Skip to = 0 or End at = the full file length to restore the full audio range.

**Scrub commands before skip to** hides commands before the source-file Skip to position and shifts the remaining associated commands left by the skipped duration. **Scrub commands after end at** hides associated commands after the source-file End at position. Hidden commands remain stored with the audio handle, survive sequence save/reopen, and do not play. Reducing Skip to, increasing End at, or disabling the corresponding scrub checkbox restores them. No commands or audio samples are deleted. Each commit is undoable; save the sequence normally to persist it.

New audio recordings are linked to their recorded commands, independently of command grouping. For older files without take links, the first scrub adopts unassigned non-audio commands from the audio handle up to the next audio handle. Commands linked to a different take are not affected. Removing an audio handle also removes its stored hidden commands (Undo restores the handle and archive).

The Sequence bar shows **Audio +seconds** beside the cursor time: elapsed timeline time since the most recent audio handle, matching that handle's color. This is time since the handle, not the source-file position after a skip.

## Automatic Johnny 5 voice conversion

Enable **Automatically Convert Voice when Recording Finishes and you select "Keep Take"** under Record Audio to convert a retained take. This setting is remembered. Conversion starts only after **Keep Take**, after the WAV has been finalized; stopping or replaying a take does not start conversion, and discarded takes are not converted.

The checkbox opens **Applio Configuration** directly below it. Set the installation in **Config → Set Paths…** or browse from this panel to update the same Applio folder setting. Choose a folder under Applio's logs and select its .pth voice model and .index file. The model and index default to ShortCircuit1. Pitch ranges from −24 to +24 semitones and defaults to 0.

The editor runs Applio in the background without requiring its browser window. When conversion succeeds, the Play cue automatically switches to the converted WAV at the same timeline position. The original stays on disk. Save the sequence to store the two audio references and the model, index and pitch used. A failed conversion leaves the active cue unchanged.

## Compare or redo a voice conversion

Right-click an audio handle and choose **Convert Voice with Applio…**. The dialog starts with the recording defaults or the settings used for the cue's previous conversion. It always reconverts from the original when that source is recorded in the sequence. An older _j5 WAV can use its original sibling WAV if present. Earlier files without conversion metadata use the current recording defaults.

After conversion, play the original and the new WAV, then choose **Use original** or **Use converted**. Choosing either keeps both references and the conversion settings. Closing the dialog leaves the cue unchanged. Each new result has its own file if a converted file already exists. Movie and Sequence ZIPs include both referenced audio versions.


## Replace processed speech

Both primary and additional audio handles offer **Special Audio Replace…**. It can replace audio alone or use a Command Update JSON to retime following animation. See **Special Audio Replace** for the workflow, format and trim restrictions.
