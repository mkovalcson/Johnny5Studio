namespace Johnny5VR;

internal sealed partial class ViewerWindow
{
    // Test-only DPI override: exercise the real layout and font metrics without changing Windows settings.
    private int? layoutCheckDpi;
    internal static void CheckDisplayScaling()
    {
        int assertions=0;
        void Check(bool condition,string message){if(!condition)throw new InvalidOperationException(message);assertions++;}
        static IEnumerable<Control> Descendants(Control root)
        {
            yield return root;
            foreach(Control child in root.Controls)foreach(var item in Descendants(child))yield return item;
        }
        foreach(int dpi in new[]{96,120,144,192,240,288})
        {
            using var window=new ViewerWindow(new ViewerSettings(),layoutCheckOnly:true);
            window.Show();
            float factor=dpi/(float)window.DeviceDpi;
            var fonts=Descendants(window).ToDictionary(c=>c,c=>(c.Font.FontFamily,c.Font.Size,c.Font.Style));
            window.SuspendLayout();
            window.Scale(new SizeF(factor,factor));
            foreach(var (control,font) in fonts)
                control.Font=new Font(font.FontFamily,font.Size*factor,font.Style);
            window.layoutCheckDpi=dpi;
            // The physical screen caps Form height at large simulated DPI values.
            // Size the layout surface directly to test a supported logical client area.
            window.desktopShell.Dock = DockStyle.None;
            window.desktopShell.Size = new(window.MenuPixels(1280), window.MenuPixels(900));
            window.ResumeLayout(true);window.PerformLayout();
            foreach(int logicalWidth in new[]{280,380,600})
            {
                window.workspace.SplitterDistance=window.MenuPixels(logicalWidth);
                window.PerformLayout();
                window.VerifyFixedControls();
                foreach (var (_, page) in window.desktopTabs)
                {
                    window.SelectDesktopTab(page);
                    window.PerformLayout();
                    Check(!page.AutoScroll, $"{dpi} DPI: desktop tab scrolls");
                    foreach (var control in page.Controls.Cast<Control>())
                    {
                        Check(control.Visible && page.ClientRectangle.Contains(control.Bounds),
                            $"{dpi} DPI: tab control clipped: {control.Text} {control.Bounds} within {page.ClientRectangle}");
                        if (control is Button button)
                            Check(button.Height >= button.Font.Height + window.MenuPixels(9),
                                $"{dpi} DPI: button text clips '{button.Text}'");
                    }
                    window.VerifyFixedControls();
                }
                window.ToggleDesktopDiagnostics();
                window.PerformLayout();
                Check(window.controllerReadout.Visible &&
                    window.diagnosticsPanel.ClientRectangle.Contains(window.controllerReadout.Bounds),
                    $"{dpi} DPI: diagnostics text is clipped");
                window.VerifyFixedControls();
                window.ToggleDesktopDiagnostics();
                window.SelectDesktopTab(window.desktopTabs[0].Page);
                int logicalSaved=(int)Math.Round(window.workspace.SplitterDistance*96.0/window.MenuDpi);
                Check(Math.Abs(logicalSaved-logicalWidth)<=1,$"{dpi} DPI: saved sidebar width is not logical");
            }
            if (dpi == 96)
            {
                string configRoot = Diagnostics.Folder;
                var folders = new[] { "Johnny5LowPoly", "Johnny5FullBody", "Johnny5Head", "Johnny5Mix", "MediumWeight" };
                var modelPaths = folders.Select(folder => Path.Combine(configRoot, "Models", "Robots", folder, "johnny5_head.urdf")).ToArray();
                var names = new[] { "Early LowPoly", "Full Detail", "Head Only", "Light Weight", "Medium Weight" };
                var models = modelPaths.Select(file => new ServoAnimator.RobotModelChoice(ServoAnimator.ModelLocations.RobotName(configRoot, file), file)).ToArray();
                Check(models.Select(model => model.Name).SequenceEqual(names), "Robot names match the Desktop Editor");
                Check(ViewerSettings.SelectInstalledRobot(configRoot, new ViewerSettings().Robot, models)?.Name == "Light Weight",
                    "A fresh Player starts with Light Weight");
                Check(ViewerSettings.SelectInstalledRobot(configRoot, modelPaths[1], models)?.Name == "Full Detail",
                    "An explicit saved robot is preserved");
                Check(ViewerSettings.SelectInstalledRobot(configRoot, "", [models[0], models[1], models[2]])?.Name == "Full Detail",
                    "A Config without Light Weight still chooses a full-body model");
                window.library = [new("movie.json", "Demo Movie", true, ""), new("sequence.json", "TipToe Demo", false, "")];
                window.FillLibrary();
                Check(window.libraryPick.Items.OfType<LibraryEntry>().Single().Movie, "Movies shows the movie titles");
                window.libraryType.SelectedIndex = 1;
                Check(window.libraryPick.Items.OfType<LibraryEntry>().Single().Name == "TipToe Demo", "Sequences shows the sequence titles");
                foreach (string name in names) window.robot.Items.Add(name);
                window.robot.SelectedItem = "Light Weight";
                window.backdrop.Items.Add("Matrix Construct");
                window.backdrop.SelectedIndex = 0;
            }
            if(dpi == 96)
            {
                window.desktopShell.Size = new(1000, 680);
                window.PerformLayout();
                window.ToggleDesktopDiagnostics();
                foreach (var (_, page) in window.desktopTabs)
                {
                    window.SelectDesktopTab(page);
                    window.PerformLayout();
                    Check(page.Controls.Cast<Control>().All(control => page.ClientRectangle.Contains(control.Bounds)),
                        "Minimum window size must show every tab control with Diagnostics open");
                    window.VerifyFixedControls();
                }
                window.ToggleDesktopDiagnostics();
                window.SelectDesktopTab(window.desktopTabs[0].Page);
                window.desktopShell.Size = new(1280, 900);
                window.workspace.SplitterDistance = 330;
                window.PerformLayout();
            }
            if(dpi is 96 or 192)
            {
                Directory.CreateDirectory(Diagnostics.Folder);
                using var bitmap=new Bitmap(window.Width,window.Height);
                window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
                bitmap.Save(Path.Combine(Diagnostics.Folder,$"viewer-layout-{dpi}dpi.png"));
            }
            window.Close();
        }
        Directory.CreateDirectory(Diagnostics.Folder);
        File.WriteAllText(Path.Combine(Diagnostics.Folder,"display-scaling-checks.txt"),$"PASS: {assertions} layout assertions at simulated 100%, 125%, 150%, 200%, 250%, 300% scaling and three menu widths.");
        Console.WriteLine(File.ReadAllText(Path.Combine(Diagnostics.Folder,"display-scaling-checks.txt")));
    }
}
