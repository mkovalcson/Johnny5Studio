using System.Numerics;

namespace Johnny5VR;

// Standalone playback of the editor's TV commands: URDF TV Front glides the view to face the backdrop TV,
// TV Show puts a picture or video on its screen, URDF TV Return glides back.
internal sealed partial class ViewerWindow
{
    // The headset stands where the editor's camera would frame the screen (its default 38° horizontal view).
    private static readonly double EditorTanHalfHorizontal=Math.Tan(19*Math.PI/180);
    private readonly TvVideoPlayer tvVideo=new();
    private string? tvImagePath;
    private TvPicture? tvImage;
    private string? tvShownPath;
    private string tvMessage="";
    private float tvWeight;
    private Vector3 tvShotEye,tvShotTarget;

    private void UpdateTv()
    {
        var state=!editorMode&&arcade==null&&scene!=null&&player.Current!=null?TvPlayback.StateAt(player.Effects,player.Position):TvPlaybackState.Inactive;
        var screen=state.Active?scene!.TvScreen(state.Front!.Screen):null;
        if(state.Active&&screen==null)TvNotice("URDF TV Front: this backdrop has no TV screen named "+state.Front!.Screen+".");
        if(screen==null){ClearTv();return;}
        float weight=(float)state.Weight;

        // Desktop preview: blend the orbit camera toward a square-on shot, as the editor does.
        double aspect=viewport.Height>0?viewport.Width/(double)viewport.Height:16/9.0;
        float previewDistance=screen.FitDistance(Math.Tan(Math.PI/6)*aspect,aspect,state.Front!.Fill);
        tvWeight=weight;tvShotTarget=screen.Center;tvShotEye=screen.Center+screen.Normal*previewDistance;

        // Headset: walk the viewer to the same framing distance the editor uses, facing the screen.
        float distance=screen.FitDistance(EditorTanHalfHorizontal,16/9.0,state.Front.Fill);
        if(vr!=null)vr.Tv=new(weight,screen.Center+screen.Normal*distance,screen.Center,state.FrontTime);

        renderer!.TvScreen=screen;renderer.TvOpacity=(float)state.Opacity;
        var show=state.Opacity>0?state.Show:null;
        if(show==null||show.IsBlank){tvVideo.Stop();tvShownPath=null;renderer.TvOpacity=0;return;}
        renderer.TvFit=show.Fit;
        string path=LibraryJson.Resolve(settings.ConfigFolder,show.Path);
        if(!File.Exists(path)){tvVideo.Stop();renderer.TvOpacity=0;TvNotice("TV Show: file not found: "+path);return;}
        if(!show.IsVideo)
        {
            tvVideo.Stop();
            if(!string.Equals(path,tvImagePath,StringComparison.OrdinalIgnoreCase))
            {
                tvImagePath=path;tvImage=null;
                try{tvImage=TvImage.Load(path);}
                catch(Exception ex) when(ex is ArgumentException or IOException or OutOfMemoryException){TvNotice("TV Show: "+ex.Message);}
            }
            if(tvImage!=null){renderer.SetTvPicture(tvImage);tvShownPath=path;}else renderer.TvOpacity=0;
            return;
        }
        tvImagePath=null;tvImage=null;
        tvVideo.Sync(path,show,state.MediaSeconds,player.Running,true);
        if(tvVideo.TakePicture() is {} picture){renderer.SetTvPicture(picture);tvShownPath=path;}
        if(tvVideo.Error.Length>0)TvNotice("TV Show: "+tvVideo.Error);
        // Until its first picture arrives the screen stays black, rather than showing an earlier show.
        if(!string.Equals(tvShownPath,path,StringComparison.OrdinalIgnoreCase))renderer.TvOpacity=0;
    }

    private void ClearTv()
    {
        tvVideo.Stop();tvWeight=0;tvShownPath=null;renderer?.ClearTv();if(vr!=null)vr.Tv=null;
    }

    private void TvNotice(string message)
    {
        if(message==tvMessage)return;
        tvMessage=message;Diagnostics.Log(new InvalidDataException(message));
        playbackWarnings=playbackWarnings.Contains(message)?playbackWarnings:(playbackWarnings==""?message:playbackWarnings+" · "+message);
    }

    /// <summary>The desktop preview camera, blended toward the TV while a TV Front is in effect.</summary>
    private (Vector3 Eye,Vector3 Target) TvPreviewCamera(Vector3 eye,Vector3 target)=>
        tvWeight<=0?(eye,target):(Vector3.Lerp(eye,tvShotEye,tvWeight),Vector3.Lerp(target,tvShotTarget,tvWeight));
}
