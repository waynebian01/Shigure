using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 卡片容器：柔和层次底色 + 1px 精致描边 + 顶部微高光，支持搜索定位脉冲高亮。
/// </summary>
internal sealed class UiCardPanel : TableLayoutPanel
{
    private Color _fillColor = UiTheme.SurfaceRaised;
    private Color _borderColor = UiTheme.CardBorder;
    private bool _showBorder = true;
    private int _cornerRadius = UiTheme.CardCornerRadius;
    private float _highlightStrength;
    private System.Windows.Forms.Timer? _highlightTimer;

    public UiCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor
    {
        get => _fillColor;
        set
        {
            if (_fillColor == value)
            {
                return;
            }

            _fillColor = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            if (_borderColor == value)
            {
                return;
            }

            _borderColor = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBorder
    {
        get => _showBorder;
        set
        {
            if (_showBorder == value)
            {
                return;
            }

            _showBorder = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            var next = Math.Max(0, value);
            if (_cornerRadius == next)
            {
                return;
            }

            _cornerRadius = next;
            Invalidate();
        }
    }

    /// <summary>触发一次短暂的 Accent 描边高亮脉冲（用于搜索跳转定位）。</summary>
    public void PulseHighlight()
    {
        _highlightStrength = 1f;
        _highlightTimer ??= CreateHighlightTimer();
        _highlightTimer.Start();
        Invalidate();
    }

    private System.Windows.Forms.Timer CreateHighlightTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += (_, _) =>
        {
            _highlightStrength -= 0.045f;
            if (_highlightStrength <= 0f)
            {
                _highlightStrength = 0f;
                timer.Stop();
            }

            Invalidate();
        };
        return timer;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _highlightTimer?.Stop();
            _highlightTimer?.Dispose();
            _highlightTimer = null;
        }

        base.Dispose(disposing);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (ClientSize.Width <= 2 || ClientSize.Height <= 2)
        {
            return;
        }

        var bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        var radius = UiTheme.Scale(this, CornerRadius);
        using var path = UiTheme.CreateRoundedRectanglePath(bounds, radius);
        using var fill = new SolidBrush(FillColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, path);

        if (_showBorder)
        {
            using var border = new Pen(_borderColor, 1f);
            e.Graphics.DrawPath(border, path);

            // Fluent 顶部柔和微高光（仅在圆角内水平段绘制，增强立体层次）。
            var highlightInset = Math.Min(radius, bounds.Width / 4);
            if (bounds.Width > highlightInset * 2 + 4)
            {
                using var topHighlight = new Pen(Color.FromArgb(42, UiTheme.CardTopHighlight), 1f);
                e.Graphics.DrawLine(topHighlight, bounds.Left + highlightInset, bounds.Top + 1, bounds.Right - highlightInset, bounds.Top + 1);
            }
        }

        if (_highlightStrength > 0f)
        {
            var alpha = Math.Clamp((int)Math.Round(220 * _highlightStrength), 0, 255);
            using var glowPen = new Pen(Color.FromArgb(alpha, UiTheme.Accent), 1.75f);
            e.Graphics.DrawPath(glowPen, path);
        }
    }

    protected override void OnPaint(PaintEventArgs e) => base.OnPaint(e);
}
