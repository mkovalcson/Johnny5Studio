using System.IO;
using System.Windows.Threading;
namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckStartupModel(Action<bool,string> check)
    {
        var previousDoc=_doc;var previousFolders=_folders;
        string root=Path.Combine(Path.GetTempPath(),"J5Startup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string first=Path.Combine(root,"first.urdf"),second=Path.Combine(root,"second.urdf");
        const string xml="<robot name='Startup test'><link name='head_link'><visual><geometry><box size='.1 .1 .1'/></geometry></visual></link></robot>";
        File.WriteAllText(first,xml);File.WriteAllText(second,xml);
        new UrdfModelSettings{ModelFile=first}.Save(root);
        try
        {
            _folders=new FolderSettings{ConfigFolder=root};_doc=new AnimationDocument{UrdfRobotModelFile="second.urdf"};
            check(ChooseStartupModel(root,_doc).File==second,"Startup selects the sequence model before preparing the global default.");
            _doc.UrdfRobotModelFile=second;
            check(ChooseStartupModel(root,_doc).File==second,"Absolute sequence model references are resolved at startup.");
            _doc.UrdfRobotModelFile="";
            check(ChooseStartupModel(root,_doc).File==first,"Sequences without a model use the configured default for the first load.");
            _doc.UrdfRobotModelFile="missing.urdf";bool missing=false;
            try{ChooseStartupModel(root,_doc);}catch(FileNotFoundException){missing=true;}
            check(missing,"A missing sequence model reports an error instead of loading an unrelated default.");
            _doc.UrdfRobotModelFile="first.urdf";
            var pending=ResolveStartupModelAsync();
            check(!pending.IsCompleted && EmbeddedHeadView.StartupModelResolver!=null,"The editor viewport waits for startup document restoration before choosing its model.");
            _doc.UrdfRobotModelFile="second.urdf";_startupDocumentReady.TrySetResult(true);
            PumpStartupTask(pending);
            check(pending.Result.File==second,"Startup reads the restored document after the restoration gate opens.");
            var preview=new RobotHeadView(true){PresentationRootOverride=root};
            var config=UrdfConfiguration.CreateDefault(first);config.Presentation.BackgroundMode=UrdfBackgroundMode.Color;
            preview.SetUrdfConfiguration(config);preview.SetTimelineBackground(config.Presentation);
            int choices=0,installed=0;
            preview.StartupModelResolver=()=>Task.FromResult(new RobotHeadView.StartupModelSelection(root,++choices==1?first:second));
            preview.StartupRobotLoaded+=()=>{installed++;check(preview.LoadedModelFile==second,"A model choice changed during preparation never installs the obsolete robot.");};
            try
            {
                var load=preview.ResumeStartupPreviewIfEmptyAsync();PumpStartupTask(load);
                check(installed==1 && preview.LoadedModelFile==second && !preview.StartupRobotPending,"Startup installs the final sequence model once and finishes loading.");
            }
            finally{preview.CancelStartupPreview();preview.SelectRenderer(UrdfRenderer.Wpf);}
        }
        finally{_doc=previousDoc;_folders=previousFolders;}
    }
    private static void PumpStartupTask(Task task)
    {
        var frame=new DispatcherFrame();bool timedOut=false;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
        timer.Tick+=(_,_)=>{timedOut=true;frame.Continue=false;};timer.Start();
        var dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;
        task.ContinueWith(_=>dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)),TaskScheduler.Default);
        try{if(!task.IsCompleted)Dispatcher.PushFrame(frame);if(timedOut)throw new TimeoutException("Startup model check timed out.");task.GetAwaiter().GetResult();}
        finally{timer.Stop();}
    }
}
