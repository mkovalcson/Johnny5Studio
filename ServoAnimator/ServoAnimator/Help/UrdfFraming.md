# Robot, background and placement

Open **Config > Sequence Setup…** or **Setup…** beside the sequence name. Select the robot by name, then select **Edit starting background, camera and placement…**. When finished, choose **Apply to sequence** and use **File > Save Sequence**.

The installed robot list comes from **Config/Models/Robots**. To inherit the editor model choose **Use editor model**. A different robot may need its own framing and calibration. See [Sequence setup and scene presets](SequenceSetup.md).

## Background

Choose a background type and configure it directly. The available controls depend on the selected type:

- **Studio:** the standard viewport background.
- **Solid color:** enter a color or choose Chromakey Green.
- **Image:** import an image. It fits proportionally inside the viewport, with the whole image visible and one dimension filling the view.
- **Moving image:** animate the image with smooth random pan, zoom and optional rotation.
- **3D URDF scenery:** choose the scenery URDF, separate from the robot URDF.

Only settings relevant to the selected type appear. Image selection starts in Config/Backdrops when that folder exists and accepts files from anywhere. The selected image is copied into Config/Backdrops and referenced relative to Config. Selecting the same unchanged file reuses its copy; different images with the same name and changed source files receive separate copies. The original file is preserved. When applying a saved reference, an image already inside Config stays in its folder. An external image is imported into Config/Backdrops. Static images are centered without cropping or distortion, leaving margins when the viewport has a different shape. The robot scales with the fitted image, and horizontal/vertical placement uses the image area. Saved zoom, orbit and placement values are retained. Older static-image Stretch, Cover and Tile settings now use this proportional fit as well. Moving images and 3D URDF scenery retain their existing framing.

Moving-image settings include speed, background frame-rate cap, minimum/maximum zoom, pan amount, target interval, random seed, gentle rotation and 180-degree swaps. Minimum zoom is 100%; safe pan/rotation coverage prevents empty edges. A repeated seed and settings reproduce the motion. The background frame-rate cap is independent of robot rendering.

Moving backgrounds update within the shared visual frame cycle, after robot animation
and before Direct3D synchronization/drawing. The default cap remains 15 fps and can be
set from 1 to 60 fps. The cap controls how often motion is sampled; motion speed uses
elapsed visible-frame time. Late frames skip to the current position, and hidden time
is excluded when the view resumes.

Use **Choose background preset…** in Sequence Setup to reuse existing scenery. The preset preserves the sequence robot, camera and room position.

**Clean view when undocked** hides viewport controls, fps, the legend and collision warnings in the undocked view. Camera locking is controlled separately.

## Robot Position

### Orientation and room placement

- **Spin:** cumulative degrees around the neck; values can continue beyond one revolution. Enter a value or use the fine-adjustment slider.
- **Roll / tilt sideways:** clockwise/counterclockwise roll, from −360 to +360 degrees.
- With a 3D background: robot X/Y in metres, heading in degrees, movement mode and floor alignment.

Under Movement and floor alignment, Keep robot framed (Robot Centric) keeps the robot framed while scenery moves around it. Move robot through room (Room Centric) uses perspective: moving toward the camera makes the robot larger, and the camera follows near the edges. Floor alignment can be detected from the scenery or set manually.

## Camera

- Horizontal and vertical framing use viewport percentages. Positive horizontal moves right; positive vertical moves down, including below the window.
- Camera Zoom starts at 10%; 100% is the original camera distance. Opening the window does not alter the current zoom.
- The **Robot framing** tab stores yaw and pitch in radians.
- For 3D scenery, Background camera controls adjust pan, zoom, view yaw and the edge-follow margin. In Robot Centric mode, background zoom keeps the robot's screen size.

Use the starting setup controls to set a repeatable view. In the main viewport, drag or scroll to orbit or zoom while checking the result.

To animate placement or framing, add the relevant numeric URDF commands at each cue time and save the sequence. These commands affect the virtual scene.

For smooth motion, add start and end values for each numeric placement or camera command and enable its Spline. URDF curves are dotted and scaled into the graph's −100…+100 display range; hover a point to see its native value. Distances for new background pan/floor commands and room X/Y are stored in centimetres; angles use degrees and zoom/margin use percentages. Discrete choices such as the model, background type, movement mode and automatic floor detection use starting settings or a timeline cue. Break Spline holds the starting value until the next command and hides the displayed segment.

## Reuse a setup

Use **Animation Library > Manage Library Scenes…** for scene presets and **Manage Library Backgrounds…** for background presets. The sequence’s **Setup…** window offers **Choose background preset…** and **Apply scene preset…** for starting settings. To apply a preset later in the sequence, insert **Apply Scene Preset** at the cursor and select the components to apply.

Presets reference installed scenery files. Keep the URDF and its mesh folders together when transferring a project.
