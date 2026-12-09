# Sequence setup and scene presets

Open **Config > Sequence Setup**, the **Setup…** button beside the sequence's background selectors, or **Animation Library > Sequence Setup**. These open the same settings.

The sequence owns its robot model and starting background, camera, placement and props. Save the sequence to keep those choices. The starting-background type picklist shows either the 3D URDF scenery selector or the 2D image selector. Use Setup for solid color and detailed starting settings.

## Robot models and configuration

The robot list shows installed models from **Config/Models/Robots**. The built-in names are **Light Weight**, **Medium Weight**, **Full Detail**, **Head Only**, and **Early LowPoly**. The list only shows models available in your Config folder. **Use editor model** follows the editor selection.

The selected model loads its corresponding URDF configuration. The same timeline value from −100 to +100 maps through that model’s configured joint range. Use **Config > URDF Model Configuration** to adjust the selected robot’s calibration or **Default accessory** (**None**, **Toolbox**, or **Laser**). Accessories and moving parts depend on the installed model.

To move a project to another computer, install its robot and scenery models first, then import its Sequence or Movie ZIP. The project package keeps the model references. See [Save, export and reuse your work](Saving.md).

If the saved robot is missing when you open a sequence, choose an installed robot and select **Assign to sequence**. Use **File > Save Sequence** to keep the replacement. **Choose later** keeps the original reference. To install or update a model, use **File > Import URDF Model ZIP…**. Review files marked for replacement and select **Proceed**.

## Timeline changes

**Change Background** (URDFBackground) changes the background at its timeline time. The new background remains active until another cue changes it. It preserves robot model, placement, camera and separately placed props. Seeking backward restores the settings that applied at that time.

**Apply Scene Preset** (LoadBackdrop) offers independent Background, Camera / framing, Robot starting position and heading, and Placed props choices. Background only is the default for new scene inserts. Full setup applies all four staging components. Neither option changes the robot model.

Existing saved scenes and commands remain readable. Old full-scene commands retain their original background, camera, placement and props behavior, but their stored robot model is ignored. Existing scenery selections are now starting defaults; timeline cues take precedence.

## Libraries and rendering

Background presets contain scenery or an image and background-specific settings. Scene presets additionally contain recommended camera, placement and props. Newly saved presets do not contain a robot model.

Applying a library preset to the sequence updates its starting defaults, not a timeline command. To insert a change at the cursor, add Change Background or Apply Scene Preset to the timeline.

Renderer, lighting and image quality remain in **Config > URDF Render Settings**. The bottom status bar reports when a robot model is loading and restores its normal status when loading completes.
