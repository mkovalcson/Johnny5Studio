# Follow mode: controllers and tuning

In VR, open **Follow / Record · Body movements → Follow my movements / re-center**. Stand upright with arms relaxed and release the trigger while tracking starts. If the editor is busy, Follow waits up to 10 seconds: pause playback and close any editor dialogs. If the timeline or cursor changes during Follow, re-center before resuming.

Follow has two modes. **Movement** (the default) drives Johnny with your body and the sticks. **Hand** keeps your body driving his arms, head and torso, but the sticks work his hands instead. Either trigger switches between them, and a voice says which mode you are in. Your physical walking or turning does not move Johnny's base.

## Controller cheat sheet

To see this sheet in the headset, choose **View the controller cheat sheet** in **Left B → Selections** or in the **Body calibration and motion following** menu. It opens as a floating window: hold Trigger on its title bar to move it, and point at **×** and pull Trigger to close it. While your controller points at the window, its trigger works the window, not Follow.

### While following (Movement mode)

| Control | Left controller | Right controller |
|---|---|---|
| Stick | Drive Johnny: forward/back, turn his base | Move and turn yourself |
| Stick click | Raise or lower the laser (laser showing) | Finger tracking on / off |
| Trigger | Switch Movement ↔ Hand mode * | Switch Movement ↔ Hand mode * |
| A | Mirrored ↔ Unmirrored (starts Mirrored) | Main menu |
| B | Open or close Selections | Stop Follow (Johnny holds his pose); Back in menus |

\* When the laser is lowered, either trigger fires a laser preview instead; the preview does not add a timeline command. The trigger switches modes only when both controllers are tracked and no menu is open.

### Hand mode

Each stick works one of Johnny's hands: the left stick his left hand and the right stick his right, swapped when Mirrored. In Hand mode the sticks don't drive Johnny or move you.

| Stick | Johnny's hand |
|---|---|
| Forward / back | Opens or closes gradually (about two-thirds of a second from open to closed) |
| Hard left | Point: upper finger straight, lower finger and thumb curled |
| Hard right | Fist |
| Pull back from a Point or Fist | Lets go; forward and back then open and close the hand again |

A Point or Fist from the stick holds that wrist straight. Its roll still follows your controller.

### Your real hands

With finger tracking on (the default), your fingers drive Johnny's fingers and thumbs in Movement mode.

| Gesture | Johnny |
|---|---|
| Point: index straight, middle finger and thumb curled | His upper finger straightens and points; the lower finger and thumb curl. The point holds until your index finger curls well past halfway. |
| Fist: curl your thumb and fingers | His hand closes. |
| Wrist during a point or fist | His wrist holds straight (no bend); it still rotates with your wrist. |

Click the right stick to turn finger tracking off. His hands then go to their neutral pose, or keep the last pose you set in Hand mode. Entering Hand mode with tracking on starts from wherever your fingers had his hands, so nothing jumps.

### Glove displays

The left glove shows the time, **FTracking: On** or **Off** (yellow when off), and the A and B labels. The right glove shows **Movement** or **Hand** and the A and B labels. Pointer rays stay hidden while following, and return for menus and the cheat sheet window.

## Settings and tuning

Follow settings can use the editor's loaded 3D backdrop or hide it. The overhead status is hidden by default, but a tracking interruption can still display a status message. **Waist swivel from body tracking is off by default**: the timeline keeps control of it. Turn it on to let agreed headset and controller yaw swivel the waist without turning the base. The switch also applies during recording; arming the Torso group alone does not turn waist tracking on.

In **Left B → Neutral pose defaults**, set where each tracked joint rests in your measured stance. On a crouch or forward bend the neck lowers first, then the chest and waist bend. [Smoothing, Input Scaling and Travel Extents](VR-Follow-Input-Tuning.md) explain the separate adjustments. A point's or fist's straight wrist pitch ignores wrist-pitch neutral and tuning; wrist roll keeps them. **Follow speed sliders** control how fast joints can respond; paired arm speeds apply to both sides, and the main page includes all fingers and thumbs plus separate wrist roll, wrist pitch, arm twist, elbow and shoulder rotation.

[Record and overdub](VR-Rehearsal-Panel.md) from the compact panel. Hand mode and finger tracking carry on into a recording started while you follow. Neck Turn/Nod/Tilt are one capture group, off by default; neck lift is part of Torso. [TipToe](UrdfTipToe.md) is a posed or keyed control and is not mapped to body tracking.
