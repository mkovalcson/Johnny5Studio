using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace ServoAnimator;

public partial class MainWindow
{
    private sealed record MovieFileIssue(string SequencePath, AnimationDocument Document, string OriginalHash,
        MissingSequenceFile Reference, string Diagnostic = null)
    {
        internal bool IsRepairable => Reference != null || Diagnostic == null;
        internal RepairFileKind Kind => Reference?.Kind ?? RepairFileKind.Sequence;
        internal string MissingPath => Reference?.Path ?? SequencePath;
        internal string Location => Reference?.Location ?? Diagnostic ?? "Sequence file missing";
    }

    private void CheckMovieFiles_Click(object sender, RoutedEventArgs e)
    {
        if (IsRunning || RecordingController || _meetingActive || !ApplyOpenCommandEditor()) return;
        if (_movieItems.Count == 0)
        {
            ShowStatus("Open a movie or add a sequence before checking its files.");
            return;
        }
        CheckMovieFiles();
    }

    private bool CheckMovieFiles(string continueLabel = null)
    {
        string root = ConfigRoot;
        var activeDocument = _doc;
        string activePath = _jsonPath;
        var editablePresets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<MovieFileIssue> Scan(Window owner = null)
        {
            var paths = _movieItems.Select(item => item.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return LoadingWindow.Wait(owner ?? this, Task.Run(() => FindMovieFileIssues(paths, root, activePath, activeDocument, editablePresets)),
                "Checking files referenced by every movie sequence…");
        }

        var issues = Scan();
        if (issues.Count == 0)
        {
            if (continueLabel == null) ShowStatus("All movie files were found.");
            return true;
        }

        var dialog = new Window
        {
            Title = "Movie file check", Owner = this, Width = 900, Height = 450,
            MinWidth = 600, MinHeight = 280, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        var panel = new DockPanel { Margin = new Thickness(16) };
        dialog.Content = panel;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(status, Dock.Top);
        panel.Children.Add(status);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);

        var list = new ListBox();
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        panel.Children.Add(list);

        var repair = new Button { Content = "Locate replacement…", IsEnabled = false, Margin = new Thickness(4) };
        var proceed = new Button { Content = continueLabel, Margin = new Thickness(4) };
        var close = new Button { Content = continueLabel == null ? "Close" : "Cancel", IsCancel = true, Margin = new Thickness(4) };
        actions.Children.Add(repair);
        if (continueLabel != null) actions.Children.Add(proceed);
        actions.Children.Add(close);
        proceed.Click += (_, _) => dialog.DialogResult = true;
        list.SelectionChanged += (_, _) => repair.IsEnabled = list.SelectedItem is ListBoxItem { Tag: MovieFileIssue { IsRepairable: true } };

        void RenderIssues()
        {
            status.Text = issues.Count == 0 ? "All movie files were found." :
                "Select a missing file to locate a replacement. You can review the affected sequences before applying it.";
            list.Items.Clear();
            foreach (var group in issues.GroupBy(issue => issue.SequencePath, StringComparer.OrdinalIgnoreCase))
            {
                list.Items.Add(new ListBoxItem
                {
                    Content = ConfigPathService.Reference(root, group.Key), FontWeight = FontWeights.SemiBold, IsEnabled = false
                });
                foreach (var issue in group)
                    list.Items.Add(new ListBoxItem
                    {
                        Content = new TextBlock
                        {
                            Text = $"    {ConfigPathService.Reference(root, issue.MissingPath)} — {issue.Location}",
                            TextWrapping = TextWrapping.Wrap
                        },
                        Tag = issue,
                    });
            }
            if (continueLabel != null) proceed.Content = issues.Count == 0 ? "Continue" : continueLabel;
        }

        repair.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: MovieFileIssue selected } || !selected.IsRepairable) return;
            var matches = issues.Where(issue => issue.IsRepairable && issue.Kind == selected.Kind &&
                string.Equals(issue.MissingPath.Replace('/', '\\'), selected.MissingPath.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase)).ToArray();
            bool attempted = false;
            try
            {
                string source = ChooseRepairFile(dialog, root, selected.Kind, selected.MissingPath, selected.Location);
                if (source == null) return;
                bool? repairAll = ReviewMovieRepair(dialog, root, matches, selected, source);
                if (repairAll == null) return;
                if (repairAll == false)
                    matches = matches.Where(issue => PathsEqual(issue.SequencePath, selected.SequencePath)).ToArray();

                attempted = true;

                string replacement = LoadingWindow.Wait(dialog, Task.Run(() => ImportRepairFile(root, selected.Kind, source)),
                    "Preparing replacement file…");
                if (selected.Kind == RepairFileKind.Sequence)
                {
                    string file = ConfigPathService.Resolve(root, replacement);
                    double duration = SequenceDurationFromPath(file);
                    string description = SequenceDescriptionFromPath(file);
                    foreach (var item in _movieItems.Where(item => PathsEqual(item.FilePath, selected.SequencePath)))
                    {
                        item.FilePath = file;
                        item.DurationSeconds = duration;
                        item.Description = description;
                    }
                }
                else
                {
                    foreach (var group in matches.GroupBy(issue => issue.SequencePath, StringComparer.OrdinalIgnoreCase)
                                 .OrderBy(group => ReferenceEquals(group.First().Document, activeDocument)))
                    {
                        var first = group.First();
                        if (ReferenceEquals(first.Document, activeDocument))
                        {
                            PushUndo("Repair missing " + Path.GetFileName(selected.MissingPath));
                            foreach (var issue in group) issue.Reference.Assign(replacement);
                            _sequenceAssetRoot = null;
                            RefreshAfterEdit();
                        }
                        else
                            SaveMovieSequenceRepair(root, first, group, replacement);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(dialog, "Repairs already completed are kept.\n\n" + ex.Message,
                    "Could not finish repair", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                if (attempted)
                {
                    RefreshMovieTimelineView();
                    issues = Scan(dialog);
                    RenderIssues();
                }
            }
        };
        RenderIssues();
        _repairWindowOpen = true;
        try { return dialog.ShowDialog() == true; }
        finally { _repairWindowOpen = false; }
    }

    private bool? ReviewMovieRepair(Window owner, string root, MovieFileIssue[] matches, MovieFileIssue selected, string source)
    {
        var dialog = new Window
        {
            Title = "Review movie file replacement", Owner = owner, Width = 650, Height = 360,
            MinWidth = 500, MinHeight = 260, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        var panel = new DockPanel { Margin = new Thickness(16) };
        dialog.Content = panel;
        var explanation = new TextBlock
        {
            Text = "Use " + Path.GetFileName(source) + " for " + Path.GetFileName(selected.MissingPath) + "?",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        };
        DockPanel.SetDock(explanation, Dock.Top);
        panel.Children.Add(explanation);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var selectedOnly = new Button { Content = "Repair this sequence", Margin = new Thickness(4) };
        selectedOnly.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(selectedOnly);
        bool all = false;
        if (matches.Select(issue => issue.SequencePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            var everything = new Button { Content = "Repair all listed sequences", Margin = new Thickness(4) };
            everything.Click += (_, _) => { all = true; dialog.DialogResult = true; };
            buttons.Children.Add(everything);
        }
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(4) });
        panel.Children.Add(new TextBox
        {
            Text = string.Join(Environment.NewLine, matches.GroupBy(issue => issue.SequencePath, StringComparer.OrdinalIgnoreCase)
                .Select(group => ConfigPathService.Reference(root, group.Key) +
                    (group.First().Document == null ? " — movie reference, save the movie"
                    : group.First().OriginalHash == null ? " — open sequence, save when ready"
                    : " — saved to disk when applied"))),
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
        return dialog.ShowDialog() == true ? all : null;
    }

    private static void SaveMovieSequenceRepair(string root, MovieFileIssue first, IEnumerable<MovieFileIssue> issues, string replacement)
    {
        string path = ConfigurationAssets.Destination(root, ConfigPathService.ToRelative(root, first.SequencePath));
        if (ProjectPackage.HashFile(path) != first.OriginalHash)
            throw new IOException("The sequence changed since the report was prepared. Review it again before repairing " + first.SequencePath);
        foreach (var issue in issues) issue.Reference.Assign(replacement);

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            first.Document.Save(temporary);
            if (ProjectPackage.HashFile(path) != first.OriginalHash)
                throw new IOException("The sequence changed while preparing the repair: " + first.SequencePath);
            File.Replace(temporary, path, null);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private List<MovieFileIssue> FindMovieFileIssues(IEnumerable<string> paths, string root, string activePath,
        AnimationDocument activeDocument, HashSet<string> editablePresets = null)
    {
        var issues = new List<MovieFileIssue>();
        foreach (string path in paths)
        {
            if (!File.Exists(path))
            {
                issues.Add(new(path, null, null, null));
                continue;
            }
            try
            {
                bool active = PathsEqual(path, activePath);
                string hash = active ? null : ProjectPackage.HashFile(path);
                var document = active ? activeDocument : AnimationDocument.Load(path);
                foreach (var missing in ScanSequenceFiles(document, path, editablePresets, applyToEditor: active))
                    issues.Add(new(path, document, hash, missing));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                issues.Add(new(path, null, null, null, "Could not read sequence: " + ex.Message));
            }
        }
        return issues;
    }
}
