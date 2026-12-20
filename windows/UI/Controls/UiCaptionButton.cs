using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

internal enum UiCaptionButtonKind
{
    Minimize,
    Maximize,
    Restore,
    Close
}

/// <summary>
/// 共享的 Win11 Fluent 无边框标题栏控制按钮（最小化 / 最大化 / 还原 / 关闭）。
/// </summary>
internal sealed class UiCaptionButton : Control
{
    private UiCaptionButtonKind _kind;
    private bool _hovered;
    private bool _pressed;

    public UiCaptionButton(UiCaptionButtonKind kind)
    {
        _kind = kind;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        BackColor = UiTheme.TitleBar;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public UiCaptionButtonKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value)
            {
                return;
            }

            _kind = value;
            Invalidate();
        }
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
        _pressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bg = _kind == UiCaptionButtonKind.Close
            ? (_pressed ? UiTheme.ClosePressed : _hovered ? UiTheme.CloseHover : UiTheme.TitleBar)
            : (_pressed ? UiTheme.Pressed : _hovered ? UiTheme.Hover : UiTheme.TitleBar);
        g.Clear(bg);

        var fg = _kind == UiCaptionButtonKind.Close && (_hovered || _pressed)
            ? Color.White
            : _hovered
                ? UiTheme.Text
                : UiTheme.Muted;
        var cx = ClientSize.Width / 2;
        var cy = ClientSize.Height / 2;
        var s = UiTheme.Scale(this, 10);
        var half = s / 2;
        using var pen = new Pen(fg, 1.2f);
        switch (_kind)
        {
            case UiCaptionButtonKind.Minimize:
                g.DrawLine(pen, cx - half, cy, cx + half, cy);
                break;
            case UiCaptionButtonKind.Maximize:
                g.DrawRectangle(pen, cx - half, cy - half, s, s);
                break;
            case UiCaptionButtonKind.Restore:
            {
                var offset = UiTheme.Scale(this, 2);
                var box = s - offset;
                g.DrawRectangle(pen, cx - half, cy - half + offset, box, box);
                g.DrawLine(pen, cx - half + offset, cy - half, cx - half + offset + box, cy - half);
                g.DrawLine(pen, cx - half + offset + box, cy - half, cx - half + offset + box, cy - half + box);
                break;
            }
            case UiCaptionButtonKind.Close:
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                g.DrawLine(pen, cx + half, cy - half, cx - half, cy + half);
                break;
        }
    }
}
