namespace ServoAnimator;

public partial class MainWindow
{
    private MovieHardwareOutput _movieHardwareDefault = MovieHardwareOutput.UrdfOnly;
    private volatile bool _movieHardwareSuppressed;
    private bool _changingMovieCue;
    private bool DriveHardwareAllowed => LiveDrive && !_movieHardwareSuppressed;

    private bool MovieCueUsesHardware(int index) => index >= 0 && index < _movieItems.Count &&
        MovieHardwareRouting.Effective(_movieItems[index].HardwareOutput, _movieHardwareDefault) == MovieHardwareOutput.HardwareAndUrdf;

    private void SetMovieHardwareSuppressed(bool suppressed)
    {
        if (_movieHardwareSuppressed == suppressed) return;
        _movieHardwareSuppressed = suppressed;
        if (suppressed)
        {
            _hardwarePlaybackQueue.ClearPending();
            _timelineHardwareWasAllowed = false;
        }
        RefreshControllerOutputPermissions();
        _robotStatusRefresh = 0;
        RefreshRobotControlSummary();
    }

    private void MovieHardwareOutputRequested(int index, MovieHardwareOutput output)
    {
        if (_moviePlaybackActive || IsRunning || RecordingController || _meetingActive)
        {
            ShowStatus("Stop playback or recording before changing movie hardware output.");
            return;
        }
        if (index < 0)
            _movieHardwareDefault = output;
        else if (index < _movieItems.Count)
            _movieItems[index].HardwareOutput = output;
        RefreshMovieTimelineView();
    }
}
