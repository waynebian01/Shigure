using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Core;

internal static partial class UiTheme
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);

    [DllImport("gdi32.dll")]
    private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttributeData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int LeftWidth;
        public int RightWidth;
        public int TopHeight;
        public int BottomHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public nint Data;
        public int SizeOfData;
    }

    public static void ApplyDarkTitleBar(Form form)
    {
        var dark = 1;
        _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
    }

    /// <summary>
    /// 编辑弹窗：固定客户端宽度、默认可变高度（MinimumSize/MaximumSize 锁宽）。
    /// </summary>
    public static void ConfigureFixedWidthResizableHeight(
        Form form,
        int clientWidth,
        int defaultClientHeight,
        int minimumClientHeight)
    {
        if (form is not UiFluentDialogForm)
        {
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
        }
        form.ClientSize = new Size(clientWidth, defaultClientHeight);
        var outerWidth = form.Width;
        var chromeHeight = Math.Max(0, form.Height - form.ClientSize.Height);
        form.MinimumSize = new Size(outerWidth, chromeHeight + minimumClientHeight);
        form.MaximumSize = new Size(outerWidth, int.MaxValue);
    }

    /// <summary>
    /// 编辑弹窗：宽高都可拖动。默认客户端尺寸，最小客户端尺寸为下限。
    /// </summary>
    public static void ConfigureResizableDialog(
        Form form,
        int defaultClientWidth,
        int defaultClientHeight,
        int minimumClientWidth,
        int minimumClientHeight)
    {
        if (form is not UiFluentDialogForm)
        {
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
        }
        form.ClientSize = new Size(defaultClientWidth, defaultClientHeight);
        var chromeWidth = Math.Max(0, form.Width - form.ClientSize.Width);
        var chromeHeight = Math.Max(0, form.Height - form.ClientSize.Height);
        form.MinimumSize = new Size(
            chromeWidth + minimumClientWidth,
            chromeHeight + minimumClientHeight);
        form.MaximumSize = Size.Empty;
    }

    /// <summary>
    /// 恢复弹窗高度与关闭时位置；无位置缓存时保持首次默认（如 CenterParent）。
    /// </summary>
    public static void RestoreCachedDialogPlacement(
        Form form,
        WindowSize? cachedSize,
        WindowLocation? location)
    {
        var workingArea = form.Owner is not null
            ? Screen.FromControl(form.Owner).WorkingArea
            : Screen.FromControl(form).WorkingArea;

        if (cachedSize is { Height: > 0 })
        {
            var maximumHeight = Math.Max(form.MinimumSize.Height, workingArea.Height - 40);
            form.Height = Math.Clamp(cachedSize.Height, form.MinimumSize.Height, maximumHeight);
            if (form.MaximumSize.Width > 0)
            {
                form.Width = form.MaximumSize.Width;
            }
            else if (cachedSize.Width > 0 && form.MinimumSize.Width > 0)
            {
                var maximumWidth = Math.Max(form.MinimumSize.Width, workingArea.Width - 40);
                form.Width = Math.Clamp(cachedSize.Width, form.MinimumSize.Width, maximumWidth);
            }
        }

        if (location is null)
        {
            return;
        }

        // 有关闭位置缓存时改为手动坐标，避免 CenterParent 覆盖。
        form.StartPosition = FormStartPosition.Manual;
        var width = Math.Max(form.Width, form.MinimumSize.Width);
        var height = Math.Max(form.Height, form.MinimumSize.Height);
        var maxX = Math.Max(workingArea.Left, workingArea.Right - width);
        var maxY = Math.Max(workingArea.Top, workingArea.Bottom - Math.Min(height, 80));
        form.Location = new Point(
            Math.Clamp(location.X, workingArea.Left, maxX),
            Math.Clamp(location.Y, workingArea.Top, maxY));
    }

    /// <summary>缓存弹窗高度与关闭位置。</summary>
    public static void SaveCachedDialogPlacement(
        Form form,
        Action<UiCacheState, WindowSize> sizeAssign,
        Action<UiCacheState, WindowLocation>? locationAssign)
    {
        if (form.WindowState != FormWindowState.Normal || form.Width <= 0 || form.Height <= 0)
        {
            return;
        }

        var cache = UiCacheStore.Load();
        sizeAssign(cache, new WindowSize
        {
            Width = form.Width,
            Height = form.Height
        });
        locationAssign?.Invoke(cache, new WindowLocation
        {
            X = form.Left,
            Y = form.Top
        });
        UiCacheStore.Save(cache);
    }

    public static bool ApplyRoundedCorners(Form form)
    {
        var preference = DwmwcpRound;
        if (DwmSetWindowAttribute(form.Handle, DwmwaWindowCornerPreference, ref preference, sizeof(int)) == 0)
        {
            ApplyFluent2WindowBorderColor(form.Handle);
            return true;
        }

        ApplyFallbackRoundedCorners(form);
        return false;
    }

    /// <summary>为浮层/弹出菜单（ToolStripDropDown 等）启用 Win11 Fluent 2 小圆角。</summary>
    public static void ApplyFlyoutRoundedCorners(nint handle)
    {
        if (handle == 0)
        {
            return;
        }

        var preference = DwmwcpRoundSmall;
        _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref preference, sizeof(int));
        ApplyFluent2WindowBorderColor(handle);
    }

    private static void ApplyFluent2WindowBorderColor(nint handle)
    {
        // COLORREF 格式：0x00BBGGRR
        var c = SettingsNavigationBorder;
        var colorRef = (c.B << 16) | (c.G << 8) | c.R;
        _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref colorRef, sizeof(int));
    }

    public static void ApplyFallbackRoundedCorners(Form form)
    {
        if (form.Width <= 0 || form.Height <= 0)
        {
            return;
        }

        var regionHandle = CreateRoundRectRgn(0, 0, form.Width + 1, form.Height + 1, 16, 16);
        if (regionHandle == 0)
        {
            return;
        }

        try
        {
            var previousRegion = form.Region;
            form.Region = Region.FromHrgn(regionHandle);
            previousRegion?.Dispose();
        }
        finally
        {
            _ = DeleteObject(regionHandle);
        }
    }

    public static void ApplyTranslucentBackground(Form form)
    {
        form.BackColor = Color.FromArgb(18, 21, 26);

        var margins = new Margins
        {
            LeftWidth = -1,
            RightWidth = -1,
            TopHeight = -1,
            BottomHeight = -1
        };
        _ = DwmExtendFrameIntoClientArea(form.Handle, ref margins);

        // Windows 11: transient backdrop is Acrylic-like and does not affect child control opacity.
        var backdrop = DwmsbtTransientWindow;
        var hr = DwmSetWindowAttribute(form.Handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        if (hr != 0)
        {
            backdrop = DwmsbtMainWindow;
            _ = DwmSetWindowAttribute(form.Handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
        }

        // Windows 10/older fallback: apply Acrylic blur behind the form background only.
        if (!TryApplyAccentPolicy(form.Handle, AccentEnableAcrylicBlurBehind, Color.FromArgb(18, 21, 26), 10))
        {
            _ = TryApplyAccentPolicy(form.Handle, AccentEnableBlurBehind, Color.FromArgb(18, 21, 26), 150);
        }

        // Fallback for older Windows 11 builds where system backdrop exists but acrylic fails.
        var enable = 1;
        _ = DwmSetWindowAttribute(form.Handle, DwmwaMicaEffect, ref enable, sizeof(int));
    }

    private static bool TryApplyAccentPolicy(nint hwnd, int accentState, Color tint, byte alpha)
    {
        var policy = new AccentPolicy
        {
            AccentState = accentState,
            AccentFlags = 2,
            GradientColor = ToAbgr(tint, alpha),
            AnimationId = 0
        };

        var policySize = Marshal.SizeOf<AccentPolicy>();
        var policyPointer = Marshal.AllocHGlobal(policySize);
        try
        {
            Marshal.StructureToPtr(policy, policyPointer, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = WcaAccentPolicy,
                Data = policyPointer,
                SizeOfData = policySize
            };

            return SetWindowCompositionAttribute(hwnd, ref data) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(policyPointer);
        }
    }

    private static int ToAbgr(Color color, byte alpha)
    {
        return unchecked((int)(((uint)alpha << 24) | ((uint)color.B << 16) | ((uint)color.G << 8) | color.R));
    }


    public static void ConfigureResponsiveSplit(TableLayoutPanel split, float firstColumnPercent = 50F)
    {
        if (split.Controls.Count != 2)
        {
            throw new ArgumentException("响应式双栏必须包含两个控件。", nameof(split));
        }

        var second = split.GetControlFromPosition(1, 0)
            ?? throw new ArgumentException("缺少右侧编辑区。", nameof(split));
        var stacked = false;
        var updating = false;
        void UpdateLayout()
        {
            if (updating || split.IsDisposed || split.ClientSize.Width <= 0)
            {
                return;
            }

            var shouldStack = split.ClientSize.Width < Scale(split, ResponsiveSplitBreakpoint);
            if (stacked == shouldStack)
            {
                return;
            }

            updating = true;
            split.SuspendLayout();
            try
            {
                if (shouldStack)
                {
                    split.RowCount = 2;
                    split.RowStyles.Clear();
                    split.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
                    split.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
                    split.SetCellPosition(second, new TableLayoutPanelCellPosition(0, 1));
                    split.ColumnCount = 1;
                    split.ColumnStyles.Clear();
                    split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                }
                else
                {
                    split.ColumnCount = 2;
                    split.ColumnStyles.Clear();
                    split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, firstColumnPercent));
                    split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F - firstColumnPercent));
                    split.SetCellPosition(second, new TableLayoutPanelCellPosition(1, 0));
                    split.RowCount = 1;
                    split.RowStyles.Clear();
                    split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                }

                stacked = shouldStack;
            }
            finally
            {
                split.ResumeLayout(true);
                updating = false;
            }
        }

        split.Resize += (_, _) => UpdateLayout();
        split.HandleCreated += (_, _) => UpdateLayout();
        UpdateLayout();
    }

    /// <summary>
    /// 编辑页宿主：宽度始终贴合客户区（可小于 contentWidth）；仅当子控件固有宽度超出时出现横向滚动。
    /// contentWidth 保留为调用方设计参考宽，不再写成 MinimumSize / AutoScrollMinSize，避免最大化还原后卡住。
    /// </summary>
    public static Panel CreateFixedWidthPageHost(
        Control content,
        int contentWidth,
        bool throttleResize = false)
    {
        _ = contentWidth;

        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Surface,
            Margin = new Padding(0)
        };

        content.Dock = DockStyle.None;
        content.Location = Point.Empty;
        // 允许随窗口收缩；旧逻辑 MinimumSize=contentWidth 会在还原后把内容锁在 1800+ 并留下横条。
        content.MinimumSize = Size.Empty;
        content.MaximumSize = Size.Empty;

        void SyncLayout()
        {
            if (scrollHost.IsDisposed || content.IsDisposed)
            {
                return;
            }

            var hostWidth = Math.Max(0, scrollHost.ClientSize.Width);
            var hostHeight = Math.Max(0, scrollHost.ClientSize.Height);
            if (hostWidth <= 0 || hostHeight <= 0)
            {
                return;
            }

            var targetWidth = hostWidth;
            var height = Math.Max(200, hostHeight);

            if (content.Left != 0 || content.Top != 0
                || content.Width != targetWidth
                || content.Height != height)
            {
                content.SetBounds(0, 0, targetWidth, height);
            }

            // 不强制 AutoScrollMinSize=设计宽；清空后由子控件实际边界决定是否需要滚动。
            if (scrollHost.AutoScrollMinSize != Size.Empty)
            {
                scrollHost.AutoScrollMinSize = Size.Empty;
            }

            // 最大化→还原后 WinForms 偶发保留横向滚动度量：内容已贴合时强制复位。
            if (content.Width <= hostWidth
                && (scrollHost.HorizontalScroll.Visible || scrollHost.AutoScrollPosition.X != 0))
            {
                scrollHost.AutoScroll = false;
                scrollHost.AutoScrollMinSize = Size.Empty;
                scrollHost.AutoScroll = true;
            }
        }

        var layoutSuspended = false;
        var applyingResize = false;
        System.Windows.Forms.Timer? resizeTimer = null;
        Form? parentForm = null;

        void FinishResize()
        {
            resizeTimer?.Stop();
            if (scrollHost.IsDisposed || content.IsDisposed)
            {
                return;
            }

            applyingResize = true;
            try
            {
                if (layoutSuspended)
                {
                    layoutSuspended = false;
                    content.ResumeLayout(performLayout: true);
                }

                scrollHost.AutoScroll = true;
                SyncLayout();
            }
            finally
            {
                applyingResize = false;
            }
        }

        void OnResizeEnd(object? sender, EventArgs e) => FinishResize();
        if (throttleResize)
        {
            resizeTimer = new System.Windows.Forms.Timer { Interval = LayoutResizeDebounceMs };
            resizeTimer.Tick += (_, _) => FinishResize();
        }

        void ScheduleSync()
        {
            if (scrollHost.IsDisposed || content.IsDisposed || applyingResize)
            {
                return;
            }

            if (!scrollHost.IsHandleCreated)
            {
                SyncLayout();
                return;
            }

            if (!throttleResize)
            {
                scrollHost.BeginInvoke(SyncLayout);
                return;
            }

            // 模块页先贴合宿主尺寸，延后内部表格与卡片排版，拖动时避免反复重绘。
            applyingResize = true;
            try
            {
                if (!layoutSuspended)
                {
                    content.SuspendLayout();
                    layoutSuspended = true;
                    scrollHost.AutoScroll = false;
                    scrollHost.HorizontalScroll.Visible = false;
                    scrollHost.VerticalScroll.Visible = false;
                }

                var width = Math.Max(0, scrollHost.ClientSize.Width);
                var height = Math.Max(0, scrollHost.ClientSize.Height);
                if (width > 0 && height > 0
                    && content.Bounds != new Rectangle(0, 0, width, Math.Max(200, height)))
                {
                    content.SetBounds(0, 0, width, Math.Max(200, height));
                }
            }
            finally
            {
                applyingResize = false;
            }

            if (resizeTimer is { Enabled: false })
            {
                resizeTimer.Start();
            }
        }

        scrollHost.Controls.Add(content);
        scrollHost.Resize += (_, _) => ScheduleSync();
        scrollHost.HandleCreated += (_, _) =>
        {
            scrollHost.BeginInvoke(SyncLayout);
            if (throttleResize && scrollHost.FindForm() is { } form)
            {
                if (parentForm is not null)
                {
                    parentForm.ResizeEnd -= OnResizeEnd;
                }

                parentForm = form;
                form.ResizeEnd -= OnResizeEnd;
                form.ResizeEnd += OnResizeEnd;
            }
        };
        scrollHost.Disposed += (_, _) =>
        {
            if (parentForm is not null)
            {
                parentForm.ResizeEnd -= OnResizeEnd;
            }

            resizeTimer?.Dispose();
        };
        SyncLayout();
        return scrollHost;
    }

    /// <summary>
    /// 将职业/专精图标条自上而下堆叠；图标条本身左起顺序排布。
    /// </summary>
    public static TableLayoutPanel CreateIconStripStack(params Control[] strips)
    {
        ArgumentNullException.ThrowIfNull(strips);
        if (strips.Length == 0)
        {
            throw new ArgumentException("至少需要一条图标条。", nameof(strips));
        }

        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = strips.Length,
            Padding = Padding.Empty,
            Margin = new Padding(0, 0, 0, PageGap),
            BackColor = Color.Transparent
        };

        for (var i = 0; i < strips.Length; i++)
        {
            var strip = strips[i];
            host.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(1, strip.Height)));
            strip.Dock = DockStyle.Fill;
            strip.BackColor = Color.Transparent;
            strip.Margin = i < strips.Length - 1
                ? new Padding(0, 0, 0, IconStripRowGap)
                : Padding.Empty;
            host.Controls.Add(strip, 0, i);
        }

        return host;
    }

    /// <summary>用一张卡片容纳整条职业图标，滚动留在卡片内部。</summary>
    public static UiCardPanel CreateIconStripCard(Panel viewport)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        var card = new UiCardPanel
        {
            Dock = DockStyle.None,
            ColumnCount = 1,
            RowCount = 1,
            Padding = new Padding(IconStripCardPadding),
            Margin = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        viewport.Dock = DockStyle.Fill;
        viewport.BackColor = SurfaceRaised;
        viewport.Margin = Padding.Empty;
        card.Controls.Add(viewport, 0, 0);
        return card;
    }

}
