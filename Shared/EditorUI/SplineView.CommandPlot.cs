namespace ServoAnimator;

public partial class SplineView
{
    internal const float CombinedTopInset = 44f;

    private static float GraphPadding(float height) => Math.Min(8f, height / 4);

    internal static float StandardValueY(double value, float height)
    {
        float pad = GraphPadding(height);
        return (float)(height - pad - (value + 100) / 200 * (height - 2 * pad));
    }

    private (float Top, float Height) GraphBounds(int lane) =>
        CombinedMode
            ? CombinedGraphBounds((float)ActualHeight, ThreeLanes, lane, SyncTarget?.MediaLaneHeight(ThreeLanes ? lane : -1) ?? 0)
            : (0, (float)ActualHeight);

    internal static (float Top, float Height) CombinedGraphBounds(float height, bool split, int lane, float mediaHeight)
    {
        if (!split) return (0, Math.Max(1, height - mediaHeight));

        float laneHeight = height / 3;
        float available = laneHeight - WaveformView.AxisHeight - mediaHeight;
        float topPadding = Math.Clamp(available - 18, 0, CombinedTopInset);
        return (lane * laneHeight + topPadding, Math.Max(1, available - topPadding));
    }
}
