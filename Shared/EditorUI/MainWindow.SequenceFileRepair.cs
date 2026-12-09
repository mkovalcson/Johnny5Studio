using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ServoAnimator;

public partial class MainWindow
{
    private void ScheduleMissingFileRepair()
    {
        if (_repairOfferQueued || _repairWindowOpen) return;
        _repairOfferQueued = true;
        var document = _doc;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _repairOfferQueued = false;
            if (!_repairWindowOpen && ReferenceEquals(document, _doc) && !IsRunning && !RecordingController && !_meetingActive)
                ShowMissingSequenceFiles(FindMissingFileReferences());
        }));
    }

    private void ShowMissingSequenceFiles(List<MissingSequenceFile> files)
    {
        if (files.Count == 0) return;
        ShowMissingFileReport("Missing files",
            "The following files could not be found. To choose replacements, use File > Repair Missing Files…",
            files.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private bool ShowMissingFileReport(string title, string message, IEnumerable<string> lines, string continueLabel = null)
    {
        var dialog = new Window
        {
            Title = title,
            Owner = this,
            Width = 680,
            Height = 380,
            MinWidth = 470,
            MinHeight = 270,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        var panel = new DockPanel { Margin = new Thickness(16) };
        dialog.Content = panel;
        var instructions = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(instructions, Dock.Top);
        panel.Children.Add(instructions);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        if (continueLabel != null)
        {
            var proceed = new Button { Content = continueLabel, Margin = new Thickness(4) };
            proceed.Click += (_, _) => dialog.DialogResult = true;
            actions.Children.Add(proceed);
        }
        actions.Children.Add(new Button { Content = continueLabel == null ? "Close" : "Cancel", IsCancel = true, Margin = new Thickness(4) });
        panel.Children.Add(new TextBox
        {
            Text = string.Join(Environment.NewLine, lines),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 10),
        });
        return dialog.ShowDialog() == true;
    }

    private void RepairMissingFiles_Click(object sender, RoutedEventArgs e)
    {
        if (_repairWindowOpen || IsRunning || RecordingController || _meetingActive || !ApplyOpenCommandEditor()) return;
        string root = ConfigRoot;
        var document = _doc;
        var editablePresets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = FindMissingFileReferences(editablePresets);
        if (files.Count == 0)
        {
            MessageBox.Show(this, "No missing files were found.", "Repair Missing Files", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _repairWindowOpen = true;
        int repaired = 0;
        string lastFolder = null;
        try
        {
            while (files.Count > 0 && ReferenceEquals(document, _doc) && PathsEqual(root, ConfigRoot))
            {
                var current = files[0];
                var matches = files.Where(f => f.Kind == current.Kind && f.Path.Equals(current.Path, StringComparison.OrdinalIgnoreCase)).ToArray();
                try
                {
                    string selected = ChooseRepairFile(this, root, current.Kind, current.Path, current.Location, lastFolder);
                    if (selected == null) break;
                    lastFolder = Path.GetDirectoryName(selected);
                    string replacement = LoadingWindow.Wait(this, Task.Run(() =>
                        ImportRepairFile(root, current.Kind, selected)), "Preparing replacement file…");
                    if (!ReferenceEquals(document, _doc) || !PathsEqual(root, ConfigRoot)) break;
                    if (current.Kind != RepairFileKind.Sequence) PushUndo("Repair missing " + Path.GetFileName(current.Path));
                    foreach (var match in matches) match.Assign(replacement);


                    _sequenceAssetRoot = null;
                    if (current.Kind == RepairFileKind.Sequence) RefreshMovieTimelineView();
                    else if (!RefreshAfterEdit()) break;
                    repaired += matches.Length;
                    files = FindMissingFileReferences(editablePresets);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Could not replace " + Path.GetFileName(current.Path),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    files = FindMissingFileReferences(editablePresets);
                }
            }
        }
        finally { _repairWindowOpen = false; }
        if (repaired > 0)
            ShowStatus($"Repaired {repaired} file reference(s). Save the sequence or movie to keep these changes.");
    }

    private static string ChooseRepairFile(Window owner, string root, RepairFileKind kind, string missingPath,
        string location, string lastFolder = null)
    {
        string folder = Path.Combine(root, RepairFolder(kind));
        var extensions = RepairExtensions(kind);
        var browser = new OpenFileDialog
        {
            Title = $"Locate {Path.GetFileName(missingPath)} — {location}",
            FileName = Path.GetFileName(missingPath),
            Filter = "Replacement files|" + string.Join(";", extensions.Select(ext => "*" + ext)),
            InitialDirectory = lastFolder ?? (Directory.Exists(folder) ? folder : root),
            CheckFileExists = true,
        };
        if (browser.ShowDialog(owner) != true) return null;
        string file = browser.FileName;
        if (!extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a file of the type shown in the browser.");
        if (kind == RepairFileKind.Sequence)
            AnimationDocument.Load(file);
        else if (kind is RepairFileKind.Scene or RepairFileKind.BackgroundPreset &&
            ProjectPackage.Get(ProjectPackage.ReadObject(file), "Settings") is not System.Text.Json.Nodes.JsonObject)
            throw new InvalidDataException("Choose a saved scene or background preset.");
        return file;
    }

    private static string RepairFolder(RepairFileKind kind) => kind switch
    {
        RepairFileKind.Audio => "Library/Audio",
        RepairFileKind.Video => VideoClipCommand.MediaFolder,
        RepairFileKind.TvMedia => "TvMedia",
        RepairFileKind.LcdImage => "LcdMedia",
        RepairFileKind.BackdropImage => UrdfPresentationSettings.ImageFolder,
        RepairFileKind.Scene => "LibraryScenes",
        RepairFileKind.BackgroundPreset => "LibraryBackgrounds",
        RepairFileKind.Robot => ModelLocations.Robots,
        RepairFileKind.Scenery => ModelLocations.Scenery,
        RepairFileKind.Prop => "LibraryProps",
        _ => "Projects",
    };

    private static string[] RepairExtensions(RepairFileKind kind) => kind switch
    {
        RepairFileKind.Audio => [".mp3", ".wav", ".aiff", ".aif", ".wma", ".m4a", ".aac"],
        RepairFileKind.Video => TvShowCommand.VideoExtensions,
        RepairFileKind.TvMedia => [..TvShowCommand.ImageExtensions, ..TvShowCommand.VideoExtensions],
        RepairFileKind.LcdImage => TvShowCommand.ImageExtensions,
        RepairFileKind.BackdropImage => [..TvShowCommand.ImageExtensions, ".webp"],
        RepairFileKind.Robot or RepairFileKind.Scenery or RepairFileKind.Prop => [".urdf"],
        _ => [".json"],
    };

    private static string NewRepairDestination(string root, string folder, string filename)
    {
        string candidate = ConfigurationAssets.Destination(root, folder + "/" + filename);
        Directory.CreateDirectory(Path.GetDirectoryName(candidate));
        if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        string stem = Path.GetFileNameWithoutExtension(candidate);
        return ConfigurationAssets.Destination(root, folder + "/" + stem + "-" + Guid.NewGuid().ToString("N") + Path.GetExtension(candidate));
    }

    private static string ImportRepairFile(string root, RepairFileKind kind, string source)
    {
        if (ConfigPathService.IsWithin(root, source)) return ConfigPathService.ToRelative(root, source);
        if (kind == RepairFileKind.Audio)
            return ConfigPathService.ToRelative(root, LibraryAudioImport.ImportIntoConfig(root, source, out _));
        if (kind == RepairFileKind.Prop) return UrdfPropLibrary.Import(root, source).ModelFile;
        if (kind == RepairFileKind.BackdropImage) return UrdfPresentationSettings.ImportImage(root, source);
        string folder = RepairFolder(kind);
        if (kind is RepairFileKind.Robot or RepairFileKind.Scenery)
        {
            string target = folder + "/" + Path.GetFileNameWithoutExtension(source) + "-" + Guid.NewGuid().ToString("N")[..8]
                + "/" + Path.GetFileName(source);
            string zip = Path.Combine(Path.GetTempPath(), "J5-model-repair-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                ProjectPackage.Export(root, source, zip, ProjectPackageKind.UrdfModel,
                    EditorPackages.Assets with { PackageTarget = (_, _, _) => target });
                using var plan = EditorPackages.Prepare(zip, root, ProjectPackageKind.UrdfModel);
                plan.Commit();
                return ConfigPathService.ToRelative(root, plan.EntryFile);
            }
            finally { if (File.Exists(zip)) File.Delete(zip); }
        }
        string destination = NewRepairDestination(root, folder, Path.GetFileName(source));
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(source, temporary);
            File.Move(temporary, destination);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return ConfigPathService.ToRelative(root, destination);
    }
}
