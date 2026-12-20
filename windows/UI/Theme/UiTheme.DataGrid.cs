using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Core;

internal static partial class UiTheme
{
    public static void StyleDataGridView(DataGridView grid)
    {
        typeof(Control)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(grid, true);
        grid.Dock = DockStyle.Fill;
        grid.Margin = new Padding(0);
        grid.BackgroundColor = Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.GridColor = Divider;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = Math.Max(38, grid.Font.Height + 16);
        grid.ColumnHeadersDefaultCellStyle.BackColor = SurfaceRaised;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = SurfaceRaised;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Muted;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Text;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(46, 50, 58);
        grid.DefaultCellStyle.SelectionForeColor = Text;
        grid.DefaultCellStyle.Padding = new Padding(8, 6, 8, 6);
        grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        grid.AlternatingRowsDefaultCellStyle.BackColor = RowAlt;
        grid.AlternatingRowsDefaultCellStyle.ForeColor = Text;
        grid.RowTemplate.Height = Math.Max(GridRowHeight, grid.Font.Height + 16);
        grid.RowHeadersVisible = false;
        grid.AllowUserToResizeRows = false;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ShowCellToolTips = true;
        // 常规表格使用整行选中以便编辑/重排；禁用内置整行复制，改由下方处理器只复制当前单元格。
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        grid.KeyDown += OnDataGridViewKeyDown;
        AttachFluentButtonCellPainting(grid);
        AttachFluentCheckBoxCellPainting(grid);

        void ApplyMetrics()
        {
            var verticalPadding = Scale(grid, 12);
            grid.ColumnHeadersHeight = Math.Max(Scale(grid, 38), grid.Font.Height + verticalPadding);
            grid.RowTemplate.Height = Math.Max(Scale(grid, GridRowHeight), grid.Font.Height + verticalPadding);
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    row.Height = Math.Max(row.Height, grid.RowTemplate.Height);
                }
            }

