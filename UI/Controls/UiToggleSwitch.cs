using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 胶囊开关（ToggleSwitch），支持可选右侧说明文案。
/// </summary>
internal sealed class UiToggleSwitch : Control
{
    private bool _checked;
    private bool _hovered;
    private bool _pressed;
    private float _thumbProgress;
    private System.Windows.Forms.Timer? _animTimer;
    private string _onText = string.Empty;
    private string _offText = string.Empty;

    public UiToggleSwitch()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable
            | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = new Size(46, 26);
    }

    public void SizeToFit()
    {
        var pillW = UiTheme.Scale(this, 42);
        var labelText = !string.IsNullOrEmpty(Text) ? Text : (!string.IsNullOrEmpty(_onText) ? _onText : _offText);
        var targetHeight = UiTheme.Scale(this, 32);
        if (string.IsNullOrEmpty(labelText))
        {
            Size = new Size(pillW + UiTheme.Scale(this, 4), targetHeight);
            return;
        }

        var textWidth = TextRenderer.MeasureText(
            labelText,
            Font,
            new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        Size = new Size(pillW + UiTheme.Scale(this, 24) + textWidth, targetHeight);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SizeToFit();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (IsHandleCreated)
        {
            SizeToFit();
        }
        Invalidate();
    }

    public event EventHandler? CheckedChanged;

    [DefaultValue(false)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
            {
                return;
            }

            _checked = value;
            StartThumbAnimation();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DefaultValue("")]
    public string OnText
    {
        get => _onText;
        set
        {
            if (_onText == value)
            {
                return;
            }

            _onText = value ?? string.Empty;
            Invalidate();
        }
    }

    [DefaultValue("")]
    public string OffText
    {
        get => _offText;
        set
        {
            if (_offText == value)
            {
                return;
            }

            _offText = value ?? string.Empty;
            Invalidate();
        }
    }

    public void SetCheckedSilently(bool value)
    {
        if (_checked == value)
        {
            return;
        }

        _checked = value;
        _thumbProgress = value ? 1f : 0f;
        _animTimer?.Stop();
        Invalidate();
    }

    private void StartThumbAnimation()
    {
        if (!IsHandleCreated || !Visible)
        {
            _thumbProgress = _checked ? 1f : 0f;
            Invalidate();
            return;
        }

        _animTimer ??= CreateAnimTimer();
        _animTimer.Start();
        Invalidate();
    }

    private System.Windows.Forms.Timer CreateAnimTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 16 };
        timer.Tick += (_, _) =>
        {
            var target = _checked ? 1f : 0f;
            var diff = target - _thumbProgress;
            if (Math.Abs(diff) < 0.04f)
            {
                _thumbProgress = target;
                timer.Stop();
            }
            else
            {
                _thumbProgress += diff * 0.36f;
            }

            Invalidate();
        };
        return timer;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer?.Stop();
            _animTimer?.Dispose();
            _animTimer = null;
        }

        base.Dispose(disposing);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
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
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        Focus();
        _pressed = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        var toggle = _pressed && ClientRectangle.Contains(e.Location);
        _pressed = false;
        if (toggle)
        {
            Checked = !Checked;
        }
        else
        {
            Invalidate();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Enabled && e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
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
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiTheme.ResolveEffectiveBackColor(Parent));

        var pillW = UiTheme.Scale(this, 42);
        var pillH = UiTheme.Scale(this, 22);
        var pillY = Math.Max(0, (ClientSize.Height - pillH) / 2);
        var pillRect = new Rectangle(1, pillY, pillW, pillH);

        using (var pillPath = CreatePillPath(pillRect))
        {
            if (_checked)
            {
                var fill = !Enabled
                    ? UiTheme.AccentSoft
                    : _pressed
                        ? Color.FromArgb(62, 194, 181)
                        : _hovered
                            ? Color.FromArgb(106, 232, 219)
                            : UiTheme.Accent;
                using var fillBrush = new SolidBrush(fill);
                g.FillPath(fillBrush, pillPath);
            }
            else
            {
                var fill = !Enabled
                    ? UiTheme.SurfaceRaised
                    : _pressed
                        ? UiTheme.Pressed
                        : _hovered
                            ? UiTheme.Hover
                            : UiTheme.Background;
                using var fillBrush = new SolidBrush(fill);
                using var borderPen = new Pen(Enabled ? UiTheme.Muted : UiTheme.Border, 1.25f);
                g.FillPath(fillBrush, pillPath);
                g.DrawPath(borderPen, pillPath);
            }
        }

        // 拇指圆点（平滑插值滑动 + 按下微幅拉伸，体现 Fluent 2 手感）。
        var pad = UiTheme.Scale(this, 4);
        var knobSize = Math.Max(8, pillH - pad * 2);
        var knobWidth = _pressed ? knobSize + UiTheme.Scale(this, 3) : knobSize;
        var minX = pillRect.Left + pad;
        var maxX = pillRect.Right - pad - knobWidth;
        var knobX = (int)Math.Round(minX + (maxX - minX) * _thumbProgress);
        var knobY = pillRect.Top + pad;
        var knobRect = new Rectangle(knobX, knobY, knobWidth, knobSize);
        var knobColor = _checked
            ? Color.FromArgb(11, 34, 34)
            : Enabled ? UiTheme.Text : UiTheme.Muted;
        using (var knobPath = CreatePillPath(knobRect))
        using (var knobBrush = new SolidBrush(knobColor))
        {
            g.FillPath(knobBrush, knobPath);
        }

        var labelText = !string.IsNullOrEmpty(Text)
            ? Text
            : _checked ? _onText : _offText;
        if (!string.IsNullOrEmpty(labelText))
        {
            var textLeft = pillRect.Right + UiTheme.Scale(this, 8);
            var textRect = new Rectangle(textLeft, 0, Math.Max(0, ClientSize.Width - textLeft), ClientSize.Height);
            TextRenderer.DrawText(
                g,
                labelText,
                Font,
                textRect,
                Enabled ? UiTheme.Text : UiTheme.Muted,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix);
        }

        if (Focused && ShowFocusCues)
        {
            var focusRect = Rectangle.Inflate(pillRect, 1, 1);
            using var focusPath = CreatePillPath(focusRect);
            using var focusPen = new Pen(UiTheme.Accent, 1f);
            g.DrawPath(focusPen, focusPath);
        }
    }

    private static GraphicsPath CreatePillPath(Rectangle bounds)
    {
        var path = new GraphicsPath();
        var diameter = Math.Max(1, bounds.Height);
        if (bounds.Width <= diameter)
        {
            path.AddEllipse(bounds);
            return path;
        }

        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90, 180);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 180);
        path.CloseFigure();
        return path;
    }
}
