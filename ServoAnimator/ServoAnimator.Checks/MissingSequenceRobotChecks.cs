using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ServoAnimator;

internal static partial class Program
{
    private static void MissingSequenceRobotChecks()
    {
        var app = new App();
        app.InitializeComponent();
        DisableTestStartup(app);
        string root = Path.Combine(Path.GetTempPath(), "J5MissingRobot-" + Guid.NewGuid().ToString("N"));
        string model = Path.Combine(ModelLocations.Folder(root, false), "Johnny5Mix", "johnny5_head.urdf");
        Directory.CreateDirectory(Path.GetDirectoryName(model));
        File.WriteAllText(model, "<robot name='test'><link name='base'/></robot>");
        var window = new MainWindow();
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(MainWindow).GetField("_folders", flags).SetValue(window, new FolderSettings { ConfigFolder = root });
        var prompt = typeof(MainWindow).GetMethod("PromptForMissingSequenceRobot", flags);
        var document = new AnimationDocument { UrdfRobotModelFile = "Models/Robots/Unavailable/robot.urdf" };
        string missing = document.UrdfRobotModelFile;
        try
        {
            bool RunPrompt(bool assign)
            {
                Exception error = null;
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = app.Windows.OfType<Window>().Single(w => w.Title == "Sequence robot model");
                    try
                    {
                        var controls = SceneDescendants(dialog).ToArray();
                        var picker = controls.OfType<ComboBox>().Single();
                        Check(picker.SelectedIndex == -1 && picker.Items.OfType<RobotModelChoice>().Single().Name == "Light Weight",
                            "The missing-model prompt lists installed robots and requires an explicit choice.");
                        if (assign)
                        {
                            picker.SelectedIndex = 0;
                            var button = controls.OfType<Button>().Single(b => Equals(b.Content, "Assign to sequence"));
                            Check(button.IsEnabled, "Choosing an installed robot enables assignment.");
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        else
                            dialog.DialogResult = false;
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                        dialog.DialogResult = false;
                    }
                }));
                bool changed = (bool)prompt.Invoke(window, new object[] { document });
                if (error != null) throw error;
                return changed;
            }
            Check(!RunPrompt(false) && document.UrdfRobotModelFile == missing,
                "Dismissing the prompt preserves the missing reference.");
            Check(RunPrompt(true) &&
                ConfigPathService.Resolve(root, document.UrdfRobotModelFile) == model.Replace('/', Path.DirectorySeparatorChar) &&
                !Path.IsPathRooted(document.UrdfRobotModelFile),
                "Assignment writes the selected installed model as a Config-relative sequence reference.");
            Check(!(bool)prompt.Invoke(window, new object[] { document }), "Installed references open without a prompt.");
        }
        finally
        {
            app.Shutdown();
            Directory.Delete(root, recursive: true);
        }
    }
}
