// ---------------------------------------------------------------------------
// Program.cs
//
// Explicit application entry point. Normally WPF auto-generates Main from
// App.xaml (when its build action is "ApplicationDefinition"), but that
// detection can fail depending on how the project is imported - producing
// "Program does not contain a static 'Main' method suitable for an entry
// point". Defining Main explicitly (and pointing <StartupObject> at it in
// the .csproj) makes the entry point unambiguous in every configuration.
//
// [STAThread] is required: WPF must run on a single-threaded-apartment
// thread.
// ---------------------------------------------------------------------------

namespace ServoAnimator
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--urdf-prop-check")
            {
                try { UrdfPropChecks.Run(args[1]); }
                catch (Exception ex) { System.IO.File.WriteAllText(args[1],ex.ToString()); Environment.ExitCode=1; }
                return;
            }
            if (args.Length == 3 && args[0] == "--render-playback-check")
            {
                try { Dx11PlaybackChecks.Run(args[1], args[2]); }
                catch (Exception ex) { System.IO.File.WriteAllText(args[2],ex.ToString()); Environment.ExitCode=1; }
                return;
            }
            if(args.Length==4&&args[0]=="--prop-parity-check"){try{MainWindow.ExportPropParity(args[1],args[2],args[3]);}catch(Exception ex){System.IO.File.WriteAllText(args[3],ex.ToString());Environment.ExitCode=1;}return;}
            if (args.Length == 2 && args[0] == "--workspace-check")
            {
                try { MainWindow.RunWorkspaceChecks(args[1]); }
                catch (Exception ex) { System.IO.File.WriteAllText(args[1], ex.ToString()); Environment.ExitCode = 1; }
                return;
            }
            if (args.Length > 0 && args[0] == "--editor-api")
            {
                Environment.ExitCode = EditorApiClient.Run(args).GetAwaiter().GetResult();
                return;
            }
            var app = new App();
            app.InitializeComponent();   // loads App.xaml (StartupUri -> MainWindow)
            app.StartupUri = new Uri("MainWindow.xaml", UriKind.Relative);
            app.Run();
        }
    }
}
