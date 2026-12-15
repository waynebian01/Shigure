using System.Drawing.Drawing2D;

namespace Core;

internal sealed record SettingsSearchEntry(
    string Title,
    string Category,
    string Keywords,
    Action Activate);

/// <summary>
/// Fluent 顶部搜索直达输入框：支持实时筛选页面与设置项，方向键/回车直达，Esc 关闭。
/// </summary>
internal sealed class UiSearchBox : Panel
{
    private readonly TextBox _input;
    private readonly List<SettingsSearchEntry> _entries = [];
    private readonly List<SettingsSearchEntry> _matches = [];
    private readonly ToolStripDropDown _popup;
    private readonly SearchResultPanel _resultPanel;
    private bool _hovered;
    private bool _clearHovered;
    private Rectangle _clearRect;

    public UiSearchBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        BackColor = UiTheme.Field;
        Font = UiTheme.CreateUiFont(9F);
        Cursor = Cursors.IBeam;

        _input = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = UiTheme.Field,
            ForeColor = UiTheme.Text,
            Font = Font,
            TabStop = false,
            Visible = false,
            PlaceholderText = "搜索设置或页面…  (Ctrl+K)"
        };
        _input.TextChanged += OnInputTextChanged;
        _input.KeyDown += OnInputKeyDown;
        _input.GotFocus += OnInputFocusChanged;
        _input.LostFocus += OnInputFocusChanged;
        _input.MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        _input.MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        Controls.Add(_input);
        Height = 32;

        _resultPanel = new SearchResultPanel(_matches);
        _resultPanel.EntryActivated += ActivateEntry;
        var host = new ToolStripControlHost(_resultPanel)
        {
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            AutoSize = false
        };
        _popup = new ToolStripDropDown
        {
            AutoClose = true,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            BackColor = UiTheme.SurfaceRaised,
            DropShadowEnabled = true
        };
        _popup.Items.Add(host);
    }

    public bool IsPopupOpen => _popup.Visible;

    public void SetEntries(IEnumerable<SettingsSearchEntry> entries)
    {
        _entries.Clear();
        _entries.AddRange(entries);
    }

    public void FocusSearch()
    {
        if (!_input.Visible)
        {
            _input.Visible = true;
            LayoutInput();
        }

        _input.Focus();
        _input.SelectAll();
        RefreshMatches(openPopup: true);
    }

    public void ClosePopup()
    {
        if (_popup.Visible)
        {
            _popup.Close();
        }
    }

    public void ClearAndClose()
    {
        _input.Clear();
        ClosePopup();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInput();
    }

    private void LayoutInput()
    {
        if (_input is null)
        {
            return;
        }

        var left = UiTheme.Scale(this, 32);
        var clearWidth = UiTheme.Scale(this, 26);
        var inputHeight = _input.PreferredHeight;
        var top = Math.Max(0, (ClientSize.Height - inputHeight) / 2);
        _input.SetBounds(left, top, Math.Max(20, ClientSize.Width - left - clearWidth), inputHeight);
        _clearRect = new Rectangle(ClientSize.Width - clearWidth, 0, clearWidth, ClientSize.Height);
    }

    private void OnInputFocusChanged(object? sender, EventArgs e)
    {
        var fill = _input.Focused ? UiTheme.SurfaceRaised : UiTheme.Field;
        BackColor = fill;
        _input.BackColor = fill;
        if (!_input.Focused && string.IsNullOrEmpty(_input.Text))
        {
            _input.Visible = false;
        }

        Invalidate();
    }

    private void OnInputTextChanged(object? sender, EventArgs e)
    {
        Invalidate();
        RefreshMatches(openPopup: _input.Focused);
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            if (_popup.Visible)
            {
                ClosePopup();
            }
            else if (!string.IsNullOrEmpty(_input.Text))
            {
                _input.Clear();
            }
            else
            {
                Parent?.Focus();
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.Down)
        {
            if (!_popup.Visible)
            {
                RefreshMatches(openPopup: true);
            }
            else
            {
                _resultPanel.MoveSelection(1);
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.Up && _popup.Visible)
        {
            _resultPanel.MoveSelection(-1);
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.Enter)
        {
            if (!_popup.Visible)
            {
                RefreshMatches(openPopup: true);
            }

            if (_resultPanel.SelectedEntry is { } entry)
            {
                ActivateEntry(entry);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }
    }

    private void RefreshMatches(bool openPopup)
    {
        var query = _input.Text.Trim();
        _matches.Clear();
        if (string.IsNullOrEmpty(query))
        {
            _matches.AddRange(_entries.Take(10));
        }
        else
        {
            var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var entry in _entries)
            {
                if (terms.All(term =>
                        entry.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || entry.Category.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || entry.Keywords.Contains(term, StringComparison.OrdinalIgnoreCase)))
                {
                    _matches.Add(entry);
                }
            }
        }

        if (!openPopup || !IsHandleCreated)
        {
            return;
        }

        var rowHeight = UiTheme.Scale(this, 36);
        var visibleCount = Math.Clamp(_matches.Count, 1, 9);
        var popupWidth = Math.Max(Width, UiTheme.Scale(this, 300));
        var popupHeight = visibleCount * rowHeight + UiTheme.Scale(this, 8);
        _resultPanel.ResetSelection();
        _resultPanel.Size = new Size(popupWidth, popupHeight);
        if (_popup.Items[0] is ToolStripControlHost host)
        {
            host.Size = _resultPanel.Size;
        }

        _popup.Size = _resultPanel.Size;
        if (!_popup.Visible)
        {
            _popup.Show(this, new Point(0, Height + UiTheme.Scale(this, 4)), ToolStripDropDownDirection.BelowRight);
            // 保持输入焦点在搜索框，便于持续打字与上下选择。
            _input.Focus();
        }
        else
        {
            _resultPanel.Invalidate();
        }
    }

    private void ActivateEntry(SettingsSearchEntry entry)
    {
        ClosePopup();
        _input.Clear();
        entry.Activate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var overClear = !string.IsNullOrEmpty(_input.Text) && _clearRect.Contains(e.Location);
        if (overClear != _clearHovered)
        {
            _clearHovered = overClear;
            Cursor = overClear ? Cursors.Hand : Cursors.IBeam;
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
        _clearHovered = false;
        Cursor = Cursors.IBeam;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (!string.IsNullOrEmpty(_input.Text) && _clearRect.Contains(e.Location))
        {
            _input.Clear();
            _input.Focus();
            return;
        }

        if (!_input.Visible)
        {
            _input.Visible = true;
            LayoutInput();
        }

        _input.Focus();
        RefreshMatches(openPopup: true);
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

        var bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        var radius = UiTheme.Scale(this, 7);
        var fill = _input.Focused ? UiTheme.SurfaceRaised : _hovered ? Color.FromArgb(52, 54, 60) : UiTheme.Field;
        var border = _input.Focused ? UiTheme.Accent : _hovered ? UiTheme.CardTopHighlight : UiTheme.CardBorder;
        using (var path = UiTheme.CreateRoundedRectanglePath(bounds, radius))
        using (var fillBrush = new SolidBrush(fill))
        using (var borderPen = new Pen(border, 1f))
        {
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);
        }

        // 左侧放大镜矢量图标
        var iconSize = UiTheme.Scale(this, 12);
        var iconLeft = UiTheme.Scale(this, 11);
        var iconTop = (ClientSize.Height - iconSize) / 2 - 1;
        var circle = (int)Math.Round(iconSize * 0.72f);
        using (var iconPen = new Pen(_input.Focused ? UiTheme.Accent : UiTheme.Muted, 1.4f))
        {
            g.DrawEllipse(iconPen, iconLeft, iconTop, circle, circle);
            g.DrawLine(iconPen, iconLeft + circle - 1, iconTop + circle - 1, iconLeft + iconSize, iconTop + iconSize);
        }

        // 未聚焦且为空时绘制占位提示，确保在所有 DPI 与自绘场景下都清晰可见。
        if (!_input.Focused && string.IsNullOrEmpty(_input.Text))
        {
            var hintRect = new Rectangle(
                _input.Left,
                0,
                Math.Max(0, _clearRect.Left - _input.Left),
                ClientSize.Height);
            TextRenderer.DrawText(
                g,
                "搜索设置或页面…  Ctrl+K",
                Font,
                hintRect,
                UiTheme.Muted,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPrefix);
        }

        // 有文本时右侧显示清除按钮
        if (!string.IsNullOrEmpty(_input.Text))
        {
            var xSize = UiTheme.Scale(this, 8);
            var cx = _clearRect.Left + (_clearRect.Width - xSize) / 2;
            var cy = (ClientSize.Height - xSize) / 2;
            using var closePen = new Pen(_clearHovered ? UiTheme.Text : UiTheme.Muted, 1.35f);
            g.DrawLine(closePen, cx, cy, cx + xSize, cy + xSize);
            g.DrawLine(closePen, cx + xSize, cy, cx, cy + xSize);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _popup.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed class SearchResultPanel : Control
    {
        private readonly List<SettingsSearchEntry> _matches;
        private int _selectedIndex;

        public event Action<SettingsSearchEntry>? EntryActivated;

        public SearchResultPanel(List<SettingsSearchEntry> matches)
        {
            _matches = matches;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            BackColor = UiTheme.SurfaceRaised;
            Font = UiTheme.CreateUiFont(9F);
            Cursor = Cursors.Hand;
        }

        public SettingsSearchEntry? SelectedEntry
            => _selectedIndex >= 0 && _selectedIndex < _matches.Count ? _matches[_selectedIndex] : null;

        public void ResetSelection()
        {
            _selectedIndex = _matches.Count > 0 ? 0 : -1;
            Invalidate();
        }

        public void MoveSelection(int delta)
        {
            if (_matches.Count == 0)
            {
                return;
            }

            _selectedIndex = (_selectedIndex + delta + _matches.Count) % _matches.Count;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var index = HitTest(e.Y);
            if (index != _selectedIndex && index >= 0)
            {
                _selectedIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var index = HitTest(e.Y);
            if (index >= 0 && index < _matches.Count)
            {
                EntryActivated?.Invoke(_matches[index]);
            }
        }

        private int HitTest(int y)
        {
            if (_matches.Count == 0)
            {
                return -1;
            }

            var pad = UiTheme.Scale(this, 4);
            var rowHeight = UiTheme.Scale(this, 36);
            var index = (y - pad) / rowHeight;
            return index >= 0 && index < Math.Min(_matches.Count, 9) ? index : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(UiTheme.SurfaceRaised);

            var outer = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var border = new Pen(UiTheme.CardBorder, 1f))
            {
                g.DrawRectangle(border, outer);
            }

            if (_matches.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    "未找到匹配的设置或页面",
                    Font,
                    ClientRectangle,
                    UiTheme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }

            var pad = UiTheme.Scale(this, 4);
            var rowHeight = UiTheme.Scale(this, 36);
            var visible = Math.Min(_matches.Count, 9);
            var radius = UiTheme.Scale(this, 6);
            for (var i = 0; i < visible; i++)
            {
                var rowRect = new Rectangle(pad, pad + i * rowHeight, Math.Max(1, Width - pad * 2), rowHeight - 2);
                var selected = i == _selectedIndex;
                if (selected)
                {
                    using var path = UiTheme.CreateRoundedRectanglePath(rowRect, radius);
                    using var bg = new SolidBrush(UiTheme.Hover);
                    g.FillPath(bg, path);

                    var barH = UiTheme.Scale(this, 16);
                    var barRect = new Rectangle(rowRect.Left + 2, rowRect.Top + (rowRect.Height - barH) / 2, UiTheme.Scale(this, 3), barH);
                    using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, 2);
                    using var barBrush = new SolidBrush(UiTheme.Accent);
                    g.FillPath(barBrush, barPath);
                }

                var entry = _matches[i];
                var catWidth = UiTheme.Scale(this, 88);
                var titleRect = new Rectangle(rowRect.Left + UiTheme.Scale(this, 12), rowRect.Top, Math.Max(0, rowRect.Width - catWidth - UiTheme.Scale(this, 18)), rowRect.Height);
                var catRect = new Rectangle(rowRect.Right - catWidth - UiTheme.Scale(this, 8), rowRect.Top, catWidth, rowRect.Height);
                TextRenderer.DrawText(
                    g,
                    entry.Title,
                    Font,
                    titleRect,
                    selected ? UiTheme.Text : Color.FromArgb(228, 230, 235),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(
                    g,
                    entry.Category,
                    Font,
                    catRect,
                    UiTheme.Muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
