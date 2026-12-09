> Sequence defaults are now edited in **Sequence Setup**. Background and scene cues on the timeline take over at their own times. Scene presets never choose a robot model. See [Sequence setup and scene presets](SequenceSetup.md).

# Build a scene and animate the robot

Stop timeline playback completely before opening Help.

## Load and frame the full-body robot

1. Open **Setup…** beside the sequence name. Choose **Light Weight**, **Medium Weight**, or **Full Detail** under **Robot model**, then choose **Apply to sequence**.
2. Reopen **Setup…** and choose **Edit starting background, camera and placement…**. Adjust the **Robot framing** and **3D URDF stage** tabs, choose **Apply changes**, then **Apply to sequence**, then **Save Sequence**.
3. Open URDF Configuration > Body. Green icons and paired Left/Right controls identify the joints; use the circular range editors and preview sliders.
4. Add B_ commands on the timeline. Use negative finger curl to open the nearly closed neutral hand; the closing-plane stop constrains combined bends.
5. To animate placement or framing, add the relevant URDF movement or camera commands at the cursor. Save the sequence to keep those commands.

Expected result: body and framing commands animate only the URDF. Model settings and sequence commands are saved separately.

## Drive through a 3D stage

1. Open **Setup… > Edit starting background, camera and placement…**. Set the background mode to **3D URDF** in **Background**. In **3D URDF stage**, select **Choose backdrop URDF…**, set the movement mode and check floor alignment. Choose **Apply changes**, then **Apply to sequence**.
2. Choose **Robot Centric** to anchor the robot on screen, or **Room Centric** for room perspective. To change scenery later, add **Change Background** at the desired time.
3. Add Track Forward 100 at the start and Track Forward 0 two seconds later.
4. Add URDF Spin 0 at the start and URDF Spin 90 at the end; enable Spline on Spin for a moving turn.
5. Preview, then save. Use negative Track Forward to reverse.

Expected result: the robot travels relative to its front. Treads and rear casters animate on a compatible model. Robot Centric moves the scenery around the robot; Room Centric changes apparent size with distance. Scenery does not provide wall collision avoidance.

## Present TV media or collapse the robot

For TV, load compatible scenery, then insert URDF TV Front, TV Show and URDF TV Return. Use each Build… window to set camera travel and media options. Preview the whole segment, including the return.

For collapse, add Disassemble with a compatible full-body model. Build… selects forward collapse or reverse reassembly and effect speed. Add a later reverse action to reassemble. See the dedicated effect topics for asset requirements and playback behavior.

For saving and export choices, see [Save, export and reuse your work](Saving.md).
