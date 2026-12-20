using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 分段选择器：圆角轨道内嵌高亮胶囊，用于 2–4 个互斥选项的直观切换。
/// </summary>
internal sealed class UiSegmentedControl : Control
{
    internal sealed record SegmentItem(string Value, string Label, string? ToolTip = null);

    private readonly List<SegmentItem> _items = [];
    private readonly ToolTip _toolTip = new();
    private Font? _boldFont;
    private int _selectedIndex = -1;
    private float _visualIndex = -1f;
    private System.Windows.Forms.Timer? _slideTimer;
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private int _lastTipIndex = -1;
    private bool _suppressSelectionChanged;

    public UiSegmentedControl()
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
        Size = new Size(240, UiTheme.ActionButtonHeight);
        MinimumSize = new Size(120, 32);
    }

    public event EventHandler? SelectedIndexChanged;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<SegmentItem> Items => _items;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var next = _items.Count == 0 ? -1 : Math.Clamp(value, 0, _items.Count - 1);
            if (_selectedIndex == next)
            {
                return;
            }

            _selectedIndex = next;
            StartSlideAnimation();
            if (!_suppressSelectionChanged)
            {
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? SelectedValue
    {
        get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex].Value : null;
        set
        {
            var index = _items.FindIndex(item => string.Equals(item.Value, value, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                SelectedIndex = index;
            }
        }
    }

    public void SetItems(IEnumerable<SegmentItem> items, int selectedIndex = 0)
    {
        _suppressSelectionChanged = true;
        try
        {
            _items.Clear();
            _items.AddRange(items);
            _hoveredIndex = -1;
            _pressedIndex = -1;
            _lastTipIndex = -1;
            _selectedIndex = _items.Count == 0 ? -1 : Math.Clamp(selectedIndex, 0, _items.Count - 1);
            _visualIndex = _selectedIndex;
            _slideTimer?.Stop();
        }
        finally
        {
            _suppressSelectionChanged = false;
        }

        Invalidate();
    }

    /// <summary>按当前 DPI 下各分段标签的最大宽度计算紧凑且不截断的总宽度。</summary>
    public int ComputePreferredWidth(int minSegmentWidthLogical = 76)
    {
        if (_items.Count == 0)
        {
            return UiTheme.Scale(this, 120);
        }

        var padH = UiTheme.Scale(this, 24);
        var minSeg = UiTheme.Scale(this, minSegmentWidthLogical);
        var maxSeg = minSeg;
        using var boldFont = new Font(Font, FontStyle.Bold);
        foreach (var item in _items)
        {
            var measured = TextRenderer.MeasureText(
                item.Label,
                boldFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            maxSeg = Math.Max(maxSeg, measured + padH);
        }

        return maxSeg * _items.Count + UiTheme.Scale(this, 8);
    }

    public void SetSelectedIndexSilently(int index)
    {
        var next = _items.Count == 0 ? -1 : Math.Clamp(index, 0, _items.Count - 1);
        if (_selectedIndex == next)
        {
            return;
        }

        _selectedIndex = next;
        _visualIndex = next;
        _slideTimer?.Stop();
        Invalidate();
    }

    private void StartSlideAnimation()
    {
        if (!IsHandleCreated || !Visible || _visualIndex < 0 || _selectedIndex < 0)
        {
            _visualIndex = _selectedIndex;
            Invalidate();
            return;
        }

        _slideTimer ??= CreateSlideTimer();
        _slideTimer.Start();
        Invalidate();
    }

    private System.Windows.Forms.Timer CreateSlideTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 16 };
        timer.Tick += (_, _) =>
        {
            var target = (float)_selectedIndex;
            var diff = target - _visualIndex;
            if (Math.Abs(diff) < 0.025f)
            {
                _visualIndex = target;
                timer.Stop();
            }
            else
            {
                _visualIndex += diff * 0.36f;
            }

            Invalidate();
        };
        return timer;
    }

    public void SetSelectedValueSilently(string? value)
    {
        var index = _items.FindIndex(item => string.Equals(item.Value, value, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            SetSelectedIndexSilently(index);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _slideTimer?.Stop();
            _slideTimer?.Dispose();
            _slideTimer = null;
            _boldFont?.Dispose();
            _boldFont = null;
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _boldFont?.Dispose();
        _boldFont = null;
    }

    private Font GetBoldFont() => _boldFont ??= new Font(Font, FontStyle.Bold);

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var next = HitTestIndex(e.Location);
        if (next != _hoveredIndex)
        {
            _hoveredIndex = next;
            Invalidate();
        }

        if (next != _lastTipIndex)
        {
            _lastTipIndex = next;
            var tip = next >= 0 && next < _items.Count ? _items[next].ToolTip : null;
            _toolTip.SetToolTip(this, tip ?? string.Empty);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoveredIndex = -1;
        _pressedIndex = -1;
        _lastTipIndex = -1;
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
        var index = HitTestIndex(e.Location);
        if (index >= 0)
        {
            _pressedIndex = index;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!Enabled || e.Button != MouseButtons.Left)
        {
            return;
        }

        var index = HitTestIndex(e.Location);
        var clicked = _pressedIndex >= 0 && index == _pressedIndex;
        _pressedIndex = -1;
        if (clicked)
        {
            SelectedIndex = index;
        }
        else
        {
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled || _items.Count == 0)
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Left:
                SelectedIndex = (_selectedIndex <= 0 ? _items.Count - 1 : _selectedIndex - 1);
                e.Handled = true;
                break;
            case Keys.Right:
                SelectedIndex = (_selectedIndex + 1) % _items.Count;
                e.Handled = true;
                break;
            case Keys.Home:
                SelectedIndex = 0;
                e.Handled = true;
                break;
            case Keys.End:
                SelectedIndex = _items.Count - 1;
                e.Handled = true;
                break;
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

    private int HitTestIndex(Point point)
    {
        if (_items.Count == 0 || !ClientRectangle.Contains(point))
        {
            return -1;
        }

        var inset = UiTheme.Scale(this, 3);
        var innerWidth = Math.Max(1, ClientSize.Width - inset * 2);
        var segWidth = innerWidth / (float)_items.Count;
        var index = (int)Math.Floor((point.X - inset) / segWidth);
        return Math.Clamp(index, 0, _items.Count - 1);
    }

    private Rectangle GetSegmentBounds(int index)
    {
        var inset = UiTheme.Scale(this, 3);
        var innerWidth = Math.Max(1, ClientSize.Width - inset * 2);
        var innerHeight = Math.Max(1, ClientSize.Height - inset * 2);
        var left = inset + (int)Math.Round(index * (innerWidth / (double)_items.Count));
        var right = index == _items.Count - 1
            ? ClientSize.Width - inset
            : inset + (int)Math.Round((index + 1) * (innerWidth / (double)_items.Count));
        return new Rectangle(left, inset, Math.Max(1, right - left), innerHeight);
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

        var outerBounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        var outerRadius = UiTheme.Scale(this, 8);
        using (var trackPath = UiTheme.CreateRoundedRectanglePath(outerBounds, outerRadius))
        using (var trackBrush = new SolidBrush(UiTheme.Background))
        using (var trackBorder = new Pen(Focused && ShowFocusCues ? UiTheme.Accent : UiTheme.CardBorder, 1f))
        {
            g.FillPath(trackBrush, trackPath);
            g.DrawPath(trackBorder, trackPath);
        }

        var innerRadius = UiTheme.Scale(this, 6);
        var inset = UiTheme.Scale(this, 3);
        var innerWidth = Math.Max(1, ClientSize.Width - inset * 2);
        var innerHeight = Math.Max(1, ClientSize.Height - inset * 2);

        // 先绘制非选中项悬停底
        for (var i = 0; i < _items.Count; i++)
        {
            if (i == _selectedIndex || !Enabled || (i != _hoveredIndex && i != _pressedIndex))
            {
                continue;
            }

            var seg = GetSegmentBounds(i);
            var fillRect = new Rectangle(seg.X, seg.Y, Math.Max(1, seg.Width - 1), Math.Max(1, seg.Height - 1));
            using var hoverPath = UiTheme.CreateRoundedRectanglePath(fillRect, innerRadius);
            using var hoverBrush = new SolidBrush(i == _pressedIndex ? UiTheme.Pressed : UiTheme.Field);
            g.FillPath(hoverBrush, hoverPath);
        }

        // 平滑滑动的选中胶囊
        if (_selectedIndex >= 0 && _items.Count > 0)
        {
            var pos = _visualIndex >= 0 ? _visualIndex : _selectedIndex;
            var segW = innerWidth / (double)_items.Count;
            var pillLeft = inset + (int)Math.Round(pos * segW);
            var pillWidth = Math.Max(1, (int)Math.Round(segW) - 1);
            var pillRect = new Rectangle(pillLeft, inset, Math.Min(pillWidth, ClientSize.Width - inset - pillLeft - 1), Math.Max(1, innerHeight - 1));
            if (pillRect.Width > 1)
            {
                var isHovered = Enabled && _selectedIndex == _hoveredIndex;
                var isPressed = Enabled && _selectedIndex == _pressedIndex;
                var pillColor = !Enabled
                    ? UiTheme.SurfaceRaised
                    : isPressed
                        ? UiTheme.AccentPressed
                        : isHovered
                            ? UiTheme.AccentHover
                            : UiTheme.Accent;
                using var pillPath = UiTheme.CreateRoundedRectanglePath(pillRect, innerRadius);
                using var pillBrush = new SolidBrush(pillColor);
                g.FillPath(pillBrush, pillPath);
            }
        }

        // 绘制所有项文字
        for (var i = 0; i < _items.Count; i++)
        {
            var seg = GetSegmentBounds(i);
            var isSelected = i == _selectedIndex;
            var isHovered = Enabled && i == _hoveredIndex;
            var textColor = !Enabled
                ? UiTheme.Muted
                : isSelected
                    ? UiTheme.AccentOnFillText
                    : isHovered
                        ? UiTheme.Text
                        : UiTheme.Muted;
            var font = isSelected ? GetBoldFont() : Font;
            TextRenderer.DrawText(
                g,
                _items[i].Label,
                font,
                seg,
                textColor,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix);
        }
    }
}
