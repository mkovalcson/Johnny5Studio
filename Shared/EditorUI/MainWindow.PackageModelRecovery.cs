using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ServoAnimator;

public partial class MainWindow
{
    private ProjectPackageImport PreparePackageWithModelRecovery(string zip, string root, ProjectPackageKind kind)
    {
        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            try
            {
                return LoadingWindow.Wait(this, Task.Run(() => EditorPackages.Prepare(zip, root, kind, replacements)),
                    "Checking ZIP and comparing existing files…");
            }
            catch (MissingPackageModelsException missing) when (kind != ProjectPackageKind.UrdfModel)
            {
                foreach (var model in missing.Models)
                {
                    replacements.Remove(model.Reference);
                    var choice = ChoosePackageModel(root, model);
                    if (choice == null) return null;
                    if (choice.Length == 0)
                    {
                        // The model installation is a separate, explicitly approved import.
                        ImportProjectZip(ProjectPackageKind.UrdfModel);
                        break;
                    }
                    replacements[model.Reference] = choice;
                }
            }
        }
    }

    // An empty choice requests the existing model ZIP importer. Null cancels this import.
    private string ChoosePackageModel(string root, ProjectPackageModel missing)
    {
        var choices = new List<RobotModelChoice>(ModelLocations.ListRobots(root));
        foreach (var (folder, group) in new[] { (ModelLocations.Scenery, "Scenery"), ("LibraryProps", "Prop") })
        {
            string directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory)) continue;
            choices.AddRange(Directory.EnumerateFiles(directory, "*.urdf", new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
            }).OrderBy(file => file).Select(file => new RobotModelChoice($"{group} · {Path.GetRelativePath(directory, file)}", file)));
        }

        var dialog = new Window
        {
            Title = "Model required by ZIP",
            Owner = this,
            Width = 590,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        var panel = new StackPanel { Margin = new Thickness(18) };
        dialog.Content = panel;
        panel.Children.Add(new TextBlock { Text = "The ZIP refers to a model that could not be matched.", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(missing.RelativeHint) ? missing.Name : missing.RelativeHint,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 10)
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Install its model ZIP, or choose an installed replacement. The replacement can change how the saved motion looks.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        var picker = new ComboBox { ItemsSource = choices, DisplayMemberPath = nameof(RobotModelChoice.Name) };
        if (choices.Count > 0) panel.Children.Add(picker);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(buttons);
        var use = new Button { Content = "Use selected model", IsEnabled = false, Margin = new Thickness(4) };
        var install = new Button { Content = "Install Model ZIP…", Margin = new Thickness(4) };
        var cancel = new Button { Content = "Cancel import", IsCancel = true, Margin = new Thickness(4) };
        if (choices.Count > 0) buttons.Children.Add(use);
        buttons.Children.Add(install); buttons.Children.Add(cancel);
        string selected = null;
        picker.SelectionChanged += (_, _) => use.IsEnabled = picker.SelectedItem is RobotModelChoice;
        use.Click += (_, _) =>
        {
            if (picker.SelectedItem is not RobotModelChoice model) return;
            selected = model.File;
            dialog.DialogResult = true;
        };
        install.Click += (_, _) => { selected = ""; dialog.DialogResult = true; };
        return dialog.ShowDialog() == true ? selected : null;
    }
}
