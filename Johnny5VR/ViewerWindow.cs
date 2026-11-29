using ServoAnimator;
using System.Diagnostics;
using Microsoft.Win32;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Johnny5VR;

internal sealed partial class ViewerWindow:Form
{
    private static string AppVersion => typeof(ViewerWindow).Assembly.GetName().Version!.ToString(3);
    private ViewerSettings settings;
    private readonly Panel viewport=new(){Dock=DockStyle.Fill,BackColor=StudioDesktopTheme.Input,TabStop=true};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=54,Padding=new(12,8,8,4),AutoEllipsis=true};
    private readonly TextBox controllerReadout=new(){Dock=DockStyle.Bottom,Height=65,Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,
        BackColor=StudioDesktopTheme.Status,ForeColor=StudioDesktopTheme.Secondary,ScrollBars=ScrollBars.Vertical,
        Text="Controller input values will appear here when VR starts."};
    private readonly StudioDesktopPickList inputMode=new(){Width=265};
    private readonly bool inputModeAtLaunch;
    private readonly SplitContainer workspace=new(){Dock=DockStyle.Fill,Width=1280,Height=900,Orientation=Orientation.Vertical,
        SplitterWidth=8,FixedPanel=FixedPanel.Panel1,Panel1MinSize=280,Panel2MinSize=300,SplitterDistance=380};
    private string configFolder;
    private Button? browseConfig;
    private readonly StudioDesktopPickList robot=new(){Width=265};
    private readonly StudioDesktopPickList backdrop=new(){Width=265};
    private readonly NumericUpDown distance=Number(.5m,15,2.5m,.25m),horizontal=Number(-15,15,0,.25m),heading=Number(-180,180,0,5);
    private readonly NumericUpDown walkSpeed=Number(.2m,3,1.2m,.1m),snapAngle=Number(15,90,30,15);
    private readonly CheckBox locomotionEnabled=new(){Text="Index controller movement",AutoSize=true,Checked=true};
    private readonly CheckBox grid=new(){Text="Show floor grid",AutoSize=true,Checked=true};
    private readonly StudioDesktopButton apply=new(){Text="Apply scene",Width=130,Height=36};
    private readonly StudioDesktopButton save=new(){Text="Save settings",Width=130,Height=36};
    private readonly StudioDesktopButton start=new(){Text="Start SteamVR",Width=265,Height=42,Enabled=false};
    private readonly StudioDesktopButton stop=new(){Text="Stop VR",Width=265,Height=34,Enabled=false};
    private readonly Label performance=new(){AutoSize=true,MaximumSize=new(265,0)};
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private Renderer? renderer;
    private SceneData? scene;
    private VrSession? vr;
    private bool loading,closing,rendering;
    private bool renderEnabled;
    private float yaw=.28f,pitch=.16f,orbitDistance=3.3f;
    private Vector3 target;
    private Point mouse;
    private int frames,smokeFrames;
    private double lastStats;
    private readonly bool smoke;
    private bool smokeReady;
    private PlaybackPlayer player=new();
    private LibraryEntry[] library=[];
    private readonly StudioDesktopPickList libraryType=new(){Width=110};
    private readonly StudioDesktopPickList libraryPick=new(){Dock=DockStyle.Fill};
    private readonly Label playbackStatus=new(){Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
    private bool loadingShow;
    private string playbackWarnings="";
    private long lastPlaybackStatus;
    private Button? playButton;
    private readonly CheckBox useSavedScene=new(){Text="Use sequence robot and saved background for playback",AutoSize=true,Checked=true};
    private bool preparingScene;
    private string preparedSequence="";
    private ViewerSettings? playbackBase;
    private string[] sceneNotices=[];
    internal ViewerWindow(ViewerSettings initial,bool smoke=false,bool editorSmoke=false,bool effectsSmoke=false,bool openEditor=false,bool layoutCheckOnly=false)
    {
        SuspendLayout();
        Icon=new Icon(typeof(ViewerWindow),"vr-player.ico");
        this.editorSmoke=editorSmoke;
        this.effectsSmoke=effectsSmoke;
        this.smoke=smoke;settings=initial;configFolder=initial.ConfigFolder;inputModeAtLaunch=initial.UseSteamVrBindings;
        useSavedScene.Checked=initial.UseSavedPlaybackScene;
        Text=$"J5 Studio VR Player · {AppVersion}";ClientSize=new(1280,900);MinimumSize=new(1000,680);StartPosition=FormStartPosition.CenterScreen;
        Font=new("Segoe UI",10);BackColor=StudioDesktopTheme.Background;ForeColor=StudioDesktopTheme.Text;KeyPreview=true;
        distance.Value = (decimal)settings.Distance;
        horizontal.Value = (decimal)settings.Horizontal;
        heading.Value = Math.Clamp((decimal)settings.Heading, -180, 180);
        grid.Checked = settings.FloorGrid;
        walkSpeed.Value = (decimal)settings.MoveSpeed;
        snapAngle.Value = (decimal)settings.SnapTurnDegrees;
        locomotionEnabled.Checked = settings.ControllerLocomotion;
        BuildDesktopLayout();
        StudioDesktopTheme.Apply(this);
        controllerReadout.BackColor = StudioDesktopTheme.Status;
        locomotionEnabled.CheckedChanged += (_, _) => ConfigureNavigation();
        walkSpeed.ValueChanged += (_, _) => ConfigureNavigation();
        snapAngle.ValueChanged += (_, _) => ConfigureNavigation();
        InitializeCleanOutput();
        apply.Click+=async (_,_)=>await LoadScene();save.Click+=(_,_)=>Save();start.Click+=(_,_)=>StartVr();stop.Click+=(_,_)=>StopVr();
        viewport.Resize+=(_,_)=>{if(renderer!=null&&viewport.Width>0&&viewport.Height>0&&!closing)try{renderer.Resize(viewport.Width,viewport.Height);}catch(Exception ex){Fail(ex);}};
        viewport.MouseDown+=(_,e)=>{mouse=e.Location;viewport.Focus();viewport.Capture=true;};
        viewport.MouseUp+=(_,_)=>viewport.Capture=false;
        viewport.MouseMove+=(_,e)=>
        {
            int dx=e.X-mouse.X,dy=e.Y-mouse.Y;mouse=e.Location;
            if(vr!=null)return;
            if(e.Button==MouseButtons.Left){yaw-=dx*.006f;pitch=Math.Clamp(pitch+dy*.006f,-1.35f,1.35f);}
            if(e.Button==MouseButtons.Right){var right=new Vector3(MathF.Cos(yaw),0,-MathF.Sin(yaw));target-=right*dx*orbitDistance*.0015f;target+=Vector3.UnitY*dy*orbitDistance*.0015f;}
        };
        viewport.MouseWheel+=(_,e)=>{if(vr==null)orbitDistance=Math.Clamp(orbitDistance*MathF.Exp(-e.Delta*.001f),.2f,40);};
        KeyDown+=(_,e)=>
        {
            if(e.KeyCode==Keys.Escape){StopVr();e.Handled=true;return;}
            if(ActiveControl is TextBoxBase or NumericUpDown or ComboBox)return;
            if(e.KeyCode==Keys.R)ResetCamera();
            if(vr!=null)return;
            var forward=new Vector3(-MathF.Sin(yaw),0,-MathF.Cos(yaw));var right=new Vector3(MathF.Cos(yaw),0,-MathF.Sin(yaw));
            switch(e.KeyCode){case Keys.W:target+=forward*.12f;break;case Keys.S:target-=forward*.12f;break;case Keys.A:target-=right*.12f;break;case Keys.D:target+=right*.12f;break;}
        };
        FormClosing+=(_,e)=>
        {
            if(editor!=null&&!editor.Process.HasExited){e.Cancel=true;waitingForEditorClose=true;editor.RequestClose();status.Text="Close the editor and resolve any save dialogs before the viewer exits.";return;}
            editor?.Dispose();
            closing=true;EndArcade();SystemEvents.DisplaySettingsChanged-=CleanDisplaysChanged;DisableCleanOutput(false);cleanSettingsWindow?.Close();controllerFeedback.Dispose();feedbackWindow?.Close();renderEnabled=false;Application.Idle-=RenderWhenIdle;player.Dispose();effectAudio.Dispose();tvVideo.Dispose();vr?.Dispose();vr=null;renderer?.Dispose();renderer=null;
        };
        Application.Idle+=RenderWhenIdle;
        // All construction dimensions above are logical 96-DPI pixels. The manifest alone
        // does not scale hand-built WinForms controls or their absolute table rows.
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ResumeLayout(true);
        FormClosed+=(_,_)=>environmentVideo.Dispose();
        Shown+=async (_,_)=>
        {
            if(layoutCheckOnly)return;
            try
            {
                renderer=new(viewport.Handle,viewport.Width,viewport.Height);ScanAssets();ScanLibrary();await LoadScene();
                if((smoke||editorSmoke)&&scene!=null){OverlayReliabilityChecks.Gpu();renderer.VerifyStaticFrameReuse();renderer.VerifyLiveSmoothing();renderer.Upload(scene);renderer.VerifyControllerPointerDrawing();}
                ApplyCleanOutput();
                if(editorSmoke||openEditor)await OpenEditor();
                if(smoke&&scene!=null)
                {
                    var demo=library.FirstOrDefault(e=>e.Movie)??throw new InvalidOperationException("Smoke test needs a movie in Config.");
                    await LoadShow(demo);
                    if(player.Show==null)throw new InvalidOperationException("Movie UI loading failed during smoke test.");
                    player.Toggle();smokeFrames=0;smokeReady=true;
                }
                if(scene!=null)viewport.Focus();
            }
            catch(Exception ex){Fail(ex);}
        };
    }
    private void BuildPlaybackControls()
    {
        var host=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=125,Padding=new(10,6,10,6),ColumnCount=1,RowCount=3};
        host.ColumnStyles.Add(new(SizeType.Percent,100));
        host.RowStyles.Add(new(SizeType.Absolute,36));host.RowStyles.Add(new(SizeType.Absolute,38));host.RowStyles.Add(new(SizeType.Percent,100));
        var choose=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
        choose.RowStyles.Add(new(SizeType.Percent,100));
        choose.ColumnStyles.Add(new(SizeType.Absolute,115));choose.ColumnStyles.Add(new(SizeType.Percent,100));choose.ColumnStyles.Add(new(SizeType.Absolute,80));
        libraryType.Items.AddRange(["Movies","Sequences"]);libraryType.SelectedIndex=0;libraryType.Dock=DockStyle.Fill;libraryType.AccessibleName="Playback type";
        libraryType.SelectedIndexChanged+=(_,_)=>FillLibrary();
        var load=Button("Load",()=>{if(libraryPick.SelectedItem is LibraryEntry e)_=LoadShow(e);});load.Dock=DockStyle.Fill;
        choose.Controls.Add(libraryType,0,0);choose.Controls.Add(libraryPick,1,0);choose.Controls.Add(load,2,0);
        var buttons=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=Padding.Empty};
        buttons.RowStyles.Add(new(SizeType.Percent,100));
        for(int i=0;i<4;i++)buttons.ColumnStyles.Add(new(SizeType.Percent,25));
        var play=(StudioDesktopButton)Button("Play",()=>PlaybackAction(player.Toggle));play.Accent=true;playButton=play;
        var stopPlayback=Button("Stop",()=>PlaybackAction(()=>{player.Stop();scene?.Rig?.Reset();}));stopPlayback.Width=70;
        var next=Button("Next",()=>PlaybackAction(player.Next));next.Width=70;
        var refresh=Button("Refresh",ScanLibrary);
        int column=0;foreach(var button in new[]{playButton,stopPlayback,next,refresh}){button.Dock=DockStyle.Fill;button.Font=new(Font.FontFamily,9);buttons.Controls.Add(button,column++,0);}
        host.Controls.Add(choose,0,0);host.Controls.Add(buttons,0,1);host.Controls.Add(playbackStatus,0,2);workspace.Panel2.Controls.Add(host);
        playbackStatus.Text="Choose a movie or sequence. In VR, press A for the playback menu.";
    }
    private void ScanLibrary()
    {
        try
        {
            var errors=new List<string>();library=PlaybackLibrary.Scan(configFolder,errors);FillLibrary();
            if(errors.Count>0){Directory.CreateDirectory(Diagnostics.Folder);File.WriteAllLines(Path.Combine(Diagnostics.Folder,"library-scan.txt"),errors);status.Text=$"Library scanned; {errors.Count} unreadable files listed in Diagnostics/library-scan.txt.";}
            BuildVrHome();
        }
        catch(Exception ex){Fail(ex);}
    }
    private void FillLibrary()
    {
        libraryPick.AccessibleName=libraryType.SelectedIndex==0?"Movie":"Sequence";
        var selected=(libraryPick.SelectedItem as LibraryEntry)?.File;libraryPick.Items.Clear();
        libraryPick.Items.AddRange(library.Where(e=>e.Movie==(libraryType.SelectedIndex==0)).Cast<object>().ToArray());
        libraryPick.SelectedItem=libraryPick.Items.Cast<LibraryEntry>().FirstOrDefault(e=>e.File==selected);
        if(libraryPick.SelectedIndex<0&&libraryPick.Items.Count>0)libraryPick.SelectedIndex=0;
    }
    private async Task LoadShow(LibraryEntry entry)
    {
        EndArcade();
        if(editorMode)UseStandalone();
        if(loadingShow||loading||preparingScene)return;loadingShow=true;player.Stop();playbackWarnings="";playbackStatus.Text="Loading "+entry.Name+"…";
        vr?.Menu?.Set("Loading…",[new("Close menu",()=>vr?.Menu?.Navigation.Close())],entry.Name);
        try
        {
            string folder=Path.GetFullPath(configFolder);
            if(!string.Equals(folder,Path.GetFullPath(settings.ConfigFolder),StringComparison.OrdinalIgnoreCase))
            {
                await LoadScene();
                if(!string.Equals(folder,Path.GetFullPath(settings.ConfigFolder),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Apply the selected Config folder before loading playback.");
            }
            var show=await Task.Run(()=>PlaybackLibrary.Load(folder,entry));if(closing)return;
            playbackBase=ReadControls();preparedSequence="";sceneNotices=[];
            player.Load(show);
            await PreparePlaybackScene();if(closing)return;
            var unsupported=scene?.Rig?.Unsupported(show)??[];
            var warnings=show.Warnings.Concat(sceneNotices).Concat(unsupported.Length>0?["Unsupported motion controls: "+string.Join(", ",unsupported)]:Array.Empty<string>()).ToArray();
            playbackWarnings=warnings.Length==0?"":"Some effects are unavailable; review Details before playing.";
            Directory.CreateDirectory(Diagnostics.Folder);File.WriteAllText(Path.Combine(Diagnostics.Folder,"playback-report.txt"),show.Name+"\n"+string.Join('\n',warnings));
            scene?.Rig?.Reset();playbackStatus.Text=player.Status+(warnings.Length>0?" · "+playbackWarnings:"");
            BuildPlaybackMenu();
            if(warnings.Length>0)
            {
                status.Text=$"Loaded with {warnings.Length} compatibility notices. See playback Details or Diagnostics/playback-report.txt.";
                vr?.Menu?.Set("Playback compatibility",[new("Continue to playback controls",BuildPlaybackMenu),new("Choose something else",()=>BrowseVr(entry.Movie))],string.Join("  ",warnings).Truncate(670));
                if(vr==null&&!smoke)MessageBox.Show(this,string.Join("\n",warnings),"Playback compatibility",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        }
        catch(Exception ex){player.Unload();playbackStatus.Text="Playback could not load: "+ex.Message;BuildVrHome();if(vr!=null){status.Text=ex.Message;Diagnostics.Log(ex);vr.Menu?.Detail(ex.Message);}else Fail(ex);}
        finally{loadingShow=false;}
    }
    private async Task PreparePlaybackScene()
    {
        if(preparingScene||player.Current==null)return;
        preparedSequence=PlaybackSceneKey();
        if(!useSavedScene.Checked&&!player.Current.Effects.Any(c=>PlaybackEnvironment.IsCommand(c.Servo)&&c.Time<=player.Position))
        {
            bool running=player.Running;if(running)player.Toggle();preparingScene=true;
            try{await EnsurePropPlacement();await PreparePlaybackProps();}
            finally{preparingScene=false;if(running&&!closing)player.Toggle();}
            return;
        }
        bool resume=player.Running;if(resume)player.Toggle();preparingScene=true;apply.Enabled=save.Enabled=false;
        try
        {
            var basis=playbackBase??settings;var selection=PlaybackLibrary.Scene(basis.ConfigFolder,player.Current.SceneReference,basis.Robot,basis.Backdrop,player.Current.RobotModelReference,player.Current.SceneryModelReference,player.Current.StartingSetup,player.Current.Effects,player.Position,useSavedScene.Checked);
            sceneNotices=selection.Warnings;
            if(selection.Warnings.Length>0){playbackWarnings=string.Join(" ",selection.Warnings);status.Text=playbackWarnings;}
            string StageKey(ServoAnimator.UrdfStageSettings? stage)=>stage==null?"":System.Text.Json.JsonSerializer.Serialize(new{stage.DetectFloor,stage.FloorHeight,stage.Props,stage.RobotX,stage.RobotY,stage.HeadingDegrees});
            if(selection.Robot.Equals(settings.Robot,StringComparison.OrdinalIgnoreCase)&&selection.Backdrop.Equals(settings.Backdrop,StringComparison.OrdinalIgnoreCase)&&StageKey(selection.Stage)==StageKey(settings.PlaybackStage)&&settings.AuthoredPropPlacement==(player.Current.PropCues.Length>0)){settings.PlaybackEnvironment=selection.Background;settings.EnvironmentTime=selection.EnvironmentTime;await PreparePlaybackProps();return;}
            var next=System.Text.Json.JsonSerializer.Deserialize<ViewerSettings>(System.Text.Json.JsonSerializer.Serialize(basis))!;
            next.Robot=selection.Robot;next.Backdrop=selection.Backdrop;next.PlaybackStage=selection.Stage;next.PlaybackEnvironment=selection.Background;next.EnvironmentTime=selection.EnvironmentTime;next.AuthoredPropPlacement=player.Current.PropCues.Length>0;
            next.CleanOutputEnabled=settings.CleanOutputEnabled;next.CleanOutputDisplay=settings.CleanOutputDisplay;next.CleanOutputFullscreen=settings.CleanOutputFullscreen;next.CleanOutputWidth=settings.CleanOutputWidth;next.CleanOutputHeight=settings.CleanOutputHeight;next.CleanOutputOverlays=settings.CleanOutputOverlays;
            status.Text="Preparing saved playback scene…";
            var loaded=await Task.Run(()=>new UrdfReader().Load(next));if(closing)return;
            renderer!.Upload(loaded);scene=loaded;settings=next;ScanAssets();ResetCamera();
            await PreparePlaybackProps();
        }
        catch(Exception ex){player.Stop();resume=false;status.Text="Saved scene could not load: "+ex.Message;Diagnostics.Log(ex);throw;}
        finally{preparingScene=false;if(!closing){apply.Enabled=save.Enabled=true;if(resume)player.Toggle();}}
    }
    private void PlaybackAction(Action action)
    {
        if(arcade!=null){status.Text="Exit Laser Range before playing a movie or sequence.";return;}
        try{if(loadingShow||preparingScene)return;action();playbackStatus.Text=player.Status;if(playButton!=null)playButton.Text=player.TransportLabel;if(vr?.Menu?.LivePlaybackStatus==true)BuildPlaybackMenu();}
        catch(Exception ex){player.Stop();Fail(ex);}
    }
    private void BuildVrHome()
    {
        if(vr?.Menu is not {} menu)return;
        if(arcade!=null){BuildArcadeMenu();return;}
        menu.GoBack=()=>menu.Navigation.Close();
        menu.Set("J5 Studio · Home",[
            new("Library · Movies and sequences",BuildLibraryMenu),
            new("Playback · Transport and effects",BuildPlaybackMenu),
            new("Pose · Robot controls",()=>BeginInvoke(new Action(()=>_=OpenPoseMenu()))),
            new("Follow / Record · Body movements",()=>BeginInvoke(new Action(()=>_=OpenBodyMotion()))),
            new("Editor · Workspace",BuildVrEditorMenu),
            new("Game · Johnny 5 Laser Range",BuildArcadeMenu),
            new("Settings · Navigation and feedback",BuildVrSettingsMenu)],editorMode?"VR Editor connected. Choose a task. Back and Close are always below the page.":"Standalone player. Choose a task. Pose and Follow open the VR Editor when needed.");
    }
    private void BrowseVr(bool movies)
    {
        if(vr?.Menu is not {} menu)return;
        var rows=library.Where(e=>e.Movie==movies).Select(e=>new MenuRow(e.Name,()=>BeginInvoke(new Action(async()=>{if(editorMode)UseStandalone();await LoadShow(e);})))).ToList();
        menu.GoBack=BuildLibraryMenu;
        menu.Set(movies?"Movies":"Sequences",rows.ToArray(),"Library: "+settings.ConfigFolder+"\nSelect a title to load it, then choose Play. Movement pauses while this menu is open.");
    }
    private static NumericUpDown Number(decimal min,decimal max,decimal value,decimal step)=>new(){Minimum=min,Maximum=max,Value=value,Increment=step,DecimalPlaces=2,Width=108};
    private int MenuDpi => layoutCheckDpi ?? DeviceDpi;
    private int MenuPixels(int logical) => (int)Math.Round(logical * MenuDpi / 96.0);
    private Button Button(string text,Action action)
    {var button=new StudioDesktopButton{Text=text,Width=265,Height=34};button.Click+=(_,_)=>action();return button;}
    private record Asset(string Label,string Path){public override string ToString()=>Label;}
    private void ScanAssets()
    {
        if(!Directory.Exists(configFolder))throw new DirectoryNotFoundException("Choose the editor's Config folder first.");
        void Fill(ComboBox box,string folder,string selected,bool none)
        {
            box.Items.Clear();if(none)box.Items.Add(new Asset("None — studio floor",""));
            string path=Path.Combine(configFolder,"Models",folder);
            if(Directory.Exists(path))foreach(string file in Directory.EnumerateFiles(path,"*.urdf",SearchOption.AllDirectories))
            {
                var relative=Path.GetRelativePath(configFolder,file).Replace('\\','/');
                string folderName=Path.GetFileName(Path.GetDirectoryName(file))??"";
                string label=folderName switch{"MatrixConstruct"=>"Matrix Construct","Johnny5Backdrop"=>"Johnny 5 studio",_=>folderName+" / "+Path.GetFileNameWithoutExtension(file)};
                box.Items.Add(new Asset(label,relative));
            }
            box.SelectedItem=box.Items.Cast<Asset>().FirstOrDefault(a=>string.Equals(a.Path,selected,StringComparison.OrdinalIgnoreCase));
            if(box.SelectedIndex<0&&box.Items.Count>0)box.SelectedIndex=0;
        }
        var choices = ModelLocations.ListRobots(configFolder);
        var selectedRobot = ViewerSettings.SelectInstalledRobot(configFolder, settings.Robot, choices);
        robot.Items.Clear();
        foreach (var choice in choices)
        {
            var item = new Asset(choice.Name, Path.GetRelativePath(configFolder, choice.File).Replace('\\', '/'));
            robot.Items.Add(item);
            if (choice == selectedRobot) robot.SelectedItem = item;
        }
        Fill(backdrop,"Scenery",settings.Backdrop,true);
    }
    private ViewerSettings ReadControls()=>new(){ConfigFolder=Path.GetFullPath(configFolder),Robot=(robot.SelectedItem as Asset)?.Path??throw new InvalidOperationException("Choose a robot."),
        Backdrop=(backdrop.SelectedItem as Asset)?.Path??"",
        ControllerLocomotion=locomotionEnabled.Checked,MoveSpeed=(float)walkSpeed.Value,SnapTurnDegrees=(float)snapAngle.Value,
        UseEditorFollowBackdrop=settings.UseEditorFollowBackdrop,ShowFollowStatus=settings.ShowFollowStatus,ShowTransport=settings.ShowTransport,ControllerConfirmation=settings.ControllerConfirmation,ControllerFeedbackVolume=settings.ControllerFeedbackVolume,
        CleanOutputEnabled=settings.CleanOutputEnabled,CleanOutputDisplay=settings.CleanOutputDisplay,CleanOutputFullscreen=settings.CleanOutputFullscreen,CleanOutputWidth=settings.CleanOutputWidth,CleanOutputHeight=settings.CleanOutputHeight,CleanOutputOverlays=settings.CleanOutputOverlays,
        UseSteamVrBindings=inputMode.SelectedIndex==1,
        UseSavedPlaybackScene=useSavedScene.Checked,
        // Persist logical width so moving between monitors/computers keeps the same usable menu.
        MenuWidth=(int)Math.Round(workspace.SplitterDistance * 96.0 / MenuDpi),
        Distance=(float)distance.Value,Horizontal=(float)horizontal.Value,Heading=(float)heading.Value,FloorGrid=grid.Checked};
    private void ConfigureNavigation()
    {
        settings.ControllerLocomotion=locomotionEnabled.Checked;settings.MoveSpeed=(float)walkSpeed.Value;settings.SnapTurnDegrees=(float)snapAngle.Value;vr?.Configure(settings);
    }
    private async Task LoadScene()
    {
        if(editorMode){status.Text="Return to Standalone playback to change the viewer scene. In VR editing, use the editor's Scene Setup.";return;}
        if(loading||preparingScene)return;EndArcade();loading=true;apply.Enabled=save.Enabled=start.Enabled=false;
        try
        {
            var next=ReadControls();
            var progress=new Progress<string>(text=>{if(!closing)status.Text=text;});
            var loaded=await Task.Run(()=>new UrdfReader().Load(next,progress));
            if(closing)return;
            player.Unload();renderer!.Upload(loaded);scene=loaded;settings=next;ResetCamera();
            vr?.Configure(settings);
            renderEnabled=true;lastStats=clock.Elapsed.TotalSeconds;frames=0;
            string robotName=ModelLocations.RobotName(settings.ConfigFolder, settings.Resolve(settings.Robot));
            status.Text=$"Ready · {robotName} · {loaded.RobotHeightMetres:F2} m / {loaded.RobotHeightMetres/.3048f:F1} ft · {loaded.Triangles:N0} scene triangles · {renderer.AdapterName}"+(loaded.Warnings.Length>0?$" · {loaded.Warnings.Length} material warnings (see Diagnostics)":"");
            Diagnostics.WriteScene(loaded,settings);
        }
        catch(Exception ex){Fail(ex);}
        finally{loading=false;if(!closing){apply.Enabled=save.Enabled=true;start.Enabled=scene!=null&&vr==null;}}
    }
    private void Save()
    {
        try{ReadControls().Save();status.Text="Settings saved in Johnny5VR/Settings. Apply scene to use any pending placement changes.";}
        catch(Exception ex){Fail(ex);}
    }
    private void ResetCamera(){target=new(settings.Horizontal,(scene?.RobotHeightMetres??1)*.55f,-settings.Distance);yaw=.28f;pitch=.16f;orbitDistance=3.3f;}
    private void StartVr()
    {
        if(vr!=null||scene==null)return;
        try
        {
            var session=new VrSession(settings,inputModeAtLaunch);
            session.Configure(settings);
            session.BodyMotion.ToggleFeedback=PlayControllerFeedback;
            session.ToggleFollowSelections=ToggleFollowSelections;
            if(session.Menu!=null)session.Menu.RestoreRegularMenu=BuildVrHome;
            ConfigureTransport(session);
            try
            {
                renderEnabled=false;renderer?.Dispose();renderer=null;
                renderer=new(viewport.Handle,viewport.Width,viewport.Height,session.Adapter);renderer.Upload(scene);vr=session;
                if(editorMode&&editorReady&&editor!=null){vr.AttachEditor(editor.Process.Id,editor.Command,editor.Navigate,()=>editor.Desktop,editor.Pose,editor.Motion,editor.Config,editor.Recording);if(lastEditorFrame!=null)renderer.ApplyLive(lastEditorFrame,settings);vr.BodyMotion.Send=RouteBodyMotion;vr.BodyMotion.SendRecording=RouteBodyRecording;}
                ApplyCleanOutput();BuildVrHome();
                start.Enabled=false;stop.Enabled=true;UpdateConnectionStatus();status.Text="VR active · Index left stick: walk / strafe · Right stick: snap turn · Esc stops VR";
                lastStats=clock.Elapsed.TotalSeconds;frames=0;
            }
            catch{session.Dispose();throw;}
            finally{renderEnabled=true;}
        }
        catch(Exception ex){Fail(ex);}
    }
    private void StopVr()
    {
        EndArcade();
        vr?.Dispose();vr=null;start.Enabled=scene!=null;stop.Enabled=false;UpdateConnectionStatus();status.Text="Desktop preview · VR stopped";
    }
    private void Render()
    {
        if(rendering||closing||renderer==null||WindowState==FormWindowState.Minimized&&vr==null&&renderer?.CleanOutputActive!=true)return;
        rendering=true;
        BridgeTiming.BeginFrame(1000.0/(vr?.RefreshRate is >1 and var hz?hz:60));
        try
        {
            if(editorMode){var pumpStart=BridgeTiming.Start();PumpEditor();BridgeTiming.Stop(BridgeTiming.Section.Pump,pumpStart);if(tvWeight>0||vr?.Tv!=null)ClearTv();}
            else
            {
            player.Tick();
            if(!preparingScene&&player.Current!=null&&(preparedSequence!=PlaybackSceneKey()||propSequence!=player.Current||propRig!=scene?.Rig)&&!loadingShow)
            {
                _=PreparePlaybackSceneSafely();
            }
            if(arcade==null&&scene?.Rig is {} rig)
            {
                UpdatePlaybackEffects(rig);
                if(smoke&&smokeFrames>=35&&smokeFrames<=70)
                {
                    rig.Apply(new(){["servo:NeckTurn"]=(smokeFrames<55?-65:65,0,"NeckTurn"),["servo:IrisClose"]=(smokeFrames<55?-100:100,0,"IrisClose")});
                    renderer.UpdatePose(rig.Palette);renderer.Apertures=rig.Apertures;
                }
                else if(player.Current!=null){rig.Apply(player.Pose(),SecondaryMotion(rig));renderer.UpdatePose(rig.Palette);renderer.Apertures=rig.Apertures;}
                else{rig.Apply(new());renderer.UpdatePose(rig.Palette);renderer.Apertures=Vector4.Zero;}
                renderer.UpdateSecondary(rig,player.MouthAmplitude,player.RgbFrame);
                UpdatePlaybackProps(rig);
                UpdateVisualPlayback(rig);
                renderer.UpdateEffects(rig.Bolts.Concat(BeamParticles()).ToArray());
                UpdateEffectAudio(rig);
            }
            UpdateTv();
            if(Environment.TickCount64-lastPlaybackStatus>=250)
            {
                lastPlaybackStatus=Environment.TickCount64;
                if(playButton!=null)playButton.Text=player.TransportLabel;
                playbackStatus.Text=arcade?.Status??(loadingShow?"Loading playback…":player.Status+(playbackWarnings!=""?" · compatibility notices":""));
            }
            }
            if(smoke&&smokeFrames>=70)ApplySecondarySmoke();
            if(effectsSmoke)ApplyEffectsSmoke();
            var (eye,look)=TvPreviewCamera(target+new Vector3(MathF.Sin(yaw)*MathF.Cos(pitch),MathF.Sin(pitch),MathF.Cos(yaw)*MathF.Cos(pitch))*orbitDistance,target);
            bool tracked=renderer.Render(vr,Matrix4x4.CreateLookAt(eye,look,Vector3.UnitY),eye);
            if(settings.CleanOutputEnabled&&cleanOutputWindow!=null&&!renderer.CleanOutputActive)
                DisableCleanOutput(true,"Preview output unavailable — application preview restored. "+renderer.CleanOutputFailure);
            if(settings.CleanOutputEnabled&&settings.CleanOutputOverlays&&renderer.OverlayCaptureFailure.Length>0)status.Text="VR overlay capture unavailable; preview output continues with the scene. "+renderer.OverlayCaptureFailure;
            if(effectsSmoke)CaptureEffectsSmoke();
            if(smoke&&smokeFrames>=70)CaptureSecondarySmoke();
            if(editorSmoke)CheckEditorSmoke();
            if(smoke&&smokeFrames is 40 or 65)
            {
                renderer.Screenshot(Path.Combine(Diagnostics.Folder,smokeFrames==40?"animation-left.png":"animation-right.png"));
                if(smokeFrames==65)
                {
                    using var a=new Bitmap(Path.Combine(Diagnostics.Folder,"animation-left.png"));using var b=new Bitmap(Path.Combine(Diagnostics.Folder,"animation-right.png"));
                    int changed=0;for(int y=0;y<a.Height;y+=2)for(int x=0;x<a.Width;x+=2)if(a.GetPixel(x,y)!=b.GetPixel(x,y))changed++;
                    if(changed<200)throw new InvalidOperationException("Animated GPU poses did not change the rendered model.");
                    File.WriteAllText(Path.Combine(Diagnostics.Folder,"animation-render-check.txt"),$"PASS: two calibrated neck/iris poses changed {changed} sampled pixels in actual D3D11 output.");
                }
            }
            frames++;
            double elapsed=clock.Elapsed.TotalSeconds-lastStats;
            if(elapsed>=1){performance.Text=$"{(vr==null?"Preview":"VR submission")}: {frames/elapsed:F1} fps"+(vr!=null?$"\n{vr.Width} × {vr.Height} per eye\n{vr.InputStatus}":"")+(!tracked?"\nWaiting for headset tracking":"")+(BridgeTiming.Summary!=""?"\n"+BridgeTiming.Summary:"");if(vr!=null){controllerReadout.Text=vr.InputDetails+"\n"+vr.TimingStatus;vr.Menu?.PlaybackStatus(player.Status,player.Running);}frames=0;lastStats=clock.Elapsed.TotalSeconds;}
            if(smoke&&scene!=null&&smokeReady)
            {
                smokeFrames++;
                if(smokeFrames==10){workspace.SplitterDistance=500;PerformLayout();VerifyFixedControls();}
                if(smokeFrames==20){ClientSize=new(1000,680);PerformLayout();VerifyFixedControls();}
                if(smokeFrames==30){ClientSize=new(1280,900);workspace.SplitterDistance=420;PerformLayout();VerifyFixedControls();}
            }
            if(smoke&&scene!=null&&smokeFrames==130)
            {
                string path=Path.Combine(ViewerSettings.Home,"Diagnostics","desktop-preview.png");renderer.Screenshot(path);
                Diagnostics.VerifyScreenshot(path);
                using(var ui=new Bitmap(Width,Height))
                {
                    DrawToBitmap(ui,new Rectangle(0,0,Width,Height));
                    using var frame=new Bitmap(path);using var graphics=Graphics.FromImage(ui);
                    var position=PointToClient(viewport.PointToScreen(Point.Empty));
                    // DrawToBitmap excludes the native swap chain; compose its actual frame.
                    var border=new Point((Width-ClientSize.Width)/2,Height-ClientSize.Height-(Width-ClientSize.Width)/2);
                    graphics.DrawImage(frame,new Rectangle(position.X+border.X,position.Y+border.Y,viewport.Width,viewport.Height));
                    ui.Save(Path.Combine(ViewerSettings.Home,"Diagnostics","viewer-window.png"));
                }
                File.WriteAllText(Path.Combine(ViewerSettings.Home,"Diagnostics","smoke-result.txt"),"PASS: actual D3D11 rendering and screenshot content verified.");Close();
            }
        }
        catch(Exception ex){if(vr!=null)StopVr();else renderEnabled=false;Fail(ex);}
        finally
        {
            rendering=false;
            try
            {
                BridgeTiming.EndFrame();
                if(editorMode&&editor is {Process.HasExited:false})BridgeTiming.EditorProcess(editor.Process.Id);
                BridgeTiming.FlushIfDue((editorMode?"editor":"standalone")+(vr!=null?"-vr":"-desktop")+(vr?.BodyMotion.Following==true?"-follow":"")+(arcade!=null?"-game":""),vr?.EditorPanel==null?"":vr.EditorPanel.Visible?"shown":"hidden",vr?.RefreshRate??60);
            }
            // Timing must never interrupt rendering, even if Diagnostics cannot be written.
            catch(Exception ex){try{Diagnostics.Log(ex);}catch{}}
        }
    }
    private async Task PreparePlaybackSceneSafely()
    {
        try{await PreparePlaybackScene();}
        catch(Exception ex){player.Unload();playbackWarnings=ex.Message;BuildVrHome();}
    }
    private void VerifyFixedControls()
    {
        Rectangle InWindow(Control control) => desktopShell.RectangleToClient(control.Parent!.RectangleToScreen(control.Bounds));
        var windowBounds = Rectangle.Inflate(desktopShell.ClientRectangle, MenuPixels(1), MenuPixels(1));
        foreach (var control in new Control[] {start, stop, connectionStatus, status, diagnosticsToggle, libraryType, libraryPick, playButton!})
        {
            var bounds = InWindow(control);
            if (!control.Visible || !windowBounds.Contains(bounds) || bounds.Width < MenuPixels(65) || bounds.Height < MenuPixels(20))
                throw new InvalidOperationException($"A fixed action was clipped: {control.Text}; bounds {bounds}, client {ClientRectangle}, DPI {MenuDpi}");
        }
        var startBounds = InWindow(start);
        var stopBounds = InWindow(stop);
        var connectionBounds = InWindow(connectionStatus);
        if (startBounds.IntersectsWith(stopBounds) || connectionBounds.Bottom > startBounds.Top ||
            !InWindow(workspace.Panel1).Contains(startBounds) || !InWindow(workspace.Panel1).Contains(stopBounds))
            throw new InvalidOperationException("SteamVR controls must stay at the bottom of the sidebar below their status.");
    }
    // SteamVR's WaitGetPoses paces headset frames. A WinForms timer would cap
    // submission near the Windows timer rate, so use an idle render loop instead.
    private void RenderWhenIdle(object? sender,EventArgs e)
    {
        while(!closing&&!rendering&&renderEnabled&&renderer!=null&&scene!=null&&!PeekMessage(out _,IntPtr.Zero,0,0,0))
        {
            if(WindowState==FormWindowState.Minimized&&vr==null&&renderer?.CleanOutputActive!=true){WaitMessage();return;}
            Render();
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage{public IntPtr Window;public uint Message;public UIntPtr WParam;public IntPtr LParam;public uint Time;public Point Position;public uint Private;}
    [DllImport("user32.dll")][return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out NativeMessage message,IntPtr window,uint min,uint max,uint remove);
    [DllImport("user32.dll")][return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool WaitMessage();
    private void Fail(Exception ex)
    {
        Diagnostics.Log(ex);status.Text=ex.Message;
        if(smoke||editorSmoke||effectsSmoke){Environment.ExitCode=1;Close();}
        else MessageBox.Show(this,ex.Message,"J5 Studio VR Player",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
}

