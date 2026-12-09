using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ServoAnimator;

public partial class MainWindow
{
    private bool PromptForMissingSequenceRobot(AnimationDocument document)
    {
        var reference = document.UrdfRobotModelFile;
        if (string.IsNullOrWhiteSpace(reference) ||
            (ConfigPathService.TryResolve(ConfigRoot, reference, out var path) && File.Exists(path)))
            return false;

        var choices = ModelLocations.ListRobots(ConfigRoot);
        var dialog = new Window
        {
            Title = "Sequence robot model",
            Width = 520,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "AppBackground");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        var panel = new StackPanel { Margin = new Thickness(18) };
        dialog.Content = panel;
        panel.Children.Add(new TextBlock
        {
            Text = "The specified model wasn't found. Please choose from an existing model.",
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold,
        });
        panel.Children.Add(new TextBlock
        {
            Text = reference,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 10),
        });
        var modelPicker = new ComboBox { ItemsSource = choices, DisplayMemberPath = nameof(RobotModelChoice.Name) };
        if (choices.Count > 0)
            panel.Children.Add(modelPicker);
        else
            panel.Children.Add(new TextBlock
            {
                Text = "No robot models are installed. Open the sequence, then use File > Import URDF Model ZIP… to install a model.",
                TextWrapping = TextWrapping.Wrap,
            });

        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(actions);
        var assign = new Button { Content = "Assign to sequence", IsDefault = true, IsEnabled = false, Margin = new Thickness(4) };
        if (choices.Count > 0) actions.Children.Add(assign);
        actions.Children.Add(new Button { Content = "Choose later", IsCancel = true, Margin = new Thickness(4) });
        modelPicker.SelectionChanged += (_, _) => assign.IsEnabled = modelPicker.SelectedItem is RobotModelChoice;
        assign.Click += (_, _) => dialog.DialogResult = true;

        if (dialog.ShowDialog() != true || modelPicker.SelectedItem is not RobotModelChoice selected)
            return false;
        document.UrdfRobotModelFile = ConfigPathService.Reference(ConfigRoot, selected.File);
        return true;
    }
}
