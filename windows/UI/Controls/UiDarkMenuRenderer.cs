using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// 共享的深色 Fluent 菜单渲染器，供系统托盘菜单与级联下拉菜单复用。
/// </summary>
internal sealed class UiDarkMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly bool _centeredCascadeMode;
    private readonly Func<ToolStripItem, bool>? _isHeaderItem;

    public UiDarkMenuRenderer(bool centeredCascadeMode = false, Func<ToolStripItem, bool>? isHeaderItem = null)
        : base(new UiDarkMenuColorTable(centeredCascadeMode))
    {
        _centeredCascadeMode = centeredCascadeMode;
        _isHeaderItem = isHeaderItem;
        RoundedEdges = true;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(UiTheme.SurfaceRaised);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        using var pen = new Pen(UiTheme.CardBorder);
        e.Graphics.DrawRectangle(pen, bounds);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(UiTheme.Divider, 1f);
        e.Graphics.DrawLine(pen, 10, y, Math.Max(10, e.Item.Width - 10), y);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (_centeredCascadeMode)
        {
            if (_isHeaderItem?.Invoke(e.Item) == true)
            {
                using var headerFill = new SolidBrush(UiTheme.Background);
                e.Graphics.FillRectangle(headerFill, FullRowBounds(e.Item));
                return;
            }

            if (!e.Item.Selected && !e.Item.Pressed)
            {
                return;
            }

            var pill = Rectangle.Inflate(FullRowBounds(e.Item), -4, -1);
            if (pill.Width <= 2 || pill.Height <= 2)
            {
                return;
            }

            DrawHighlightPill(e.Graphics, pill, radius: 5, UiTheme.MenuHover, UiTheme.Accent,
                barHeight: Math.Min(14, Math.Max(6, pill.Height - 6)));
            return;
        }

        if (!e.Item.Selected)
        {
            return;
        }

        var bounds = new Rectangle(3, 2, e.Item.Width - 6, e.Item.Height - 4);
        var isDanger = e.Item.ForeColor == UiTheme.Danger;
        DrawHighlightPill(
            e.Graphics,
            bounds,
            radius: 6,
            isDanger ? UiTheme.DangerSoft : UiTheme.MenuHover,
            isDanger ? UiTheme.Danger : UiTheme.Accent,
            barHeight: Math.Min(16, Math.Max(8, bounds.Height - 10)));
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!_centeredCascadeMode)
        {
            base.OnRenderItemText(e);
            return;
        }

        var color = e.Item.Enabled ? e.Item.Selected ? UiTheme.Accent : UiTheme.Text : UiTheme.Muted;
        // 不采用系统为图标和箭头预留的不对称文字区域，按整行中心绘制。
        var menuWidth = e.Item.Owner?.ClientSize.Width ?? e.Item.Width;
        TextRenderer.DrawText(
            e.Graphics,
            e.Text,
            e.TextFont ?? e.Item.Font,
            new Rectangle(4 - e.Item.Bounds.Left, 0, Math.Max(0, menuWidth - 8), e.Item.Height),
            color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item?.Enabled == false ? UiTheme.Muted : UiTheme.Text;
        base.OnRenderArrow(e);
    }

    private static Rectangle FullRowBounds(ToolStripItem item)
        => new(1 - item.Bounds.Left, 0, Math.Max(0, (item.Owner?.ClientSize.Width ?? item.Width) - 2), item.Height);

    private static void DrawHighlightPill(
        Graphics graphics,
        Rectangle bounds,
        int radius,
        Color fillColor,
        Color accentColor,
        int barHeight)
    {
        var prevSmooth = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = UiTheme.CreateRoundedRectanglePath(bounds, radius))
        using (var brush = new SolidBrush(fillColor))
        {
            graphics.FillPath(brush, path);
        }

        var barRect = new Rectangle(bounds.Left + 2, bounds.Top + Math.Max(2, (bounds.Height - barHeight) / 2), 3, barHeight);
        using (var barPath = UiTheme.CreateRoundedRectanglePath(barRect, 1))
        using (var barBrush = new SolidBrush(accentColor))
        {
            graphics.FillPath(barBrush, barPath);
        }

        graphics.SmoothingMode = prevSmooth;
    }

    private sealed class UiDarkMenuColorTable(bool centeredCascadeMode) : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => UiTheme.SurfaceRaised;
        public override Color MenuItemSelected => centeredCascadeMode ? UiTheme.MenuHover : UiTheme.Hover;
        public override Color MenuItemBorder => centeredCascadeMode ? UiTheme.CardBorder : UiTheme.Border;
        public override Color ToolStripBorder => centeredCascadeMode ? UiTheme.CardBorder : UiTheme.Border;
        public override Color ImageMarginGradientBegin => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientMiddle => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientEnd => UiTheme.SurfaceRaised;
        public override Color SeparatorDark => UiTheme.Divider;
        public override Color SeparatorLight => UiTheme.Divider;
    }
}
