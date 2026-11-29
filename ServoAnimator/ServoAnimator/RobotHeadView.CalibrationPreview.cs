namespace ServoAnimator;

public sealed partial class RobotHeadView
{
    // URDF Model Configuration's Servo Position preview owns the model while
    // that window is open: it is shown even in pose-edit mode or with URDF
    // drive off, snaps past speed-calibrated motion, and is not refused by
    // the collision safeguard. The editor restores the timeline pose on close.
    private bool _calibrationPreview;

    internal bool UsesUrdfConfiguration(UrdfConfiguration configuration) => ReferenceEquals(_urdfConfiguration, configuration);

    internal void ApplyCalibrationPreview(ServoNames servo, RobotControls? child, double value) =>
        ApplyCalibrationPreview(new[] { (servo, child, value) }, false);

    /// <summary>Apply held preview values in one batch. <paramref name="calibrationChanged"/>
    /// re-maps everything already shown after an in-place calibration edit (the cheap
    /// equivalent of SetUrdfConfiguration with the same object). Collisions are checked
    /// once, throttled, instead of after every control.</summary>
    internal void ApplyCalibrationPreview(IEnumerable<(ServoNames Servo, RobotControls? Child, double Value)> items, bool calibrationChanged)
    {
        bool editing = _poseEditEnabled, drive = _urdfDriveEnabled, snap = SnapCalibratedMotion, preview = _calibrationPreview, suppressed = _suppressCollisionRefresh;
        long before = _poseRevision;
        try
        {
            _poseEditEnabled = false; _urdfDriveEnabled = true; SnapCalibratedMotion = true; _calibrationPreview = true; _suppressCollisionRefresh = true;
            if (calibrationChanged)
            {
                InvalidatePoseCaches();
                foreach (var position in _bodyPositions.ToArray()) ApplyBodyControl(position.Key, position.Value);
            }
            foreach (var (servo, child, value) in items)
            {
                if (child.HasValue) SetChildServo(servo, child.Value, value, true);
                else SetServo(servo, value);
            }
        }
        finally
        {
            _poseEditEnabled = editing; _urdfDriveEnabled = drive; SnapCalibratedMotion = snap; _calibrationPreview = preview; _suppressCollisionRefresh = suppressed;
        }
        if (_poseRevision != before && !suppressed) { UpdatePoseOverlayLayout(); RefreshCollisionState(allowThrottle: true); }
    }
}
