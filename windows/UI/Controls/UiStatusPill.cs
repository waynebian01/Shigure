using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

internal enum StatusPillTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Danger,
    Info
}

/// <summary>
/// Fluent 紧凑状态徽章：语义色圆点 + 文本，支持悬停点击交互（用于标题栏运行态/编辑态区分与设置状态标识）。
/// </summary>
internal sealed class UiStatusPill : Control
{
    private StatusPillTone _tone = StatusPillTone.Neutral;
    private bool _showDot = true;
    private bool _interactive;
    private bool _hovered;
    private bool _pressed;

    public UiStatusPill()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(8.5F);
        Height = 26;
        Margin = Padding.Empty;
    }

    [DefaultValue(StatusPillTone.Neutral)]
    public StatusPillTone Tone
    {
        get => _tone;
        set
        {
            if (_tone == value)
            {
                return;
            }

            _tone = value;
            Invalidate();
        }
    }

    [DefaultValue(true)]
    public bool ShowDot
    {
        get => _showDot;
        set
        {
            if (_showDot == value)
            {
                return;
            }

            _showDot = value;
            UpdatePreferredWidth();
            Invalidate();
        }
    }

    [DefaultValue(false)]
    public bool Interactive
    {
        get => _interactive;
        set
        {
            if (_interactive == value)
            {
                return;
            }

            _interactive = value;
            Cursor = value ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    public void UpdateState(string text, StatusPillTone tone, bool? showDot = null)
    {
        var changed = Text != text || _tone != tone || (showDot is { } d && _showDot != d);
        if (!changed)
        {
            return;
        }

        _tone = tone;
        if (showDot is { } dot)
        {
            _showDot = dot;
        }

        Text = text;
        UpdatePreferredWidth();
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        UpdatePreferredWidth();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdatePreferredWidth();
    }

    private void UpdatePreferredWidth()
    {
        if (!AutoSize)
        {
            return;
        }

        var textSize = TextRenderer.MeasureText(
            string.IsNullOrEmpty(Text) ? " " : Text,
            Font,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var padH = UiTheme.Scale(this, 10);
        var dotReserve = _showDot ? UiTheme.Scale(this, 13) : 0;
        var targetWidth = Math.Max(UiTheme.Scale(this, 44), padH * 2 + dotReserve + textSize.Width + 2);
        var targetHeight = UiTheme.Scale(this, 26);
        if (Width != targetWidth || Height != targetHeight)
        {
            Size = new Size(targetWidth, targetHeight);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (_interactive)
        {
            _hovered = true;
            Invalidate();
        }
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
        if (_interactive && e.Button == MouseButtons.Left)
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiTheme.ResolveEffectiveBackColor(Parent));

        if (ClientSize.Width <= 2 || ClientSize.Height <= 2)
        {
            return;
        }

        var (bg, border, dotColor, textColor) = ResolvePalette();
        if (_interactive && _hovered)
        {
            bg = Blend(bg, Color.White, _pressed ? 0.04f : 0.09f);
            border = Blend(border, Color.White, 0.14f);
        }

        var bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        var radius = Math.Max(6, bounds.Height / 2);
        using (var path = UiTheme.CreateRoundedRectanglePath(bounds, radius))
        using (var bgBrush = new SolidBrush(bg))
        using (var borderPen = new Pen(border, 1f))
        {
            g.FillPath(bgBrush, path);
            g.DrawPath(borderPen, path);
        }

        var left = UiTheme.Scale(this, 10);
        if (_showDot)
        {
            var dotSize = UiTheme.Scale(this, 7);
            var dotY = (ClientSize.Height - dotSize) / 2;
            using var dotBrush = new SolidBrush(dotColor);
            g.FillEllipse(dotBrush, left, dotY, dotSize, dotSize);
            left += dotSize + UiTheme.Scale(this, 6);
        }

        var textBounds = new Rectangle(left, 0, Math.Max(0, ClientSize.Width - left - UiTheme.Scale(this, 8)), ClientSize.Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textBounds,
            textColor,
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPadding
            | TextFormatFlags.NoPrefix);
    }

    private (Color Background, Color Border, Color Dot, Color Text) ResolvePalette() => _tone switch
    {
        StatusPillTone.Accent => (UiTheme.AccentSoft, Color.FromArgb(54, 130, 126), UiTheme.Accent, UiTheme.Accent),
        StatusPillTone.Success => (UiTheme.SuccessSoft, Color.FromArgb(52, 114, 76), UiTheme.Success, UiTheme.Success),
        StatusPillTone.Warning => (UiTheme.WarningSoft, Color.FromArgb(132, 108, 52), UiTheme.Warning, UiTheme.Warning),
        StatusPillTone.Danger => (UiTheme.DangerSoft, Color.FromArgb(142, 68, 76), UiTheme.Danger, UiTheme.Danger),
        StatusPillTone.Info => (UiTheme.InfoSoft, Color.FromArgb(62, 104, 152), UiTheme.Info, UiTheme.Info),
        _ => (UiTheme.Field, UiTheme.CardBorder, UiTheme.Muted, UiTheme.Muted)
    };

    private static Color Blend(Color baseColor, Color tint, float amount)
    {
        var r = (int)Math.Round(baseColor.R + (tint.R - baseColor.R) * amount);
        var g = (int)Math.Round(baseColor.G + (tint.G - baseColor.G) * amount);
        var b = (int)Math.Round(baseColor.B + (tint.B - baseColor.B) * amount);
        return Color.FromArgb(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }
}