            EnsureGridColumnsReadable(grid);
        }

        grid.HandleCreated += (_, _) => ApplyMetrics();
        grid.ColumnAdded += (_, _) => EnsureGridColumnsReadable(grid);
        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Value is null)
            {
                return;
            }

            var cell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            var tooltip = e.Value.ToString() ?? string.Empty;
            if (!string.Equals(cell.ToolTipText, tooltip, StringComparison.Ordinal))
            {
                cell.ToolTipText = tooltip;
            }
        };
    }

    private static void OnDataGridViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not DataGridView grid
            || !e.Control
            || e.KeyCode != Keys.C
            || e.Alt
            || e.Shift
            || grid.CurrentCell is not { } cell
            || cell.OwningRow is null
            || cell.OwningRow.IsNewRow)
        {
            return;
        }

        Clipboard.SetText(cell.FormattedValue?.ToString() ?? string.Empty);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    /// <summary>
    /// 为标准按钮列（如“×”删除、“添加至冷却”）统一绘制深色 Fluent 圆角按钮，消除默认亮白原生按钮割裂感。
    /// 已使用 FlatStyle.Flat 并由调用方自绘 SVG 图标的列（如模块规则表）保持原样。
    /// </summary>
    private static void AttachFluentButtonCellPainting(DataGridView grid)
    {
        var hoveredRow = -1;
        var hoveredCol = -1;
        grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex] is DataGridViewButtonColumn { FlatStyle: not FlatStyle.Flat })
            {
                hoveredRow = e.RowIndex;
                hoveredCol = e.ColumnIndex;
                grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            }
        };
        grid.CellMouseLeave += (_, e) =>
        {
            if (hoveredRow >= 0 && hoveredCol >= 0)
            {
                var r = hoveredRow;
                var c = hoveredCol;
                hoveredRow = -1;
                hoveredCol = -1;
                if (r < grid.Rows.Count && c < grid.Columns.Count)
                {
                    grid.InvalidateCell(c, r);
                }
            }
        };
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            if (grid.Columns[e.ColumnIndex] is not DataGridViewButtonColumn buttonCol || buttonCol.FlatStyle == FlatStyle.Flat)
            {
                return;
            }

            e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);

            var isNewRow = e.RowIndex < grid.Rows.Count && grid.Rows[e.RowIndex].IsNewRow;
            var text = e.FormattedValue?.ToString() ?? buttonCol.Text ?? string.Empty;
            if (isNewRow || string.IsNullOrEmpty(text))
            {
                e.Handled = true;
                return;
            }

            var isDelete = string.Equals(buttonCol.Name, "Delete", StringComparison.OrdinalIgnoreCase) || text == "×";
            var isHovered = e.RowIndex == hoveredRow && e.ColumnIndex == hoveredCol;
            var insetX = Scale(grid, isDelete ? 6 : 6);
            var insetY = Scale(grid, 6);
            var rect = new Rectangle(
                e.CellBounds.X + insetX,
                e.CellBounds.Y + insetY,
                Math.Max(12, e.CellBounds.Width - insetX * 2 - 1),
                Math.Max(12, e.CellBounds.Height - insetY * 2 - 1));

            var fill = isDelete
                ? (isHovered ? DangerSoft : Color.FromArgb(42, 44, 50))
                : (isHovered ? Hover : Field);
            var border = isDelete
                ? (isHovered ? Danger : CardBorder)
                : (isHovered ? CardTopHighlight : Border);
            var fore = isDelete
                ? (isHovered ? Danger : Muted)
                : (isHovered ? Accent : Text);

            var prevSmooth = e.Graphics!.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = CreateRoundedRectanglePath(rect, Scale(grid, 5)))
            using (var fillBrush = new SolidBrush(fill))
            using (var borderPen = new Pen(border, 1f))
            {
                e.Graphics.FillPath(fillBrush, path);
                e.Graphics.DrawPath(borderPen, path);
            }
            e.Graphics.SmoothingMode = prevSmooth;

            TextRenderer.DrawText(
                e.Graphics,
                text,
                grid.Font,
                rect,
                fore,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix);
            e.Handled = true;
        };
    }

    /// <summary>
    /// 将所有 DataGridViewCheckBoxColumn 单元格绘制为 Fluent 2 深色圆角复选框，消除原生白底方块。
    /// </summary>
    private static void AttachFluentCheckBoxCellPainting(DataGridView grid)
    {
        var hoveredRow = -1;
        var hoveredCol = -1;
        grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex] is DataGridViewCheckBoxColumn)
            {
                hoveredRow = e.RowIndex;
                hoveredCol = e.ColumnIndex;
                grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            }
        };
        grid.CellMouseLeave += (_, e) =>
        {
            if (hoveredRow >= 0 && hoveredCol >= 0)
            {
                var r = hoveredRow;
                var c = hoveredCol;
                hoveredRow = -1;
                hoveredCol = -1;
                if (r < grid.Rows.Count && c < grid.Columns.Count)
                {
                    grid.InvalidateCell(c, r);
                }
            }
        };
        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.CurrentCell is DataGridViewCheckBoxCell dirtyCell)
            {
                grid.InvalidateCell(dirtyCell);
            }
        };
        grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0
                && e.ColumnIndex < grid.Columns.Count
                && grid.Columns[e.ColumnIndex] is DataGridViewCheckBoxColumn)
            {
                grid.InvalidateCell(e.ColumnIndex, e.RowIndex);
            }
        };
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Handled)
            {
                return;
            }

            if (grid.Columns[e.ColumnIndex] is not DataGridViewCheckBoxColumn)
            {
                return;
            }

            e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);

            var isNewRow = e.RowIndex < grid.Rows.Count && grid.Rows[e.RowIndex].IsNewRow;
            if (isNewRow)
            {
                e.Handled = true;
                return;
            }

            var cell = e.RowIndex < grid.Rows.Count ? grid.Rows[e.RowIndex].Cells[e.ColumnIndex] : null;
            var displayValue = cell is not null && grid.IsCurrentCellDirty && ReferenceEquals(grid.CurrentCell, cell)
                ? cell.EditedFormattedValue
                : (e.FormattedValue ?? e.Value);
            var isChecked = displayValue is true or CheckState.Checked;
            var cellReadOnly = grid.ReadOnly || !grid.Enabled || grid.Columns[e.ColumnIndex].ReadOnly
                || (e.RowIndex < grid.Rows.Count && grid.Rows[e.RowIndex].Cells[e.ColumnIndex].ReadOnly);
            var isHovered = !cellReadOnly && e.RowIndex == hoveredRow && e.ColumnIndex == hoveredCol;
            var boxSize = Scale(grid, 16);
            var boxRect = new Rectangle(
                e.CellBounds.X + (e.CellBounds.Width - boxSize) / 2,
                e.CellBounds.Y + (e.CellBounds.Height - boxSize) / 2,
                boxSize,
                boxSize);

            var prevSmooth = e.Graphics!.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            DrawFluentCheckGlyph(e.Graphics, grid, boxRect, isChecked, !cellReadOnly, isHovered);
            e.Graphics.SmoothingMode = prevSmooth;
            e.Handled = true;
        };
    }

    // 避免 WinForms 按系统主题绘制高亮白色方块，统一成深色圆角按钮和青色箭头。
    public static void PaintDataGridViewComboBoxCell(
        DataGridView grid,
        DataGridViewCellPaintingEventArgs e,
        bool showButton = true)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
        if (e.Graphics is null)
        {
            e.Handled = true;
            return;
        }

        var selected = (grid.Rows[e.RowIndex].Cells[e.ColumnIndex].State & DataGridViewElementStates.Selected) != 0;
        var cellStyle = e.CellStyle ?? grid.DefaultCellStyle;
        var textColor = selected ? cellStyle.SelectionForeColor : cellStyle.ForeColor;
        var buttonBounds = GetDropDownButtonBounds(grid, e.CellBounds);
        var textBounds = new Rectangle(
            e.CellBounds.Left + Scale(grid, 10),
            e.CellBounds.Top,
            Math.Max(
                0,
                (showButton ? buttonBounds.Left : e.CellBounds.Right)
                - e.CellBounds.Left
                - Scale(grid, 16)),
            e.CellBounds.Height);

        TextRenderer.DrawText(
            e.Graphics,
            e.FormattedValue?.ToString() ?? string.Empty,
            cellStyle.Font ?? grid.Font,
            textBounds,
            textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        if (showButton)
        {
            PaintDropDownButton(e.Graphics, grid, buttonBounds, selected, enabled: true, hovered: false);
        }

        e.Handled = true;
    }

    public static Rectangle GetDropDownButtonBounds(Control control, Rectangle bounds)
    {
        var buttonSize = Math.Min(
            Scale(control, 24),
            Math.Max(Scale(control, 18), bounds.Height - Scale(control, 12)));
        return new Rectangle(
            bounds.Right - buttonSize - Scale(control, 7),
            bounds.Top + (bounds.Height - buttonSize) / 2,
            buttonSize,
            buttonSize);
    }

    public static void PaintDropDownButton(
        Graphics graphics,
        Control control,
        Rectangle buttonBounds,
        bool selected,
        bool enabled,
        bool hovered)
    {
        var oldSmoothingMode = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var backgroundColor = !enabled
            ? SurfaceRaised
            : selected
                ? Pressed
                : Hover;
        using (var path = CreateRoundedRectanglePath(buttonBounds, Scale(control, 4)))
        using (var background = new SolidBrush(backgroundColor))
        using (var border = new Pen(enabled && (selected || hovered) ? Accent : Border))
        {
            graphics.FillPath(background, path);
            graphics.DrawPath(border, path);
        }

        var centerX = buttonBounds.Left + buttonBounds.Width / 2;
        var centerY = buttonBounds.Top + buttonBounds.Height / 2 + 1;
        var arrowHalfWidth = Scale(control, 4);
        var arrowTop = Scale(control, 2);
        var arrowBottom = Scale(control, 3);
        var arrow = new[]
        {
            new Point(centerX - arrowHalfWidth, centerY - arrowTop),
            new Point(centerX + arrowHalfWidth, centerY - arrowTop),
            new Point(centerX, centerY + arrowBottom)
        };
        using (var arrowBrush = new SolidBrush(enabled && (selected || hovered) ? Accent : Muted))
        {
            graphics.FillPolygon(arrowBrush, arrow);
        }

        graphics.SmoothingMode = oldSmoothingMode;
    }

    public static ListView CreateListView(Font font, params (string Text, int Width)[] columns)
    {
        var layouts = columns
            .Select((column, index) => new ListColumn(
                column.Text,
                column.Width,
                Math.Max(column.Width, index == columns.Length - 1 ? 1200 : 420),
                FillRemaining: index == columns.Length - 1,
                FixedWidth: index == 0 && column.Text == "#"))
            .ToArray();
        return CreateListView(font, layouts);
    }

    public static ListView CreateListView(Font font, params ListColumn[] columns)
    {
        var listView = new UiThemedListView();
        ConfigureListViewColumns(listView, font, null, columns);
        return listView;
    }


    public static void CacheDataGridViewColumnWidths(DataGridView grid, string cacheKey)
    {
        var isApplying = false;
        var isInitializing = true;

        void ApplyCachedWidths()
        {
            var widths = UiCacheStore.LoadColumnWidths(cacheKey);
            if (widths is null || widths.Count == 0)
            {
                return;
            }

            isApplying = true;
            try
            {
                foreach (DataGridViewColumn column in grid.Columns)
                {
                    if (column.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill
                        || column.Resizable == DataGridViewTriState.False
                        || !widths.TryGetValue(column.Name, out var width)
                        || width <= 0)
                    {
                        continue;
                    }

                    column.Width = Math.Max(column.MinimumWidth, width);
                }
            }
            finally
            {
                isApplying = false;
            }
        }

        grid.ColumnWidthChanged += (_, e) =>
        {
            if (isInitializing
                || isApplying
                || e.Column.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill
                || e.Column.Resizable == DataGridViewTriState.False
                || string.IsNullOrWhiteSpace(e.Column.Name))
            {
                return;
            }

            UiCacheStore.SaveColumnWidth(cacheKey, e.Column.Name, e.Column.Width);
        };
        grid.HandleCreated += (_, _) =>
        {
            ApplyCachedWidths();
            isInitializing = false;
        };
        ApplyCachedWidths();
        if (grid.IsHandleCreated)
        {
            isInitializing = false;
        }

        EnableDebouncedFillColumns(grid);
    }

    /// <summary>
    /// 将 Fill 列改为 Absolute，并在尺寸变化时防抖重算剩余宽度（SuspendLayout 批量更新）。
    /// </summary>
    public static void EnableDebouncedFillColumns(
        DataGridView grid,
        int debounceMs = LayoutResizeDebounceMs)
    {
        System.Windows.Forms.Timer? debounce = null;
        var fillNames = new List<string>();

        void CaptureFillColumns()
        {
            // 列常在 ConfigureGrid 之后逐个 Add：先加的 Fill 已被改为 None，
            // 若此处 Clear 会丢掉已捕获名，导致右侧永远留白。只追加新 Fill，并剔除已删除列。
            for (var i = fillNames.Count - 1; i >= 0; i--)
            {
                if (grid.Columns[fillNames[i]] is null)
                {
                    fillNames.RemoveAt(i);
                }
            }

            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
                {
                    continue;
                }

                if (!fillNames.Contains(column.Name))
                {
                    fillNames.Add(column.Name);
                }

                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                if (column.MinimumWidth < 40)
                {
                    column.MinimumWidth = 40;
                }
            }
        }

        void ApplyFillWidths()
        {
            if (grid.IsDisposed || fillNames.Count == 0 || grid.ClientSize.Width <= 0)
            {
                return;
            }

            var fillColumns = new List<DataGridViewColumn>();
            foreach (var name in fillNames)
            {
                if (grid.Columns[name] is { } column && column.Visible)
                {
                    fillColumns.Add(column);
                }
            }

            if (fillColumns.Count == 0)
            {
                return;
            }

            var used = grid.RowHeadersVisible ? grid.RowHeadersWidth : 0;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (!column.Visible || fillColumns.Contains(column))
                {
                    continue;
                }

                used += column.Width;
            }

            // 预留竖向滚动条与边框，避免末列被挤出可视区。
            var chrome = SystemInformation.VerticalScrollBarWidth + Scale(grid, 4);
            var remaining = Math.Max(0, grid.ClientSize.Width - used - chrome);
            var share = remaining / fillColumns.Count;

            grid.SuspendLayout();
            try
            {
                foreach (var column in fillColumns)
                {
                    column.Width = Math.Max(column.MinimumWidth, share);
                }
            }
            finally
            {
                grid.ResumeLayout();
            }
        }

        void ScheduleApply()
        {
            if (fillNames.Count == 0)
            {
                return;
            }

            debounce ??= new System.Windows.Forms.Timer { Interval = debounceMs };
            debounce.Stop();
            debounce.Tick -= OnDebouncedApply;
            debounce.Tick += OnDebouncedApply;
            debounce.Start();
        }

        void OnDebouncedApply(object? sender, EventArgs e)
        {
            debounce?.Stop();
            ApplyFillWidths();
        }

        void EnsureBound()
        {
            CaptureFillColumns();
            ApplyFillWidths();
        }

        if (grid.IsHandleCreated)
        {
            EnsureBound();
        }
        else
        {
            grid.HandleCreated += (_, _) => EnsureBound();
        }

        var lastClientWidth = 0;
        grid.SizeChanged += (_, _) =>
        {
            var width = grid.ClientSize.Width;
            // 窗口缩小/还原时立即收回 Fill 列，避免防抖期间列宽仍超出而挤出横向滚动条。
            if (width > 0 && lastClientWidth > 0 && width < lastClientWidth)
            {
                ApplyFillWidths();
            }

            lastClientWidth = width;
            ScheduleApply();
        };
        grid.ColumnAdded += (_, _) =>
        {
            CaptureFillColumns();
            ScheduleApply();
        };
        grid.Disposed += (_, _) =>
        {
            if (debounce is null)
            {
                return;
            }

            debounce.Stop();
            debounce.Dispose();
            debounce = null;
        };
    }


    private static void EnsureGridColumnsReadable(DataGridView grid)
    {
        foreach (DataGridViewColumn column in grid.Columns)
        {
            var headerWidth = TextRenderer.MeasureText(column.HeaderText ?? string.Empty, grid.Font).Width
                + Scale(grid, 24);
            var typeMinimum = column is DataGridViewButtonColumn
                ? Scale(grid, 36)
                : column is DataGridViewCheckBoxColumn
                    ? Scale(grid, 56)
                    : Scale(grid, 72);
            column.MinimumWidth = Math.Max(column.MinimumWidth, Math.Max(headerWidth, typeMinimum));
            column.Width = Math.Max(column.Width, column.MinimumWidth);
        }
    }

}
