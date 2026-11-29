namespace ServoAnimator;
public partial class MainWindow
{
    // Kept outside EditorUrdfState: volatile timings must never invalidate edit tokens.
    private object EditorPreviewDiagnostics()
    {
        var loop=UrdfRenderLoop.Current;
        var views=new List<object>();
        ForEachHeadView(view=>
        {
            _propPlayback.TryGetValue(view,out var props);
            views.Add(new { model=view.LoadedModelFile, visible=view.IsVisible, loaded=view.IsLoaded,
                renderer=view.ActiveRenderer.ToString(), adapter=view.RendererAdapter, rendererError=view.RendererError,
                presentation=view.Dx11PresentationDiagnostics, syncMilliseconds=view.RendererSyncMilliseconds, renderedFrames=view.Dx11RenderedFrames,
                inkSampledTo=props?.Ink?.SampledTo, inkLagSeconds=props?.Ink==null?(double?)null:Math.Max(0,_cursorTime-Math.Max(props.Ink.SampledTo,props.Ink.LiveSampledTo)),
                inkHistoryLagSeconds=props?.Ink==null?(double?)null:Math.Max(0,_cursorTime-props.Ink.SampledTo),
                inkSliceMilliseconds=props?.LastInkSliceMilliseconds, historicalHandCount=props?.Hands.Count, travelCacheCount=props?.Travel.Count });
        });
        return new { cursorSeconds=_cursorTime, animationMilliseconds=loop.AnimationMilliseconds,
            updateMilliseconds=loop.UpdateMilliseconds,synchronizeMilliseconds=loop.SynchronizeMilliseconds,
            renderMilliseconds=loop.RenderMilliseconds,callbackMilliseconds=loop.CallbackMilliseconds,views };
    }
}
