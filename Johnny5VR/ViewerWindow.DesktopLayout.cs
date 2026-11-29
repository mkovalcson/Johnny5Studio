using ServoAnimator;

namespace Johnny5VR;

internal sealed partial class ViewerWindow
{
    private readonly List<(StudioDesktopButton Button, TableLayoutPanel Page)> desktopTabs = [];
    private readonly Label connectionStatus = new() { Text = "SteamVR idle", Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft, ForeColor = StudioDesktopTheme.Secondary };
    private TableLayoutPanel desktopShell = null!;
    private TableLayoutPanel diagnosticsPanel = null!;
    private Button diagnosticsToggle = null!;

    private void BuildDesktopLayout()
    {
        desktopShell = DesktopTable(1, StudioDesktopTheme.Background);
        desktopShell.ColumnStyles.Add(new(SizeType.Percent, 100));
        desktopShell.RowStyles.Add(new(SizeType.Absolute, 48));
        desktopShell.RowStyles.Add(new(SizeType.Percent, 100));
        desktopShell.RowStyles.Add(new(SizeType.Absolute, 42));
        desktopShell.RowStyles.Add(new(SizeType.Absolute, 0));

        var title = DesktopLabel("J5 Studio VR Player");
        title.Font = new(Font.FontFamily, 14, FontStyle.Bold);
        title.Margin = Padding.Empty;
        title.Padding = new(18, 0, 0, 0);
        title.BackColor = StudioDesktopTheme.Panel;
        desktopShell.Controls.Add(title, 0, 0);

        workspace.Panel1.BackColor = workspace.Panel2.BackColor = StudioDesktopTheme.Panel;
        workspace.BackColor = StudioDesktopTheme.Divider;
        workspace.Panel2.Controls.Add(viewport);
        BuildPlaybackControls();
        desktopShell.Controls.Add(workspace, 0, 1);
        BuildDesktopTabs();
        Load += (_, _) => workspace.SplitterDistance = Math.Clamp(MenuPixels(settings.MenuWidth),
            workspace.Panel1MinSize, workspace.Width - workspace.Panel2MinSize - workspace.SplitterWidth);

        var statusBar = DesktopTable(2, StudioDesktopTheme.Status);
        statusBar.Padding = new(12, 4, 12, 4);
        statusBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        statusBar.ColumnStyles.Add(new(SizeType.Absolute, 124));
        status.Dock = DockStyle.Fill;
        status.Height = 32;
        status.Margin = Padding.Empty;
        status.AutoEllipsis = true;
        status.Text = "Preparing scene…";
        diagnosticsToggle = Button("Diagnostics", ToggleDesktopDiagnostics);
        statusBar.Controls.Add(status, 0, 0);
        statusBar.Controls.Add(FillDesktopControl(diagnosticsToggle), 1, 0);
        desktopShell.Controls.Add(statusBar, 0, 2);

        diagnosticsPanel = DesktopTable(2, StudioDesktopTheme.Status);
        diagnosticsPanel.Padding = new(14, 6, 14, 8);
        diagnosticsPanel.ColumnStyles.Add(new(SizeType.Percent, 36));
        diagnosticsPanel.ColumnStyles.Add(new(SizeType.Percent, 64));
        performance.Dock = DockStyle.Fill;
        performance.AutoSize = false;
        performance.MaximumSize = Size.Empty;
        performance.ForeColor = StudioDesktopTheme.Secondary;
        controllerReadout.Dock = DockStyle.Fill;
        controllerReadout.BackColor = StudioDesktopTheme.Status;
        controllerReadout.ForeColor = StudioDesktopTheme.Secondary;
        diagnosticsPanel.Controls.Add(performance, 0, 0);
        diagnosticsPanel.Controls.Add(controllerReadout, 1, 0);
        diagnosticsPanel.Visible = false;
        desktopShell.Controls.Add(diagnosticsPanel, 0, 3);
        Controls.Add(desktopShell);
    }

