# URDF Prop Library

In either J5 Studio Desktop or VR Editor, open **URDF Scene Setup → Background**, select a **3D URDF backdrop**, then open **Props / Prop Library**. Choose **One-button remote** and **Add to stage**. The remote is a 14 cm charcoal handset with one raised red button. Its base sits at the origin of its model, so a height of zero places it on the floor. The button is visual only.

Each instance has independent X and Y room coordinates, height above the floor, yaw, pitch, roll, and scale. Add the same model more than once if needed. Use **Update placement** to finish one object before selecting another, **Remove from stage** to remove an instance, or **Apply to setup** to preview the arrangement. Then use Scene Setup's **Apply** for the current setup, **Save Scene** for a reusable complete scene, or **Save Background Only** for a reusable background with those props. The source backdrop URDF is unchanged.

Use **Import URDF** in the prop window or open **URDF Prop Library** from the Animation Library menu. Imported URDFs and their referenced local OBJ/STL meshes and URDF texture files are copied into their own folder under **Config/LibraryProps**. A model can also use URDF primitive shapes. Resolve ROS package URIs to local files before importing. Library imports are independent of scene edits, so cancelling a placement leaves an imported asset in the library. Static scene props and timeline-controlled prop instances use this same library. Standalone VR uses its existing URDF material colors.

Props appear in live VR Editor scenes as part of the backdrop and in standalone VR when a sequence loads a saved 3D scene. Movie/sequence ZIPs reference installed prop models in the same manner as other installed URDF models. On another computer, copy the relevant **Config/LibraryProps** folders with their assets, or install the referenced URDF model separately. The built-in remote is added automatically when the library first opens or a saved scene first uses it.


## Props on the timeline

Add a **URDF Prop** command at the desired time, then choose **Props…**. The Prop Editor has an independent live preview. Use **Add prop** to create a named instance or **Use existing prop…** to control an instance introduced earlier in this sequence. Double-click the instance in the existing-prop picker. Multiple instances can have cues at the same timeline point.

Choose the library model and set position in metres, rotation in degrees, and scale. Drag in the preview to orbit, use the mouse wheel to zoom, and hold **Shift** while dragging to move the selected prop across the view. Numeric position and rotation fields allow precise placement. **Focus prop / grip** zooms into the selected object; **Whole robot** restores the preview camera. These adjustments affect the preview until **Apply to timeline** commits the command. Cancel discards the command and grip draft.

The available actions are **Place**, **Attach**, **Release**, **Hide**, and **Show**. Place sets a scene position. A positive **Move / align duration** animates from the previous position into that position; zero changes it immediately. Hide and Show retain the object's position and attachment. Use the same instance name for later actions on that object.

## Floor-standing props

**Placement type** records the intended use of a model: **Movable**, **Floor Standing**, or **Fixed Scenery**. **Keep on floor** controls floor contact and can be overridden for an unusual animation. The Mobile Whiteboard defaults to Floor Standing with Keep on floor enabled. Floor alignment uses the actual rotated and scaled geometry, so the feet stay on the floor even if the CAD origin is above or below them. Height is ignored while floor contact is enabled. Turning it off allows an object to be lifted or tilted freely.

Use **Save model placement defaults** to reuse these choices when adding this library model again. These defaults live beside the prop URDF in a `.prop.json` file. Advanced model authors can set `FloorContactZ` there to use a specific contact point in model coordinates instead of the geometry bounds. The static Scene Setup prop editor offers the same placement types and floor option.

## Pickup and grip editing

1. Place an instance in the scene at an earlier time. Animate the arm toward it using the usual arm controls.
2. At the pickup time, add URDF Prop, choose Props…, and use **Use existing prop…** to select that instance.
3. Choose **Attach** and **Left Hand** or **Right Hand**. **Keep current position when attaching** preserves its world position at pickup. Turn that option off to specify its position and orientation relative to the palm. **Center prop in selected hand** provides a starting alignment.
4. Use the position/rotation fields and the finger/thumb sliders to fit the grip. Scroll the editor's left panel to see all finger controls. The prop attaches after both wrist joints and follows wrist bending, wrist rotation, the arm, and robot movement. Finger movement adjusts the grip without moving the prop's anchor.
5. Leave **Write finger / thumb pose to timeline** checked to insert the edited finger controls as ordinary commands at this time. They remain individually editable and commit with the prop cue in the normal undoable command edit.
6. **Save grip preset…** stores the prop's palm-relative alignment and all of that hand's finger settings. **Load grip preset…** applies those settings to the selected instance. Grip presets default to Config/LibraryProps/Grips. A positive alignment duration blends the prop into a saved alignment; finger animation uses the usual timeline controls and spline options.

To put the prop down, add another cue on the same instance and choose **Release**. It stays at the hand's position and orientation at that release time. If Keep on floor is enabled, it is aligned to the floor there. Release does not simulate gravity. To move it somewhere else, use a later Place cue.

Timeline props retain their identities across background changes. Seeking backward or directly to a later time reconstructs their attachment and release state from the authored commands. Timeline props work in Desktop, the live VR Editor scene and standalone VR Player sequence/movie playback. Standalone playback evaluates placement, parent relationships, hand attachment/release, hide/show, marker colors and whiteboard ink using the shared timeline engine.

Timeline prop model references are included in sequence/movie package dependency lists. Copy or install the corresponding prop library models on another computer, as with existing static props. Grip data applied to the timeline is stored as normal finger commands and an embedded prop alignment, so playback does not depend on the original grip preset JSON.

## Live placement and parent props

Open the URDF Prop command and select an instance. X, Y, Height, Yaw, Pitch, Roll and Scale each have their own slider and numeric field. The preview updates immediately. Floor-standing props keep their bottom on the floor, with Height locked. Drag the preview to orbit, use the mouse wheel to zoom, or Shift-drag the selected prop. Apply to timeline keeps the edits; Cancel leaves the sequence unchanged.

To mount a marker on a whiteboard, choose Parent prop under Relative to and select the whiteboard instance. Its coordinates then describe offsets from the board. Moving or rotating the board moves the marker with it. An Attach action targeting a hand transfers ownership to that hand; Keep current position prevents a jump at pickup.


## True-scale VR playback

The VR Player preserves authored URDF dimensions at one metre per VR metre. Legacy robot-height normalization and scene scale overrides are ignored. This keeps the robot, props, scenery, finger grips and authored travel in the same coordinate system.
