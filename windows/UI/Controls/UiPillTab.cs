using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 编辑器分区标签：柔和圆角底 + 居中圆角 Accent 底部指示条，支持自适应测宽。
/// </summary>
internal sealed class UiPillTab : Control
{
    private bool _selected;
    private bool _hovered;
    private bool _pressed;
    private Font? _boldFont;

    public UiPillTab(string text)
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor,
            true);
        Text = text;
        Dock = DockStyle.Fill;
        Cursor = Cursors.Hand;
        BackColor = Color.Transparent;
        ForeColor = UiTheme.Muted;
        Margin = new Padding(2, 2, 2, 2);
        TabStop = true;
        AccessibleRole = AccessibleRole.PageTab;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }

            _selected = value;
            Invalidate();
        }
    }

    /// <summary>计算当前标签文本在当前 DPI 下的推荐显示宽度，用于按内容分配标签栏列宽。</summary>
    public int ComputePreferredWidth(int minWidthLogical = 52)
    {
        using var bold = new Font(Font, FontStyle.Bold);
        var textWidth = TextRenderer.MeasureText(
            string.IsNullOrEmpty(Text) ? " " : Text,
            bold,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        return Math.Max(UiTheme.Scale(this, minWidthLogical), textWidth + UiTheme.Scale(this, 22));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_pressed)
        {
            _pressed = false;
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(UiTheme.ResolveEffectiveBackColor(Parent));

        if (ClientSize.Width <= 2 || ClientSize.Height <= 2)
        {
            return;
        }

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        var radius = UiTheme.Scale(this, UiTheme.ControlCornerRadius);
        var fill = _selected
            ? (_pressed ? Color.FromArgb(40, 44, 52) : _hovered ? Color.FromArgb(52, 56, 65) : Color.FromArgb(45, 48, 56))
            : _pressed
                ? UiTheme.Pressed
                : _hovered
                    ? Color.FromArgb(39, 41, 47)
                    : Color.Transparent;

        if (fill.A > 0)
        {
            using var path = UiTheme.CreateRoundedRectanglePath(bounds, radius);
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, path);
            if (_selected)
            {
                using var border = new Pen(UiTheme.CardBorder, 1f);
                graphics.DrawPath(border, path);
            }
        }

        if (_selected)
        {
            var barH = Math.Max(2, UiTheme.Scale(this, 3));
            var barW = Math.Clamp((int)Math.Round(Width * 0.42f), UiTheme.Scale(this, 16), UiTheme.Scale(this, 36));
            var barRect = new Rectangle(
                (Width - barW) / 2,
                Math.Max(1, Height - barH - UiTheme.Scale(this, 2)),
                barW,
                barH);
            using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barH / 2));
            using var barBrush = new SolidBrush(UiTheme.Accent);
            graphics.FillPath(barBrush, barPath);
        }

        var textColor = _selected
            ? UiTheme.Accent
            : _hovered
                ? UiTheme.Text
                : UiTheme.Muted;
        var font = _selected ? (_boldFont ??= new Font(Font, FontStyle.Bold)) : Font;
        var textBounds = new Rectangle(
            UiTheme.Scale(this, 4),
            0,
            Math.Max(0, Width - UiTheme.Scale(this, 8)),
            Math.Max(1, Height - (_selected ? UiTheme.Scale(this, 2) : 0)));
        TextRenderer.DrawText(
            graphics,
            Text,
            font,
            textBounds,
            textColor,
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix);

        if (Focused && ShowFocusCues)
        {
            var focusBounds = Rectangle.Inflate(bounds, -1, -1);
            using var focusPath = UiTheme.CreateRoundedRectanglePath(focusBounds, radius);
            using var focusPen = new Pen(UiTheme.Accent, 1f);
            graphics.DrawPath(focusPen, focusPath);
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _boldFont?.Dispose();
        _boldFont = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _boldFont?.Dispose();
            _boldFont = null;
        }

        base.Dispose(disposing);
    }
}
