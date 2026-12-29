using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Core;

internal static partial class UiTheme
{
    public static void StyleListBox(
        ListBox listBox,
        Font font,
        Func<int, (int? ClassId, int? SpecId)>? moduleMatchSelector = null,
        bool showClassIconWithSpec = true,
        int? logicalIconSize = null,
        Func<int, Color?>? itemForeColorSelector = null)
    {
        var logicalItemHeight = logicalIconSize is { } requestedIconSize
            ? Math.Max(40, Math.Clamp(requestedIconSize, 24, 64) + 16)
            : 36;
        listBox.BackColor = Surface;
        listBox.ForeColor = Text;
        listBox.BorderStyle = BorderStyle.None;
        listBox.DrawMode = DrawMode.OwnerDrawFixed;
        listBox.ItemHeight = Math.Max(logicalItemHeight, font.Height + 14);
        listBox.IntegralHeight = false;
        listBox.HandleCreated += (_, _) => listBox.ItemHeight = Math.Max(
            Scale(listBox, logicalItemHeight),
            font.Height + Scale(listBox, 14));

        var hoveredIndex = -1;
        listBox.DrawItem += (_, e) =>
        {
            if (e.Index < 0)
            {
                return;
            }

            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var hovered = e.Index == hoveredIndex;
            using (var baseBg = new SolidBrush(listBox.BackColor))
            {
                e.Graphics.FillRectangle(baseBg, e.Bounds);
            }

            if (selected || hovered)
            {
                var pillBounds = new Rectangle(
                    e.Bounds.Left + Scale(listBox, 2),
                    e.Bounds.Top + Scale(listBox, 2),
                    Math.Max(1, e.Bounds.Width - Scale(listBox, 4) - 1),
                    Math.Max(1, e.Bounds.Height - Scale(listBox, 4) - 1));
                var pillFill = selected ? Color.FromArgb(46, 50, 58) : Color.FromArgb(37, 40, 46);
                var prevSmooth = e.Graphics.SmoothingMode;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pillPath = CreateRoundedRectanglePath(pillBounds, Scale(listBox, 6)))
                using (var pillBrush = new SolidBrush(pillFill))
                {
                    e.Graphics.FillPath(pillBrush, pillPath);
                }

                if (selected)
                {
                    var barW = Scale(listBox, 3);
                    var barH = Math.Min(pillBounds.Height - Scale(listBox, 8), Scale(listBox, 16));
                    var barRect = new Rectangle(
                        pillBounds.Left + Scale(listBox, 2),
                        pillBounds.Top + (pillBounds.Height - barH) / 2,
                        barW,
                        Math.Max(8, barH));
                    using var barPath = CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2));
                    using var accent = new SolidBrush(Accent);
                    e.Graphics.FillPath(accent, barPath);
                }

