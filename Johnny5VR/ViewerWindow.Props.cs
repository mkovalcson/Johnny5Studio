namespace Johnny5VR;
internal sealed partial class ViewerWindow
{
    private VrPropPlayback? propPlayback;
    private PlaybackSequence? propSequence;
    private AnimationRig? propRig;
    private async Task EnsurePropPlacement()
    {
        bool required=player.Current?.PropCues.Length>0;
        if(settings.AuthoredPropPlacement==required)return;
        var next=System.Text.Json.JsonSerializer.Deserialize<ViewerSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
        next.PlaybackStage=settings.PlaybackStage;next.PlaybackEnvironment=settings.PlaybackEnvironment;next.EnvironmentTime=settings.EnvironmentTime;next.AuthoredPropPlacement=required;
        var loaded=await Task.Run(()=>new UrdfReader().Load(next));if(closing)return;
        renderer!.Upload(loaded);scene=loaded;settings=next;ResetCamera();
    }
    private async Task PreparePlaybackProps()
    {
        var sequence=player.Current;var loaded=scene;
        if(sequence==null||loaded?.Rig==null){propPlayback=null;propSequence=null;renderer?.HideTimelineProps();return;}
        if(propSequence==sequence&&propRig==loaded.Rig&&propPlayback!=null)return;
        renderer?.HideTimelineProps();
        if(sequence.PropCues.Length==0){propPlayback=null;propSequence=sequence;propRig=loaded.Rig;return;}
        int epoch=player.Epoch;var configRoot=settings.ConfigFolder;var stage=settings.PlaybackStage;
        var prepared=await Task.Run(()=>new VrPropPlayback(configRoot,sequence,loaded,stage,player.PoseAt,epoch));
        if(closing||sequence!=player.Current||!ReferenceEquals(scene,loaded))return;
        propPlayback=prepared;propSequence=sequence;propRig=loaded.Rig;renderer?.PrepareTimelineProps(prepared);
    }
    private void UpdatePlaybackProps(AnimationRig rig)
    {
        if(propPlayback==null||propSequence!=player.Current||propRig!=rig){renderer?.HideTimelineProps();return;}
        if(propPlayback.Epoch!=player.Epoch)propPlayback.Reset(player.PoseAt,player.Epoch);
        renderer?.UpdateTimelineProps(propPlayback.Update(Math.Min(player.Position,player.Current!.Duration),rig));
    }
}

