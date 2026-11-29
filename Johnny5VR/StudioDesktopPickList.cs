using System.Drawing.Drawing2D;

namespace Johnny5VR;

// Paint the closed field while keeping WinForms selection, keyboard handling,
// the native popup, and accessibility intact.
internal sealed class StudioDesktopPickList : ComboBox
{
    private bool hovered;

    public StudioDesktopPickList()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnDropDown(EventArgs e) { base.OnDropDown(e); Invalidate(); }
    protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? StudioDesktopTheme.Background);
        if (Width < 4 || Height < 4) return;
        float scale = DeviceDpi / 96f;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = StudioDesktopTheme.RoundedOutline(Width, Height, scale);
        using var fill = new SolidBrush(Enabled && (hovered || DroppedDown) ? StudioDesktopTheme.Panel : StudioDesktopTheme.Input);
        using var border = new Pen(Enabled && (Focused || DroppedDown) ? StudioDesktopTheme.Accent : StudioDesktopTheme.Divider);
        graphics.FillPath(fill, outline);
        graphics.DrawPath(border, outline);

        Color foreground = Enabled ? StudioDesktopTheme.Text : StudioDesktopTheme.Secondary;
        int padding = (int)Math.Round(10 * scale);
        int arrowSpace = (int)Math.Round(26 * scale);
        var label = new Rectangle(padding, 0, Math.Max(0, Width - padding - arrowSpace), Height);
        TextRenderer.DrawText(graphics, GetItemText(SelectedItem), Font, label, foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        float x = Width - 13 * scale, y = Height / 2f;
        using var chevron = new Pen(Enabled ? StudioDesktopTheme.Accent : foreground, Math.Max(1.4f, 1.4f * scale))
        { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float direction = DroppedDown ? -1 : 1;
        graphics.DrawLines(chevron, new PointF[] {
            new(x - 4 * scale, y - direction * 2 * scale),
            new(x, y + direction * 2 * scale),
            new(x + 4 * scale, y - direction * 2 * scale)
        });
    }
}
