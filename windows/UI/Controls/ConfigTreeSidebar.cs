using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// 配置页左侧树状导航栏：按层次展示状态、光环、冷却、天赋、替换技、时间轴、队伍、姓名板及职业共用列表，
/// 支持展开/折叠、实时条目计数徽章与键盘导航。
/// </summary>
internal sealed class ConfigTreeSidebar : Panel
{
    private const int RowHeight = 26;
    private const int CaretSize = 10;
    private const int ChildIndent = 20;

    private readonly ToolTip _toolTip = new();
    private Font? _boldFont;
    private readonly ListBox _list = new UiThemedListBox();
    private readonly List<ConfigTreeNode> _roots = new();
    private readonly List<VisibleRow> _rows = new();
    private readonly Dictionary<string, string> _lastChildByParent = new(StringComparer.Ordinal);
    private string? _selectedKey;
    private int _hoveredIndex = -1;
    private bool _suppressSelection;

    public ConfigTreeSidebar()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.SurfaceRaised;
        Margin = Padding.Empty;
        Padding = Padding.Empty;

        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = UiTheme.SurfaceRaised;
        _list.ForeColor = UiTheme.Text;
        _list.IntegralHeight = false;
        _list.DrawMode = DrawMode.OwnerDrawFixed;
        _list.ItemHeight = RowHeight;
        _list.Dock = DockStyle.None;
        _list.HandleCreated += (_, _) =>
        {
            _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 6));
            RebuildVisibleRows(preserveScroll: true);
        };
        _list.DrawItem += DrawRow;
        _list.MouseMove += OnListMouseMove;
        _list.MouseLeave += (_, _) =>
        {
            if (_hoveredIndex >= 0)
            {
                var previous = _hoveredIndex;
                _hoveredIndex = -1;
                InvalidateRow(previous);
            }
            _list.Cursor = Cursors.Default;
        };
        _list.MouseClick += OnListMouseClick;
        _list.KeyDown += OnListKeyDown;

        Controls.Add(_list);
        LayoutChildren();
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? SelectedKey => _selectedKey;

    public event EventHandler? SelectionChanged;

    public void SetNodes(IReadOnlyList<ConfigTreeNode> roots)
    {
        _roots.Clear();
        _roots.AddRange(roots);
        var firstExpanded = _roots.FirstOrDefault(r => r.Children.Count > 0 && r.IsExpanded);
        ExpandOnly(firstExpanded);
        RebuildVisibleRows(preserveScroll: false);
    }

    public void SetSectionHeaderTitle(string key, string title)
    {
        var node = _roots.FirstOrDefault(n => string.Equals(n.Key, key, StringComparison.Ordinal));
        if (node is null || string.Equals(node.Title, title, StringComparison.Ordinal))
        {
            return;
        }

        node.Title = title;
        _list.Invalidate();
    }

    public void SelectKey(string key, bool raiseEvent = false)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        var parent = FindParentOf(key);
        if (parent is not null)
        {
            ExpandOnly(parent);
            _lastChildByParent[parent.Key] = key;
        }

        var changed = !string.Equals(_selectedKey, key, StringComparison.Ordinal);
        _selectedKey = key;
        RebuildVisibleRows(preserveScroll: true);
        EnsureSelectedVisible();

        if (raiseEvent && changed && !_suppressSelection)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void UpdateBadges(IReadOnlyDictionary<string, (string? Text, bool Accent)> badges)
    {
        var changed = false;
        foreach (var root in _roots)
        {
            changed |= ApplyBadge(root, badges);
            foreach (var child in root.Children)
            {
                changed |= ApplyBadge(child, badges);
            }
        }

        if (changed)
        {
            _list.Invalidate();
        }
    }

    private static bool ApplyBadge(ConfigTreeNode node, IReadOnlyDictionary<string, (string? Text, bool Accent)> badges)
    {
        badges.TryGetValue(node.Key, out var value);
        if (string.Equals(node.BadgeText, value.Text, StringComparison.Ordinal)
            && node.BadgeAccent == value.Accent)
        {
            return false;
        }

        node.BadgeText = value.Text;
        node.BadgeAccent = value.Accent;
        return true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 6));
        LayoutChildren();
        RebuildVisibleRows(preserveScroll: true);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 6));
        LayoutChildren();
        RebuildVisibleRows(preserveScroll: true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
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

    private void LayoutChildren()
    {
        var listTop = UiTheme.Scale(this, 4);
        _list.SetBounds(0, listTop, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height - listTop));
        if (_list.IsHandleCreated && _list.SelectedIndex >= 0 && _list.SelectedIndex <= 2 && _list.TopIndex != 0)
        {
            _list.TopIndex = 0;
        }
    }

    private void ExpandOnly(ConfigTreeNode? target)
    {
        foreach (var root in _roots)
        {
            if (root.Children.Count > 0)
            {
                root.IsExpanded = ReferenceEquals(root, target);
            }
        }
    }

    private ConfigTreeNode? FindParentOf(string childKey)
    {
        foreach (var root in _roots)
        {
            if (root.Children.Any(child => string.Equals(child.Key, childKey, StringComparison.Ordinal)))
            {
                return root;
            }
        }

        return null;
    }

    private bool HasSelectedChild(ConfigTreeNode parent)
        => !string.IsNullOrEmpty(_selectedKey)
            && parent.Children.Any(child => string.Equals(child.Key, _selectedKey, StringComparison.Ordinal));

    private void RebuildVisibleRows(bool preserveScroll)
    {
        var previousTop = preserveScroll && _list.IsHandleCreated ? _list.TopIndex : 0;
        _rows.Clear();
        for (var i = 0; i < _roots.Count; i++)
        {
            var root = _roots[i];
            _rows.Add(new VisibleRow(root, Parent: null, Depth: 0, IsFirstHeader: i == 0));
            if (root.Children.Count > 0 && root.IsExpanded)
            {
                for (var c = 0; c < root.Children.Count; c++)
                {
                    _rows.Add(new VisibleRow(
                        root.Children[c],
                        Parent: root,
                        Depth: 1,
                        IsFirstHeader: false,
                        IsLastChild: c == root.Children.Count - 1));
                }
            }
        }

        _suppressSelection = true;
        try
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var row in _rows)
            {
                _list.Items.Add(row);
            }

            SyncListSelection();
            if (_rows.Count > 0)
            {
                var targetTop = preserveScroll ? Math.Clamp(previousTop, 0, Math.Max(0, _rows.Count - 1)) : 0;
                if (_list.SelectedIndex >= 0 && _list.SelectedIndex <= 2)
                {
                    targetTop = 0;
                }
                _list.TopIndex = targetTop;
            }
            _list.EndUpdate();
        }
        finally
        {
            _suppressSelection = false;
        }

        _list.Invalidate();
    }

    private void SyncListSelection()
    {
        var index = _rows.FindIndex(r =>
            !r.Node.IsSectionHeader
            && string.Equals(r.Node.Key, _selectedKey, StringComparison.Ordinal));
        if (_list.SelectedIndex != index)
        {
            _list.SelectedIndex = index;
        }
        if (_list.IsHandleCreated && index >= 0 && index <= 2 && _list.TopIndex != 0)
        {
            _list.TopIndex = 0;
        }
    }

    private void EnsureSelectedVisible()
    {
        if (!_list.IsHandleCreated || _rows.Count == 0 || _list.ClientSize.Height < _list.ItemHeight * 2)
        {
            return;
        }

        var index = _rows.FindIndex(r =>
            !r.Node.IsSectionHeader
            && string.Equals(r.Node.Key, _selectedKey, StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        if (index <= 2)
        {
            _list.TopIndex = 0;
            return;
        }

        var visibleCount = Math.Max(1, _list.ClientSize.Height / Math.Max(1, _list.ItemHeight));
        if (index < _list.TopIndex)
        {
            _list.TopIndex = Math.Max(0, index - 1);
        }
        else if (index >= _list.TopIndex + visibleCount)
        {
            _list.TopIndex = Math.Max(0, index - visibleCount + 1);
        }
    }

    private void OnListMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var index = _list.IndexFromPoint(e.Location);
        if (index < 0 || index >= _rows.Count)
        {
            return;
        }

        var row = _rows[index];
        var node = row.Node;
        if (node.IsSectionHeader)
        {
            SyncListSelection();
            return;
        }

        if (node.Children.Count > 0)
        {
            var caretHitRight = UiTheme.Scale(this, 26);
            var clickedCaret = e.X <= caretHitRight;
            if (clickedCaret || HasSelectedChild(node))
            {
                if (node.IsExpanded)
                {
                    node.IsExpanded = false;
                }
                else
                {
                    ExpandOnly(node);
                }

                RebuildVisibleRows(preserveScroll: true);
                EnsureNodeVisible(node);
                return;
            }

            ExpandOnly(node);
            var targetKey = _lastChildByParent.TryGetValue(node.Key, out var remembered)
                && node.Children.Any(c => string.Equals(c.Key, remembered, StringComparison.Ordinal))
                ? remembered
                : node.Children[0].Key;
            SelectKey(targetKey, raiseEvent: true);
            return;
        }

        if (row.Parent is not null)
        {
            _lastChildByParent[row.Parent.Key] = node.Key;
        }

        SelectKey(node.Key, raiseEvent: true);
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        var currentIndex = _rows.FindIndex(r => string.Equals(r.Node.Key, _selectedKey, StringComparison.Ordinal));
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            e.Handled = true;
            var step = e.KeyCode == Keys.Down ? 1 : -1;
            var next = currentIndex;
            while (true)
            {
                next += step;
                if (next < 0 || next >= _rows.Count)
                {
                    return;
                }

                var candidate = _rows[next].Node;
                if (candidate.IsSectionHeader)
                {
                    continue;
                }

                if (candidate.Children.Count > 0)
                {
                    if (!candidate.IsExpanded)
                    {
                        ExpandOnly(candidate);
                        var targetChild = step > 0 ? candidate.Children[0] : candidate.Children[^1];
                        SelectKey(targetChild.Key, raiseEvent: true);
                        return;
                    }
                    continue;
                }

                SelectKey(candidate.Key, raiseEvent: true);
                return;
            }
        }

        if (e.KeyCode == Keys.Left && currentIndex >= 0)
        {
            e.Handled = true;
            var row = _rows[currentIndex];
            if (row.Parent is not null)
            {
                row.Parent.IsExpanded = false;
                RebuildVisibleRows(preserveScroll: true);
            }
        }
        else if (e.KeyCode == Keys.Right && currentIndex >= 0)
        {
            e.Handled = true;
            var row = _rows[currentIndex];
            if (row.Node.Children.Count > 0 && !row.Node.IsExpanded)
            {
                ExpandOnly(row.Node);
                RebuildVisibleRows(preserveScroll: true);
                EnsureNodeVisible(row.Node);
            }
        }
    }

    private void EnsureNodeVisible(ConfigTreeNode node)
    {
        if (!_list.IsHandleCreated || _rows.Count == 0 || _list.ClientSize.Height < _list.ItemHeight * 2)
        {
            return;
        }

        var index = _rows.FindIndex(r => ReferenceEquals(r.Node, node));
        if (index < 0)
        {
            return;
        }

        if (index <= 2)
        {
            _list.TopIndex = 0;
            return;
        }

        var visibleCount = Math.Max(1, _list.ClientSize.Height / Math.Max(1, _list.ItemHeight));
        if (index < _list.TopIndex || index >= _list.TopIndex + visibleCount)
        {
            _list.TopIndex = Math.Max(0, index - 1);
        }
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        var index = _list.IndexFromPoint(e.Location);
        if (index >= 0 && index < _rows.Count)
        {
            var row = _rows[index];
            _list.Cursor = row.Node.IsSectionHeader ? Cursors.Default : Cursors.Hand;
            if (index != _hoveredIndex)
            {
                var previous = _hoveredIndex;
                _hoveredIndex = index;
                InvalidateRow(previous);
                InvalidateRow(_hoveredIndex);
                _toolTip.SetToolTip(_list, row.Node.IsSectionHeader ? string.Empty : row.Node.Tooltip ?? row.Node.Title);
            }
        }
        else if (_hoveredIndex >= 0)
        {
            var previous = _hoveredIndex;
            _hoveredIndex = -1;
            InvalidateRow(previous);
            _list.Cursor = Cursors.Default;
            _toolTip.SetToolTip(_list, string.Empty);
        }
    }

    private void InvalidateRow(int index)
    {
        if (index < 0 || index >= _list.Items.Count)
        {
            return;
        }

        _list.Invalidate(_list.GetItemRectangle(index));
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _rows.Count)
        {
            return;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        using (var baseBrush = new SolidBrush(UiTheme.SurfaceRaised))
        {
            g.FillRectangle(baseBrush, e.Bounds);
        }

        var row = _rows[e.Index];
        var node = row.Node;
        var pad = UiTheme.Scale(this, 8);

        if (node.IsSectionHeader)
        {
            if (!row.IsFirstHeader)
            {
                var lineY = e.Bounds.Top + UiTheme.Scale(this, 6);
                using var dividerPen = new Pen(UiTheme.Divider, 1f);
                g.DrawLine(dividerPen, e.Bounds.Left + pad, lineY, e.Bounds.Right - pad, lineY);
            }

            using var headerFont = UiTheme.CreateUiFont(8F, FontStyle.Bold);
            var headerBounds = new Rectangle(
                e.Bounds.Left + pad,
                e.Bounds.Top + (row.IsFirstHeader ? UiTheme.Scale(this, 4) : UiTheme.Scale(this, 10)),
                Math.Max(0, e.Bounds.Width - pad * 2),
                Math.Max(1, e.Bounds.Height - (row.IsFirstHeader ? UiTheme.Scale(this, 4) : UiTheme.Scale(this, 10))));
            TextRenderer.DrawText(
                g,
                node.Title,
                headerFont,
                headerBounds,
                Color.FromArgb(132, 136, 146),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }

        var isExactSelected = string.Equals(node.Key, _selectedKey, StringComparison.Ordinal);
        var isCollapsedActiveParent = node.Children.Count > 0 && !node.IsExpanded && HasSelectedChild(node);
        var isActiveGroupParent = node.Children.Count > 0 && HasSelectedChild(node);
        var highlighted = isExactSelected || isCollapsedActiveParent;
        var hovered = e.Index == _hoveredIndex;

        var pillBounds = new Rectangle(
            e.Bounds.Left + UiTheme.Scale(this, 3),
            e.Bounds.Top + UiTheme.Scale(this, 2),
            Math.Max(1, e.Bounds.Width - UiTheme.Scale(this, 6) - 1),
            Math.Max(1, e.Bounds.Height - UiTheme.Scale(this, 4) - 1));
        if (highlighted || hovered)
        {
            var fill = highlighted ? Color.FromArgb(46, 50, 58) : Color.FromArgb(37, 40, 46);
            using var pillPath = UiTheme.CreateRoundedRectanglePath(pillBounds, UiTheme.Scale(this, 6));
            using var pillBrush = new SolidBrush(fill);
            g.FillPath(pillBrush, pillPath);
        }

        if (highlighted)
        {
            var barW = UiTheme.Scale(this, 3);
            var barH = Math.Min(pillBounds.Height - UiTheme.Scale(this, 8), UiTheme.Scale(this, 15));
            var barRect = new Rectangle(
                pillBounds.Left + UiTheme.Scale(this, 2),
                pillBounds.Top + (pillBounds.Height - barH) / 2,
                barW,
                Math.Max(8, barH));
            using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2));
            using var accent = new SolidBrush(UiTheme.Accent);
            g.FillPath(accent, barPath);
        }

        var caret = UiTheme.Scale(this, CaretSize);
        var x = e.Bounds.Left + pad;

        if (row.Depth > 0)
        {
            // 细微树形竖线引导，强化父子层级视觉关系。
            var guideX = e.Bounds.Left + pad + caret / 2;
            var guideBottom = row.IsLastChild ? e.Bounds.Top + e.Bounds.Height / 2 : e.Bounds.Bottom;
            using var guidePen = new Pen(UiTheme.Divider, 1f);
            g.DrawLine(guidePen, guideX, e.Bounds.Top, guideX, guideBottom);
            g.DrawLine(guidePen, guideX, e.Bounds.Top + e.Bounds.Height / 2, guideX + UiTheme.Scale(this, 7), e.Bounds.Top + e.Bounds.Height / 2);
            x += UiTheme.Scale(this, ChildIndent);
        }
        else
        {
            if (node.Children.Count > 0)
            {
                var caretBounds = new Rectangle(
                    x,
                    e.Bounds.Top + (e.Bounds.Height - caret) / 2,
                    caret,
                    caret);
                UiIconCatalog.Draw(
                    g,
                    node.IsExpanded ? "caret-down" : "caret-right",
                    caretBounds,
                    isActiveGroupParent || hovered ? UiTheme.Accent : UiTheme.Muted);
            }
            x += caret + UiTheme.Scale(this, 6);
        }

        var rightLimit = e.Bounds.Right - pad;
        if (!string.IsNullOrEmpty(node.BadgeText))
        {
            using var badgeFont = UiTheme.CreateMonoFont(7.8F, FontStyle.Bold);
            var textSize = TextRenderer.MeasureText(
                g,
                node.BadgeText,
                badgeFont,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            var badgePadX = UiTheme.Scale(this, 5);
            var badgeW = Math.Max(UiTheme.Scale(this, 18), textSize.Width + badgePadX * 2);
            var badgeH = Math.Min(pillBounds.Height - UiTheme.Scale(this, 6), Math.Max(UiTheme.Scale(this, 18), textSize.Height + UiTheme.Scale(this, 4)));
            var badgeRect = new Rectangle(
                rightLimit - badgeW,
                e.Bounds.Top + (e.Bounds.Height - badgeH) / 2,
                badgeW,
                badgeH);

            var badgeBg = node.BadgeAccent
                ? UiTheme.AccentSoft
                : highlighted ? Color.FromArgb(58, 62, 72) : UiTheme.Field;
            var badgeFg = node.BadgeAccent
                ? UiTheme.Accent
                : highlighted ? UiTheme.Text : UiTheme.Muted;
            using var badgePath = UiTheme.CreateRoundedRectanglePath(badgeRect, badgeH / 2);
            using var badgeBrush = new SolidBrush(badgeBg);
            g.FillPath(badgeBrush, badgePath);
            TextRenderer.DrawText(
                g,
                node.BadgeText,
                badgeFont,
                badgeRect,
                badgeFg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            rightLimit = badgeRect.Left - UiTheme.Scale(this, 4);
        }

        var textBounds = new Rectangle(
            x,
            e.Bounds.Top,
            Math.Max(0, rightLimit - x),
            e.Bounds.Height);
        var boldText = highlighted || isActiveGroupParent;
        var rowFont = boldText ? (_boldFont ??= new Font(Font, FontStyle.Bold)) : Font;
        var textColor = highlighted
            ? UiTheme.Text
            : isActiveGroupParent
                ? Color.FromArgb(230, 234, 240)
                : hovered
                    ? Color.FromArgb(232, 234, 240)
                    : !string.IsNullOrEmpty(node.BadgeText)
                        ? Color.FromArgb(212, 216, 224)
                        : UiTheme.Muted;
        TextRenderer.DrawText(
            g,
            node.Title,
            rowFont,
            textBounds,
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private sealed record VisibleRow(
        ConfigTreeNode Node,
        ConfigTreeNode? Parent,
        int Depth,
        bool IsFirstHeader,
        bool IsLastChild = false);
}

internal sealed class ConfigTreeNode
{
    public ConfigTreeNode(
        string key,
        string title,
        bool isSectionHeader = false,
        bool isExpanded = false,
        string? tooltip = null)
    {
        Key = key;
        Title = title;
        IsSectionHeader = isSectionHeader;
        IsExpanded = isExpanded;
        Tooltip = tooltip;
    }

    public string Key { get; }
    public string Title { get; set; }
    public bool IsSectionHeader { get; }
    public string? Tooltip { get; }
    public bool IsExpanded { get; set; }
    public string? BadgeText { get; set; }
    public bool BadgeAccent { get; set; }
    public List<ConfigTreeNode> Children { get; } = new();
}