    private void ToggleDesktopDiagnostics()
    {
        bool open = !diagnosticsPanel.Visible;
        diagnosticsPanel.Visible = open;
        desktopShell.RowStyles[3].Height = open ? MenuPixels(90) : 0;
        diagnosticsToggle.Text = open ? "Hide diagnostics" : "Diagnostics";
    }

    private void BuildDesktopTabs()
    {
        var sidebar = DesktopTable(1, StudioDesktopTheme.Panel);
        sidebar.ColumnStyles.Add(new(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new(SizeType.Absolute, 50));
        sidebar.RowStyles.Add(new(SizeType.Percent, 100));
        var tabs = DesktopTable(3, StudioDesktopTheme.Panel);
        tabs.Padding = new(8, 8, 8, 6);
        var pages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        sidebar.Controls.Add(tabs, 0, 0);
        sidebar.Controls.Add(pages, 0, 1);
        sidebar.RowStyles.Add(new(SizeType.Absolute, 74));
        var session = DesktopTable(2, StudioDesktopTheme.Status);
        session.Padding = new(12, 4, 12, 8);
        session.ColumnStyles.Add(new(SizeType.Percent, 55));
        session.ColumnStyles.Add(new(SizeType.Percent, 45));
        session.RowStyles.Add(new(SizeType.Absolute, 27));
        session.RowStyles.Add(new(SizeType.Percent, 100));
        connectionStatus.Margin = new(4, 0, 4, 0);
        session.Controls.Add(connectionStatus, 0, 0);
        session.SetColumnSpan(connectionStatus, 2);
        start.Accent = true;
        session.Controls.Add(FillDesktopControl(start), 0, 1);
        session.Controls.Add(FillDesktopControl(stop), 1, 1);
        sidebar.Controls.Add(session, 0, 2);
        workspace.Panel1.Controls.Add(sidebar);

        TableLayoutPanel AddPage(string name)
        {
            var page = DesktopTable(2, StudioDesktopTheme.Panel);
            page.Padding = new(12, 4, 12, 10);
            page.ColumnStyles.Add(new(SizeType.Percent, 58));
            page.ColumnStyles.Add(new(SizeType.Percent, 42));
            page.Visible = false;
            pages.Controls.Add(page);
            tabs.ColumnStyles.Add(new(SizeType.Percent, 100f / 3));
            var button = (StudioDesktopButton)Button(name, () => SelectDesktopTab(page));
            tabs.Controls.Add(FillDesktopControl(button), desktopTabs.Count, 0);
            desktopTabs.Add((button, page));
            return page;
        }

        var scenePage = AddPage("Scene");
        AddDesktopField(scenePage, "Robot", robot, stacked: true);
        AddDesktopField(scenePage, "3D backdrop", backdrop, stacked: true);
        useSavedScene.Text = "Use the sequence’s saved scene";
        AddDesktopRow(scenePage, useSavedScene, 40);
        AddDesktopField(scenePage, "Distance (m)", distance);
        AddDesktopField(scenePage, "Left / right (m)", horizontal);
        AddDesktopField(scenePage, "Heading (°)", heading);
        AddDesktopRow(scenePage, grid);
        apply.Accent = true;
        AddDesktopRow(scenePage, apply);
        AddDesktopRow(scenePage, Button("Reset desktop view", ResetCamera));

        var vrPage = AddPage("VR");
        inputMode.Items.AddRange(["Direct Index input", "SteamVR action bindings"]);
        inputMode.SelectedIndex = settings.UseSteamVrBindings ? 1 : 0;
        inputMode.SelectedIndexChanged += (_, _) => status.Text = "Save settings and reopen the Player to change controller input.";
        AddDesktopField(vrPage, "Controller input", inputMode, stacked: true);
        AddDesktopRow(vrPage, locomotionEnabled);
        AddDesktopField(vrPage, "Walk speed (m/s)", walkSpeed);
        AddDesktopField(vrPage, "Snap turn (°)", snapAngle);
        AddDesktopRow(vrPage, Button("Reset VR position", () =>
        {
            vr?.ResetPosition();
            status.Text = "VR movement reset to the starting position.";
        }));
        AddDesktopRow(vrPage, Button("Follow settings…", OpenFollowSettings));
        AddDesktopRow(vrPage, Button("Controller feedback…", OpenControllerFeedback));

        var toolsPage = AddPage("Tools");
        browseConfig = Button("Choose Config folder…", () =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = configFolder,
                Description = "Select the Animation Editor’s Config folder" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            configFolder = dialog.SelectedPath;
            ScanAssets();
            ScanLibrary();
        });
        AddDesktopRow(toolsPage, browseConfig);
        AddDesktopRow(toolsPage, Button("Open J5 Studio VR Editor", () => _ = OpenEditor()));
        AddDesktopRow(toolsPage, Button("Standalone playback", UseStandalone));
        AddDesktopRow(toolsPage, Button("Preview Output Settings…", OpenCleanOutputSettings));
        AddDesktopRow(toolsPage, Button("Laser Range setup…", OpenArcadeSettings));
        AddDesktopRow(toolsPage, Button("Laser Range · VR game", () => { BuildArcadeMenu(); vr?.Menu?.Navigation.Open(); }));
        AddDesktopRow(toolsPage, Button("Keyboard and controller help…", () =>
            MessageBox.Show(this, "Drag to orbit, right-drag to pan, and scroll to zoom.\nWASD moves the view; R resets it; Esc stops VR.\n\n"
                + "Index: left stick moves, right stick snap-turns. Release the stick between turns.",
                "VR Player controls", MessageBoxButtons.OK, MessageBoxIcon.Information)));
        AddDesktopRow(toolsPage, save);
        foreach (var (_, page) in desktopTabs)
        {
            page.RowCount++;
            page.RowStyles.Add(new(SizeType.Percent, 100));
        }
        SelectDesktopTab(scenePage);
    }

