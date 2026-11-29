using System.Windows;
using System.Windows.Controls;

namespace ServoAnimator;

public partial class MainWindow
{
    private readonly HashSet<(ServoNames Servo, RobotControls? Control)> _inspectedControls = new();
    private AnimationDocument _inspectDocument;

    private void EnsureInspectDocument()
    {
        if (ReferenceEquals(_inspectDocument, _doc)) return;
        _inspectDocument = _doc;
        _inspectedControls.Clear();
    }

    private bool IsInspected(ServoNames servo, RobotControls? control) =>
        _inspectedControls.Contains((servo, control));

    private bool InspectIncludes(ServoCommand command) => _inspectedControls.Count == 0 ||
        IsInspected(command.Servo, command.Control) || IsInspected(command.Servo, null);

    private bool InspectIncludesCurve(ServoNames servo) =>
        _inspectedControls.Count == 0 || IsInspected(servo, null);

    private IEnumerable<ServoCommand> TimelineVisibleCommands => VisibleCommands.Where(InspectIncludes);

    private void InspectControl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box) return;
        (ServoNames Servo, RobotControls? Control) key;
        if (box.DataContext is CommandInspectorRow row) key = (row.Servo, row.Command.Control);
        else if (box.DataContext is ModifiedCommandControl control) key = (control.Servo, control.Control);
        else return;
        EnsureInspectDocument();
        if (box.IsChecked == true) _inspectedControls.Add(key);
        else _inspectedControls.Remove(key);
        RefreshInspectDisplay();
        e.Handled = true;
    }

    private void ClearInspect_Click(object sender, RoutedEventArgs e)
    {
        _inspectedControls.Clear();
        RefreshInspectDisplay();
    }

    private void RefreshInspectDisplay()
    {
        RefreshMarkers();
        RebuildSplineData();
        RefreshNamedGroupTracks();
        UpdateCommandsAtPointList();
    }
}
