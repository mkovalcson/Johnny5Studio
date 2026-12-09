using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ServoAnimator
{
    public partial class MainWindow
    {
        private List<ServoCommand> Snapshot() =>
            _doc.Commands.Select(c => c.Clone()).ToList();

        /// <summary>Push the current command list onto the undo stack.
        /// Called BEFORE every mutating timeline operation. Any new edit
        /// invalidates the redo history.</summary>
        private void PushUndo(string description)
        {
            _undoStack.Add(new UndoEntry(Snapshot(),
                string.IsNullOrWhiteSpace(description) ? "Edit timeline" : description.Trim(), _audioOffset, SplineServosEnabled(), CapturePrimaryAudio(), _doc.UrdfBackgroundFile, CaptureGroupMetadata(), _doc.UrdfRobotModelFile, _doc.UrdfSceneryModelFile, _doc.UrdfSequenceSetup?.ToJson() ?? ""));
            if (_undoStack.Count > UndoLimit) _undoStack.RemoveAt(0);
            _redoStack.Clear();
        }

        private void RestoreSnapshot(List<ServoCommand> snap, bool refresh = true, double? audioOffset = null, List<ServoNames> splines = null, PrimaryAudioSnapshot primaryAudio = null, string backgroundFile = null, GroupMetadata groups = null, string robotModelFile = null, string sceneryModelFile = null, string sequenceSetup = null)
        {
            RestoreGroupMetadata(groups);
            _doc.Commands = snap.Select(c => c.Clone()).ToList();
            if (backgroundFile != null) _doc.UrdfBackgroundFile = backgroundFile;
            if (robotModelFile != null) _doc.UrdfRobotModelFile = robotModelFile;
            if (sceneryModelFile != null) _doc.UrdfSceneryModelFile = sceneryModelFile;
            if (sequenceSetup != null) _doc.UrdfSequenceSetup = sequenceSetup.Length==0?null:BackdropCommand.Read(sequenceSetup);
            if (splines != null) ApplySplineSettings(splines);
            if (audioOffset.HasValue)
            {
                _audioOffset = audioOffset.Value;
                _doc.AudioStartOffsetSeconds = _audioOffset;
                Waveform.AudioOffset = _audioOffset;
            }
            if (primaryAudio != null) RestorePrimaryAudio(primaryAudio);
            if (refresh) RefreshAfterEdit();
        }

        private void Undo_CanExecute(object sender, System.Windows.Input.CanExecuteRoutedEventArgs e)
            => e.CanExecute = _undoStack.Count > 0;

        private void Redo_CanExecute(object sender, System.Windows.Input.CanExecuteRoutedEventArgs e)
            => e.CanExecute = _redoStack.Count > 0;

        /// <summary>Undo: current state goes to the redo stack, the top undo
        /// snapshot becomes the timeline.</summary>
        private void Undo_Executed(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
        {
            UndoSteps(1);
        }

        private void UndoSteps(int requestedSteps)
        {
            int steps = Math.Clamp(requestedSteps, 0, _undoStack.Count);
            if (steps == 0) return;

            string oldestDescription = _undoStack[^steps].Description;
            for (int i = 0; i < steps; i++)
            {
                UndoEntry entry = _undoStack[^1];
                _undoStack.RemoveAt(_undoStack.Count - 1);
                _redoStack.Add(new UndoEntry(Snapshot(), entry.Description, _audioOffset, SplineServosEnabled(), CapturePrimaryAudio(), _doc.UrdfBackgroundFile, CaptureGroupMetadata(), _doc.UrdfRobotModelFile, _doc.UrdfSceneryModelFile, _doc.UrdfSequenceSetup?.ToJson() ?? ""));
                RestoreSnapshot(entry.Commands, refresh: false, audioOffset: entry.AudioOffset, splines: entry.Splines, primaryAudio: entry.PrimaryAudio, backgroundFile: entry.BackgroundFile, groups: entry.Groups, robotModelFile: entry.RobotModelFile, sceneryModelFile: entry.SceneryModelFile, sequenceSetup: entry.SequenceSetup);
            }

            _restoringHistory = true;
            try { RefreshAfterEdit(); }
            finally { _restoringHistory = false; }
            CommandManager.InvalidateRequerySuggested();
            ShowStatus(steps == 1
                ? $"Undid: {oldestDescription}"
                : $"Undid {steps} actions through: {oldestDescription}");
        }

        private void UndoHistory_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            UndoHistoryMenuItem.Items.Clear();
            int count = Math.Min(10, _undoStack.Count);
            if (count == 0)
            {
                UndoHistoryMenuItem.Items.Add(new MenuItem
                {
                    Header = "No actions to undo",
                    IsEnabled = false,
                });
                return;
            }

            for (int steps = 1; steps <= count; steps++)
            {
                UndoEntry entry = _undoStack[^steps];
                var item = new MenuItem
                {
                    Header = $"{steps}. {entry.Description.Replace("_", "__")}",
                    ToolTip = steps == 1
                        ? "Undo this action"
                        : $"Undo this action and the {steps - 1} newer action(s)",
                    Tag = steps,
                };
                item.Click += UndoHistoryItem_Click;
                UndoHistoryMenuItem.Items.Add(item);
            }
        }

        private void UndoHistoryItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem { Tag: int steps })
                UndoSteps(steps);
        }

        /// <summary>Redo: puts the last undone change back.</summary>
        private void Redo_Executed(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
        {
            if (_redoStack.Count == 0) return;
            UndoEntry entry = _redoStack[^1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            _undoStack.Add(new UndoEntry(Snapshot(), entry.Description, _audioOffset, SplineServosEnabled(), CapturePrimaryAudio(), _doc.UrdfBackgroundFile, CaptureGroupMetadata(), _doc.UrdfRobotModelFile, _doc.UrdfSceneryModelFile, _doc.UrdfSequenceSetup?.ToJson() ?? ""));
            if (_undoStack.Count > UndoLimit) _undoStack.RemoveAt(0);
            _restoringHistory = true;
            try { RestoreSnapshot(entry.Commands, audioOffset: entry.AudioOffset, splines: entry.Splines, primaryAudio: entry.PrimaryAudio, backgroundFile: entry.BackgroundFile, groups: entry.Groups, robotModelFile: entry.RobotModelFile, sceneryModelFile: entry.SceneryModelFile, sequenceSetup: entry.SequenceSetup); }
            finally { _restoringHistory = false; }
            CommandManager.InvalidateRequerySuggested();
            ShowStatus($"Redid: {entry.Description}");
        }
    }
}
