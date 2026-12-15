using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// 配置页左侧固定宽度的职业/专精树；职业行点击展开专精子行。
/// </summary>
internal sealed class ClassSpecTreeSidebar : Panel
{
    private const int RowHeight = 36;
    private const int IconSize = 22;
    private const int CaretSize = 12;
    private const int SpecIndent = 22;

    private readonly ToolTip _toolTip = new();
    private readonly ListBox _list = new UiThemedListBox();
    private readonly List<ClassNode> _classes = new();
    private readonly List<VisibleRow> _rows = new();
    private int? _expandedClassId;
    private bool _suppressSelection;
    private int? _selectedClassId;
    private int? _selectedSpecId;

    public ClassSpecTreeSidebar()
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
            _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 10));
            RebuildVisibleRows();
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
        };
        _list.MouseClick += OnListMouseClick;
        _list.SelectedIndexChanged += OnListSelectedIndexChanged;

        Controls.Add(_list);
        LayoutChildren();
    }

    private int _hoveredIndex = -1;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int? SelectedClassId => _selectedClassId;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int? SelectedSpecId => _selectedSpecId;

    public event EventHandler? SelectionChanged;

    // 永久服每个职业只有一组职业技能，直接在职业行显示选中状态。
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool DirectClassSelection { get; set; }

    public void SetClasses(IReadOnlyList<(int ClassId, string Name)> classes)
    {
        _suppressSelection = true;
        try
        {
            var previousExpandedClassId = _expandedClassId;
            var previousClassId = _selectedClassId;
            var previousSpecId = _selectedSpecId;

            _classes.Clear();
            foreach (var entry in classes)
            {
                _classes.Add(new ClassNode(entry.ClassId, entry.Name, []));
            }

            _expandedClassId = previousExpandedClassId is { } expandedClassId
                && _classes.Any(node => node.ClassId == expandedClassId)
                ? expandedClassId
                : null;

            _selectedClassId = null;
            _selectedSpecId = null;
            RebuildVisibleRows();

            if (previousClassId is { } classId
                && _classes.Any(node => node.ClassId == classId))
            {
                _selectedClassId = classId;
                if (previousSpecId is { } specId)
                {
                    var node = _classes.First(item => item.ClassId == classId);
                    if (node.Specs.Any(spec => spec.SpecId == specId))
                    {
                        _selectedSpecId = specId;
                    }
                }

                SyncListSelection();
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    public void SetSpecs(int classId, IReadOnlyList<(int SpecId, string Name)> specs)
    {
        var index = _classes.FindIndex(node => node.ClassId == classId);
        if (index < 0)
        {
            return;
        }

        var existing = _classes[index];
        _classes[index] = existing with
        {
            Specs = specs.Select(spec => new SpecNode(spec.SpecId, spec.Name)).ToList()
        };
        _expandedClassId = classId;
        RebuildVisibleRows();
        SyncListSelection();
    }

    public void ClearSpecs()
    {
        for (var i = 0; i < _classes.Count; i++)
        {
            _classes[i] = _classes[i] with { Specs = [] };
        }

        RebuildVisibleRows();
    }

    public void SelectClass(int classId, bool expand = true, bool raiseEvent = false)
    {
        if (_classes.All(node => node.ClassId != classId))
        {
            return;
        }

        if (expand)
        {
            _expandedClassId = classId;
        }

        var changed = _selectedClassId != classId || _selectedSpecId is not null;
        _selectedClassId = classId;
        _selectedSpecId = null;
        RebuildVisibleRows();
        SyncListSelection();
        if (raiseEvent && changed && !_suppressSelection)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SelectSpec(int classId, int specId, bool raiseEvent = false)
    {
        var node = _classes.FirstOrDefault(item => item.ClassId == classId);
        if (node is null || node.Specs.All(spec => spec.SpecId != specId))
        {
            return;
        }

        _expandedClassId = classId;
        var changed = _selectedClassId != classId || _selectedSpecId != specId;
        _selectedClassId = classId;
        _selectedSpecId = specId;
        RebuildVisibleRows();
        SyncListSelection();
        if (raiseEvent && changed && !_suppressSelection)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ClearSelection()
    {
        _selectedClassId = null;
        _selectedSpecId = null;
        SyncListSelection();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 10));
        LayoutChildren();
        RebuildVisibleRows();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _list.ItemHeight = Math.Max(UiTheme.Scale(this, RowHeight), Font.Height + UiTheme.Scale(this, 10));
        LayoutChildren();
        RebuildVisibleRows();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }

    private void LayoutChildren()
    {
        var listTop = UiTheme.Scale(this, 6);
        _list.SetBounds(0, listTop, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height - listTop));
    }

    private void RebuildVisibleRows()
    {
        _rows.Clear();
        foreach (var node in _classes)
        {
            var expanded = _expandedClassId == node.ClassId;
            _rows.Add(VisibleRow.Class(node.ClassId, node.Name, expanded));
            if (!expanded || DirectClassSelection)
            {
                continue;
            }

            foreach (var spec in node.Specs)
            {
                _rows.Add(VisibleRow.Spec(node.ClassId, spec.SpecId, spec.Name));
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

            _list.EndUpdate();
            SyncListSelection();
        }
        finally
        {
            _suppressSelection = false;
        }

        _list.Invalidate();
    }

    private void SyncListSelection()
    {
        var index = -1;
        if (!DirectClassSelection && _selectedSpecId is { } specId && _selectedClassId is { } classId)
        {
            index = _rows.FindIndex(row => row.IsSpec && row.ClassId == classId && row.SpecId == specId);
        }
        else if (_selectedClassId is { } onlyClassId)
        {
            index = _rows.FindIndex(row => !row.IsSpec && row.ClassId == onlyClassId);
        }

        if (_list.SelectedIndex != index)
        {
            _list.SelectedIndex = index;
        }
    }

    private void OnListSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressSelection || _list.SelectedIndex < 0 || _list.SelectedIndex >= _rows.Count)
        {
            return;
        }

        // 选择由 MouseClick 驱动，避免键盘焦点误触切换。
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
        if (!row.IsSpec)
        {
            if (DirectClassSelection)
            {
                if (_selectedClassId != row.ClassId)
                {
                    ApplySelection(row.ClassId, null, raiseEvent: true);
                }
                else
                {
                    SyncListSelection();
                }
                return;
            }

            var wasExpanded = _expandedClassId == row.ClassId;
            if (wasExpanded)
            {
                _expandedClassId = null;
                RebuildVisibleRows();
                // 折叠不改变当前选中专精，避免右侧编辑区闪烁重载。
                SyncListSelection();
                return;
            }

            _expandedClassId = row.ClassId;
            RebuildVisibleRows();
            var node = _classes.First(item => item.ClassId == row.ClassId);
            if (node.Specs.Count > 0)
            {
                var preferSpec = _selectedClassId == row.ClassId && _selectedSpecId is { } currentSpec
                    && node.Specs.Any(spec => spec.SpecId == currentSpec)
                    ? currentSpec
                    : node.Specs[0].SpecId;
                ApplySelection(row.ClassId, preferSpec, raiseEvent: true);
            }
            else
            {
                ApplySelection(row.ClassId, null, raiseEvent: true);
            }

            return;
        }

        ApplySelection(row.ClassId, row.SpecId, raiseEvent: true);
    }

    private void ApplySelection(int classId, int? specId, bool raiseEvent)
    {
        var changed = _selectedClassId != classId || _selectedSpecId != specId;
        _selectedClassId = classId;
        _selectedSpecId = specId;
        if (specId is not null)
        {
            _expandedClassId = classId;
            RebuildVisibleRows();
        }
        else
        {
            SyncListSelection();
            _list.Invalidate();
        }

        if (raiseEvent && changed && !_suppressSelection)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        var index = _list.IndexFromPoint(e.Location);
        if (index == _hoveredIndex)
        {
            return;
        }

        var previous = _hoveredIndex;
        _hoveredIndex = index;
        InvalidateRow(previous);
        InvalidateRow(_hoveredIndex);

        if (index >= 0 && index < _rows.Count)
        {
            var row = _rows[index];
            _toolTip.SetToolTip(_list, row.Name);
        }
        else
        {
            _toolTip.SetToolTip(_list, string.Empty);
        }
    }

    private void InvalidateRow(int index)
    {
        if (index < 0 || index >= _list.Items.Count)
        {
            return;
        }

        var bounds = _list.GetItemRectangle(index);
        _list.Invalidate(bounds);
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

        var row = _rows[e.Index];
        var selected = row.IsSpec
            ? _selectedClassId == row.ClassId && _selectedSpecId == row.SpecId
            : _selectedClassId == row.ClassId && (DirectClassSelection || _selectedSpecId is null);
        var hovered = e.Index == _hoveredIndex;

        using (var baseBrush = new SolidBrush(UiTheme.SurfaceRaised))
        {
            g.FillRectangle(baseBrush, e.Bounds);
        }

        var pillBounds = new Rectangle(
            e.Bounds.Left + UiTheme.Scale(this, 2),
            e.Bounds.Top + UiTheme.Scale(this, 2),
            Math.Max(1, e.Bounds.Width - UiTheme.Scale(this, 4) - 1),
            Math.Max(1, e.Bounds.Height - UiTheme.Scale(this, 4) - 1));
        if (selected || hovered)
        {
            var fill = selected ? Color.FromArgb(46, 50, 58) : Color.FromArgb(37, 40, 46);
            using var pillPath = UiTheme.CreateRoundedRectanglePath(pillBounds, UiTheme.Scale(this, 6));
            using var pillBrush = new SolidBrush(fill);
            g.FillPath(pillBrush, pillPath);
        }

        if (selected)
        {
            var barW = UiTheme.Scale(this, 3);
            var barH = Math.Min(pillBounds.Height - UiTheme.Scale(this, 8), UiTheme.Scale(this, 16));
            var barRect = new Rectangle(
                pillBounds.Left + UiTheme.Scale(this, 2),
                pillBounds.Top + (pillBounds.Height - barH) / 2,
                barW,
                Math.Max(8, barH));
            using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2));
            using var accent = new SolidBrush(UiTheme.Accent);
            g.FillPath(accent, barPath);
        }

        var pad = UiTheme.Scale(this, 10);
        var caret = UiTheme.Scale(this, CaretSize);
        var icon = UiTheme.Scale(this, IconSize);
        var x = e.Bounds.Left + pad;
        if (row.IsSpec)
        {
            x += UiTheme.Scale(this, SpecIndent);
        }
        else
        {
            var caretBounds = new Rectangle(
                x,
                e.Bounds.Top + (e.Bounds.Height - caret) / 2,
                caret,
                caret);
            if (!DirectClassSelection)
            {
                UiIconCatalog.Draw(
                    g,
                    row.Expanded ? "caret-down" : "caret-right",
                    caretBounds,
                    selected ? UiTheme.Accent : UiTheme.Muted);
            }
            x += caret + UiTheme.Scale(this, 4);
        }

        var iconBounds = new Rectangle(
            x,
            e.Bounds.Top + (e.Bounds.Height - icon) / 2,
            icon,
            icon);
        var image = row.IsSpec
            ? UiTheme.GetSpecIcon(row.ClassId, row.SpecId!.Value)
            : UiTheme.GetClassIcon(row.ClassId);
        if (image is not null)
        {
            UiTheme.DrawImageRounded(g, image, iconBounds, UiTheme.Scale(this, 5));
        }
        else
        {
            using var placeholder = new SolidBrush(UiTheme.Field);
            using var placeholderPath = UiTheme.CreateRoundedRectanglePath(iconBounds, UiTheme.Scale(this, 5));
            g.FillPath(placeholder, placeholderPath);
        }

        var textLeft = iconBounds.Right + UiTheme.Scale(this, 8);
        var textBounds = new Rectangle(
            textLeft,
            e.Bounds.Top,
            Math.Max(0, e.Bounds.Right - textLeft - pad),
            e.Bounds.Height);
        using var rowFont = selected ? new Font(Font, FontStyle.Bold) : new Font(Font, FontStyle.Regular);
        TextRenderer.DrawText(
            g,
            row.Name,
            rowFont,
            textBounds,
            selected ? UiTheme.Text : hovered ? Color.FromArgb(228, 230, 236) : UiTheme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private sealed record SpecNode(int SpecId, string Name);

    private sealed record ClassNode(int ClassId, string Name, IReadOnlyList<SpecNode> Specs);

    private sealed record VisibleRow(int ClassId, int? SpecId, string Name, bool Expanded)
    {
        public bool IsSpec => SpecId is not null;

        public static VisibleRow Class(int classId, string name, bool expanded)
            => new(classId, null, name, expanded);

        public static VisibleRow Spec(int classId, int specId, string name)
            => new(classId, specId, name, false);
    }
}