                e.Graphics.SmoothingMode = prevSmooth;
            }

            var textLeft = e.Bounds.Left + Scale(listBox, 12);
            if (moduleMatchSelector is not null)
            {
                var (classId, specId) = moduleMatchSelector(e.Index);
                Image?[] icons = showClassIconWithSpec
                    ?
                    [
                        classId is { } matchedClassId ? GetClassIcon(matchedClassId) : null,
                        classId is { } matchedSpecClassId && specId is { } matchedSpecId
                            ? GetSpecIcon(matchedSpecClassId, matchedSpecId)
                            : null
                    ]
                    :
                    [
                        classId is { } singleClassId
                            ? specId is { } singleSpecId
                                ? GetSpecIcon(singleClassId, singleSpecId)
                                : GetClassIcon(singleClassId)
                            : null
                    ];
                var iconSize = Math.Min(
                    logicalIconSize is { } requestedSize
                        ? Scale(listBox, Math.Clamp(requestedSize, 24, 64))
                        : font.Height,
                    e.Bounds.Height - Scale(listBox, 8));
                foreach (var icon in icons)
                {
                    if (icon is null)
                    {
                        continue;
                    }

                    var iconBounds = new Rectangle(
                        textLeft,
                        e.Bounds.Top + (e.Bounds.Height - iconSize) / 2,
                        iconSize,
                        iconSize);
                    DrawImageRounded(e.Graphics, icon, iconBounds, RoundedIconRadius(listBox, iconBounds));
                    textLeft = iconBounds.Right + 4;
                }
            }

            var textBounds = new Rectangle(
                textLeft,
                e.Bounds.Top,
                Math.Max(0, e.Bounds.Right - textLeft - 4),
                e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                listBox.Items[e.Index]?.ToString() ?? string.Empty,
                font,
                textBounds,
                itemForeColorSelector?.Invoke(e.Index) ?? (selected ? Text : Muted),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };

        listBox.MouseMove += (_, e) =>
        {
            var index = listBox.IndexFromPoint(e.Location);
            if (index == hoveredIndex)
            {
                return;
            }

            hoveredIndex = index;
            listBox.Invalidate();
        };
        listBox.MouseLeave += (_, _) =>
        {
            hoveredIndex = -1;
            listBox.Invalidate();
        };
    }

    internal static Image? GetClassIcon(int classId)
    {
        if (ClassIcons.TryGetValue(classId, out var cached))
        {
            return cached;
        }

        var fileName = ClassNames.GetConfigFileName(classId).ToLowerInvariant();
        var resourceName = $"{typeof(UiTheme).Namespace}.Assets.Class.{fileName}.jpg";
        using var stream = typeof(UiTheme).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            ClassIcons[classId] = null;
            return null;
        }

        using var source = Image.FromStream(stream);
        var icon = new Bitmap(source);
        ClassIcons[classId] = icon;
        return icon;
    }

    internal static Image? GetSpecIcon(int classId, int specId)
    {
        var key = (classId, specId);
        if (SpecIcons.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var fileName = ClassNames.GetSpecIconFileName(classId, specId);
        if (fileName is null)
        {
            SpecIcons[key] = null;
            return null;
        }

        var resourceName = $"{typeof(UiTheme).Namespace}.Assets.Spec.{fileName}.jpg";
        using var stream = typeof(UiTheme).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            SpecIcons[key] = null;
            return null;
        }

        using var source = Image.FromStream(stream);
        var icon = new Bitmap(source);
        SpecIcons[key] = icon;
        return icon;
    }

    public static void SetListViewSubItemIconResolver(
        ListView listView,
        Func<ListViewItem, int, Image?> resolver)
    {
        ListViewSubItemIcons.Add(listView, resolver);
    }

    public static void SetListViewRowAccentResolver(
        ListView listView,
        Func<ListViewItem, Color?> resolver)
    {
        ListViewRowAccents.Add(listView, resolver);
    }

    /// <summary>
    /// 首列用粗体白字绘制（默认首列为 Muted）；用于首领页「副本」列等强调场景。
    /// 返回的粗体字体由 ListView 生命周期托管，调用方勿 Dispose。
    /// </summary>
    public static Font EmphasizeListViewPrimaryColumn(ListView listView, Font baseFont)
    {
        if (ListViewPrimaryColumnBoldFonts.TryGetValue(listView, out var existing))
        {
            return existing;
        }

        var boldFont = new Font(baseFont, FontStyle.Bold);
        ListViewPrimaryColumnBoldFonts.Add(listView, boldFont);
        listView.Disposed += (_, _) => boldFont.Dispose();
        return boldFont;
    }

    public static Color GetStateCategoryAccent(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return Accent;
        }

        var key = ClassStateCatalog.GetStorageCategoryFromDisplay(category.Trim());
        return key switch
        {
            ClassStateCatalog.CategoryState => Accent,
            ClassStateCatalog.CategorySpecial => Warning,
            ClassStateCatalog.CategoryResource => Success,
            ClassStateCatalog.CategoryRegion => Accent,
            ClassStateCatalog.CategoryConfig => CategoryConfig,
            ClassStateCatalog.CategoryItem => CategoryItem,
            ClassStateCatalog.CategoryTarget => Danger,
            ClassStateCatalog.CategoryFocus => CategoryFocus,
            ClassStateCatalog.CategoryMouseover => CategoryMouseover,
            ClassStateCatalog.CategoryPet => CategoryPet,
            ClassStateCatalog.CategoryBoss1
                or ClassStateCatalog.CategoryBoss2
                or ClassStateCatalog.CategoryBoss3
                or ClassStateCatalog.CategoryBoss4
                or ClassStateCatalog.CategoryBoss5 => CategoryBoss,
            "列队技能" or CurrentSpellLayout.Category => Info,
            UsableSpellLayout.Category => Success,
            OverrideSpellLayout.Category => Warning,
            _ => Muted
        };
    }

    public static void StyleListView(ListView listView, Font font)
    {
        listView.Dock = DockStyle.Fill;
        listView.View = View.Details;
        listView.FullRowSelect = true;
        listView.GridLines = false;
        listView.HideSelection = false;
        listView.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        listView.BackColor = Surface;
        listView.ForeColor = Text;
        listView.BorderStyle = BorderStyle.None;
        listView.OwnerDraw = true;
        listView.ShowItemToolTips = true;
        ApplyListViewMetrics(listView, font);
        typeof(Control)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(listView, true);

        listView.DrawColumnHeader += (_, e) =>
        {
            using var brush = new SolidBrush(Field);
            e.Graphics.FillRectangle(brush, e.Bounds);
            using var border = new Pen(Border);
            e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(
                e.Graphics,
                e.Header?.Text ?? string.Empty,
                font,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height),
                Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        listView.DrawItem += (_, _) =>
        {
            // Sub-items draw the full row in Details view.
        };
        listView.DrawSubItem += (_, e) =>
        {
            if (e.Item is null)
            {
                return;
            }

            var selected = e.Item.Selected;
            var rowBack = selected
                ? Hover
                : e.Item.Index % 2 == 0
                    ? Surface
                    : RowAlt;
            using (var brush = new SolidBrush(rowBack))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }

            if (e.ColumnIndex == 0)
            {
                Color? strip = null;
                if (ListViewRowAccents.TryGetValue(listView, out var accentResolver))
                {
                    strip = accentResolver(e.Item);
                }

                if (strip is null && selected)
                {
                    strip = Accent;
                }

                if (strip is { } accent)
                {
                    using var brush = new SolidBrush(accent);
                    e.Graphics.FillRectangle(brush, e.Bounds.Left, e.Bounds.Top + 4, 3, e.Bounds.Height - 8);
                }
            }

            var textLeft = e.Bounds.X + 8;
            var textWidth = e.Bounds.Width - 10;
            if (ListViewSubItemIcons.TryGetValue(listView, out var iconResolver))
            {
                var icon = iconResolver(e.Item, e.ColumnIndex);
                if (icon is not null)
                {
                    var iconSize = Math.Min(18, Math.Max(14, e.Bounds.Height - 10));
                    var iconBounds = new Rectangle(
                        e.Bounds.X + 8,
                        e.Bounds.Y + (e.Bounds.Height - iconSize) / 2,
                        iconSize,
                        iconSize);
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(icon, iconBounds);
                    textLeft = iconBounds.Right + 6;
                    textWidth = Math.Max(0, e.Bounds.Right - 8 - textLeft);
                }
            }

            var textBounds = new Rectangle(textLeft, e.Bounds.Y, textWidth, e.Bounds.Height);
            var drawFont = font;
            var drawColor = selected || e.ColumnIndex != 0 ? Text : Muted;
            if (e.ColumnIndex == 0
                && ListViewPrimaryColumnBoldFonts.TryGetValue(listView, out var primaryBoldFont))
            {
                drawFont = primaryBoldFont;
                drawColor = Text;
            }

            TextRenderer.DrawText(
                e.Graphics,
                e.SubItem?.Text ?? string.Empty,
                drawFont,
                textBounds,
                drawColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };

        listView.HandleCreated += (_, _) => ApplyListViewMetrics(listView, font);
    }


    public static ListView CreateListView(Font font, string cacheKey, params ListColumn[] columns)
    {
        var listView = new UiThemedListView();
        ConfigureListViewColumns(listView, font, cacheKey, columns);
        return listView;
    }

    public static void ConfigureListViewColumns(
        ListView listView,
        Font font,
        string? cacheKey,
        params ListColumn[] columns)
    {
        StyleListView(listView, font);

        foreach (var column in columns)
        {
            listView.Columns.Add(column.Text, column.MinimumWidth);
        }

        ListColumnLayouts.Add(listView, new ListColumnLayoutState(columns));
        System.Windows.Forms.Timer? debounce = null;
        void ScheduleFit()
        {
            debounce ??= new System.Windows.Forms.Timer { Interval = LayoutResizeDebounceMs };
            debounce.Stop();
            debounce.Tick -= OnDebouncedFit;
            debounce.Tick += OnDebouncedFit;
            debounce.Start();
        }

        void OnDebouncedFit(object? sender, EventArgs e)
        {
            debounce?.Stop();
            if (!listView.IsDisposed && listView.IsHandleCreated)
            {
                listView.SuspendLayout();
                try
                {
                    FitListViewColumns(listView);
                }
                finally
                {
                    listView.ResumeLayout();
                }
            }
        }

        listView.Resize += (_, _) => ScheduleFit();
        listView.HandleCreated += (_, _) =>
        {
            // ListView 在 OnHandleCreated 内部会重建原生 item；此时 Items.Count 已更新，
            // 但索引器可能短暂返回 null。延迟到本轮消息结束后再按内容测量列宽。
            listView.BeginInvoke(() =>
            {
                if (!listView.IsDisposed && listView.IsHandleCreated)
                {
                    FitListViewColumns(listView);
                }
            });
        };
        listView.Disposed += (_, _) =>
        {
            if (debounce is null)
            {
                return;
            }

            debounce.Stop();
            debounce.Dispose();
            debounce = null;
        };

        if (!string.IsNullOrWhiteSpace(cacheKey))
        {
            CacheListViewColumnWidths(listView, cacheKey);
        }
    }


    public static void CacheListViewColumnWidths(ListView listView, string cacheKey)
    {
        if (!ListColumnLayouts.TryGetValue(listView, out var state)
            || state.Columns.Count != listView.Columns.Count
            || listView.Columns.Count == 0)
        {
            return;
        }

        state.CachedWidths = UiCacheStore.LoadColumnWidths(cacheKey)
            ?? new Dictionary<string, int>(StringComparer.Ordinal);

        void ApplyCachedWidths()
        {
            state.IsApplyingCachedWidths = true;
            try
            {
                for (var columnIndex = 0; columnIndex < state.Columns.Count; columnIndex++)
                {
                    var layout = state.Columns[columnIndex];
                    if (state.HiddenColumns.Contains(layout.Text)
                        || layout.FillRemaining
                        || !state.CachedWidths.TryGetValue(layout.Text, out var width)
                        || width <= 0)
                    {
                        continue;
                    }

                    var minimum = Scale(listView, layout.MinimumWidth);
                    var maximum = Scale(listView, Math.Max(layout.MinimumWidth, layout.MaximumWidth));
                    listView.Columns[columnIndex].Width = Math.Clamp(width, minimum, maximum);
                }
            }
            finally
            {
                state.IsApplyingCachedWidths = false;
            }
        }

        listView.ColumnWidthChanged += (_, e) =>
        {
            if (state.IsApplyingCachedWidths
                || state.IsFitting
                || e.ColumnIndex < 0
                || e.ColumnIndex >= state.Columns.Count)
            {
                return;
            }

            var layout = state.Columns[e.ColumnIndex];
            if (state.HiddenColumns.Contains(layout.Text) || layout.FillRemaining)
            {
                return;
            }

            state.CachedWidths[layout.Text] = listView.Columns[e.ColumnIndex].Width;
            UiCacheStore.SaveColumnWidth(cacheKey, layout.Text, listView.Columns[e.ColumnIndex].Width);
        };

        ApplyCachedWidths();
    }

    public static void SetListViewColumnVisible(ListView listView, string columnText, bool visible)
    {
        if (listView.IsDisposed
            || !ListColumnLayouts.TryGetValue(listView, out var state)
            || !state.Columns.Any(column => column.Text == columnText))
        {
            return;
        }

        var changed = visible
            ? state.HiddenColumns.Remove(columnText)
            : state.HiddenColumns.Add(columnText);
        if (changed)
        {
            FitListViewColumns(listView);
        }
    }

    public static void FitListViewColumns(ListView listView)
    {
        if (listView.IsDisposed
            || !ListColumnLayouts.TryGetValue(listView, out var state)
            || state.Columns.Count != listView.Columns.Count
            || listView.Columns.Count == 0)
        {
            return;
        }

        state.IsFitting = true;
        try
        {
            var availableWidth = Math.Max(0, listView.ClientSize.Width - Scale(listView, 2));
            var widths = new int[state.Columns.Count];
            var fillIndexes = new List<int>();
            var usedWidth = 0;

            for (var columnIndex = 0; columnIndex < state.Columns.Count; columnIndex++)
            {
                var layout = state.Columns[columnIndex];
                // 隐藏列不占宽度，也不覆盖用户之前保存的列宽。
                if (state.HiddenColumns.Contains(layout.Text))
                {
                    continue;
                }
                var minimum = Scale(listView, layout.MinimumWidth);
                var maximum = Scale(listView, Math.Max(layout.MinimumWidth, layout.MaximumWidth));
                var cachedWidth = 0;
                var hasCachedWidth = !layout.FillRemaining
                    && state.CachedWidths is not null
                    && state.CachedWidths.TryGetValue(layout.Text, out cachedWidth);
                var width = hasCachedWidth
                    ? Math.Clamp(cachedWidth, minimum, maximum)
                    : layout.FixedWidth || layout.FillRemaining
                        ? minimum
                        : Math.Clamp(MeasureListColumn(listView, columnIndex, layout.Text), minimum, maximum);
                widths[columnIndex] = width;
                if (layout.FillRemaining)
                {
                    fillIndexes.Add(columnIndex);
                }
                else
                {
                    usedWidth += width;
                }
            }

            if (fillIndexes.Count > 0)
            {
                var remaining = Math.Max(0, availableWidth - usedWidth);
                // 填充列默认权重为 1；其它列可按权重分享空余宽度，保留原有基础宽度。
                var weights = state.Columns.Select(layout => state.HiddenColumns.Contains(layout.Text)
                    ? 0 : layout.RemainingWidthWeight > 0
                        ? layout.RemainingWidthWeight : layout.FillRemaining ? 1 : 0).ToArray();
                var totalWeight = weights.Sum();
                var allocated = 0;
                var cumulativeWeight = 0D;
                for (var index = 0; index < widths.Length; index++)
                {
                    if (weights[index] <= 0)
                    {
                        continue;
                    }

                    cumulativeWeight += weights[index];
                    var target = (int)Math.Round(remaining * cumulativeWeight / totalWeight);
                    var share = target - allocated;
                    allocated = target;
                    var layout = state.Columns[index];
                    widths[index] = Math.Clamp(
                        layout.FillRemaining ? share : widths[index] + share,
                        Scale(listView, layout.MinimumWidth),
                        Scale(listView, Math.Max(layout.MinimumWidth, layout.MaximumWidth)));
                }
            }

            for (var i = 0; i < widths.Length; i++)
            {
                listView.Columns[i].Width = widths[i];
            }
        }
        finally
        {
            state.IsFitting = false;
        }
    }

    private static void ApplyListViewMetrics(ListView listView, Font font)
    {
        var rowHeight = Math.Max(Scale(listView, 36), font.Height + Scale(listView, 14));
        if (listView.SmallImageList is null)
        {
            var imageList = new ImageList();
            listView.SmallImageList = imageList;
            listView.Disposed += (_, _) =>
            {
                if (ReferenceEquals(listView.SmallImageList, imageList))
                {
                    listView.SmallImageList = null;
                }

                imageList.Dispose();
            };
        }

        listView.SmallImageList.ImageSize = new Size(1, rowHeight);
    }

    private static int MeasureListColumn(ListView listView, int columnIndex, string header)
    {
        var width = TextRenderer.MeasureText(header, listView.Font).Width + Scale(listView, 24);
        var sampleCount = Math.Min(listView.Items.Count, 100);
        for (var rowIndex = 0; rowIndex < sampleCount; rowIndex++)
        {
            ListViewItem? item;
            try
            {
                item = listView.Items[rowIndex];
            }
            catch (ArgumentOutOfRangeException)
            {
                // 数据刷新和句柄重建都可能让采样数量在本轮测量中发生变化。
                break;
            }

            if (item is null || columnIndex >= item.SubItems.Count)
            {
                continue;
            }

            var subItem = item.SubItems[columnIndex];
            if (subItem is null)
            {
                continue;
            }

            width = Math.Max(
                width,
                TextRenderer.MeasureText(subItem.Text ?? string.Empty, listView.Font).Width + Scale(listView, 24));
        }

        return width;
    }


    private sealed class ListColumnLayoutState(IReadOnlyList<ListColumn> columns)
    {
        public IReadOnlyList<ListColumn> Columns { get; } = columns;
        public HashSet<string> HiddenColumns { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, int>? CachedWidths { get; set; }
        public bool IsApplyingCachedWidths { get; set; }
        public bool IsFitting { get; set; }
    }

}