    private void SelectDesktopTab(TableLayoutPanel active)
    {
        foreach (var (button, page) in desktopTabs)
        {
            bool selected = page == active;
            page.Visible = selected;
            button.Accent = selected;
            button.AccessibleDescription = selected ? "Selected" : null;
            button.Invalidate();
        }
    }

    private static TableLayoutPanel DesktopTable(int columns, Color background) => new()
    {
        Dock = DockStyle.Fill, ColumnCount = columns, Margin = Padding.Empty, BackColor = background
    };

    private static Label DesktopLabel(string text) => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        Margin = new(4, 0, 4, 0)
    };

    private static Control FillDesktopControl(Control control)
    {
        control.Dock = DockStyle.Fill;
        control.Margin = new(3, 2, 3, 2);
        return control;
    }

    private static void AddDesktopRow(TableLayoutPanel page, Control control, int height = 35)
    {
        int row = page.RowCount++;
        page.RowStyles.Add(new(SizeType.Absolute, height));
        page.Controls.Add(FillDesktopControl(control), 0, row);
        page.SetColumnSpan(control, 2);
    }

    private static void AddDesktopField(TableLayoutPanel page, string text, Control control, bool stacked = false)
    {
        control.AccessibleName = text;
        if (stacked)
        {
            AddDesktopRow(page, DesktopLabel(text), 24);
            AddDesktopRow(page, control, 30);
            return;
        }
        int row = page.RowCount++;
        page.RowStyles.Add(new(SizeType.Absolute, 34));
        page.Controls.Add(DesktopLabel(text), 0, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new(3, 0, 3, 0);
        page.Controls.Add(control, 1, row);
    }

    private void UpdateConnectionStatus() => connectionStatus.Text = vr == null ? "SteamVR idle" : "SteamVR connected";
}
