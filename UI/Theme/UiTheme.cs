using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Core;

internal static class UiTheme
{
    public const int PageGap = 12;
    public const int CardPadding = 16;
    public const int EditorShellPadding = 8;
    public const int ActionButtonHeight = 36;
    public const int GridRowHeight = 40;
    public const int TabBarHeight = 42;
    public const int CardCornerRadius = 10;
    public const int ControlCornerRadius = 6;
    public const int ResponsiveSplitBreakpoint = 900;

    /// <summary>配置/宏/模块页最小内容宽（1200 × 1.5）；外层可随窗口加宽。</summary>
    public const int EditorPageWidth = 1800;
    /// <summary>模块列表侧栏宽度，留出名称与职业图标的可读空间。</summary>
    public const int ModuleSidebarWidth = 320;
    /// <summary>配置页职业/专精树侧栏固定宽。</summary>
    public const int ConfigSidebarWidth = 240;
    /// <summary>编辑页左右分栏在最小宽下的半宽参考值。</summary>
    public const int EditorSplitHalfWidth = (EditorPageWidth - PageGap) / 2;
    /// <summary>队伍页分组卡片固定宽（不再随父宽均分）。</summary>
    public const int GroupCardFixedWidth = 176;
    /// <summary>模块侧栏页脚按钮固定半宽。</summary>
    public const int ModuleFooterButtonWidth = (ModuleSidebarWidth - CardPadding * 2 - 8) / 2;
    /// <summary>模块 Match 筛选项下拉固定宽（四项等宽；相对原 160 加宽约 50%）。</summary>
    public const int ModuleMatchFieldWidth = 240;
    /// <summary>模块 Match 筛选项之间固定间隔。</summary>
    public const int ModuleMatchGapWidth = 12;
    /// <summary>模块顶栏名称/作者身份卡首选宽（仅标签+输入+内边距，无额外留白）。</summary>
    public const int ModuleIdentityCardWidth = 58 + ModuleMatchFieldWidth + CardPadding * 2;
    /// <summary>模块顶栏身份卡缩小时保留标签和可编辑的输入宽度。</summary>
    public const int ModuleIdentityCardMinWidth = 58 + 160 + CardPadding * 2;
    /// <summary>窗口拖拽时列宽重算防抖间隔（毫秒）。</summary>
    public const int LayoutResizeDebounceMs = 80;
    /// <summary>职业/专精图标条相邻格间距。</summary>
    public const int IconStripCellGap = 4;
    /// <summary>参考页卡片宽（通用 1200 × 1.3，与编辑页宽度解耦）。</summary>
    public const int ReferencePageWidth = 1200 + 1200 * 3 / 10;
    /// <summary>职业/专精图标逻辑边长（对齐 StyleSpecIconListBox(iconSize)）。</summary>
    public const int ClassSpecIconSize = 40;
    /// <summary>职业/专精图标格逻辑边长（iconSize + 8）。</summary>
    public const int ClassSpecIconCellSize = ClassSpecIconSize + 8;
    /// <summary>职业图标条卡片内边距。</summary>
    public const int IconStripCardPadding = 8;
    /// <summary>同一宿主内职业行与专精行间距。</summary>
    public const int IconStripRowGap = 2;

    private static readonly Dictionary<int, Image?> ClassIcons = new();
    private static readonly Dictionary<(int ClassId, int SpecId), Image?> SpecIcons = new();
    private static readonly ConditionalWeakTable<ListView, Func<ListViewItem, int, Image?>> ListViewSubItemIcons = new();
    private static readonly ConditionalWeakTable<ListView, Func<ListViewItem, Color?>> ListViewRowAccents = new();
    private static readonly ConditionalWeakTable<ListView, Font> ListViewPrimaryColumnBoldFonts = new();
    private static readonly ConditionalWeakTable<ListView, ListColumnLayoutState> ListColumnLayouts = new();

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaMicaEffect = 1029;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpRound = 2;
    private const int DwmwcpRoundSmall = 3;
    private const int DwmsbtMainWindow = 2;
    private const int DwmsbtTransientWindow = 3;
    private const int WcaAccentPolicy = 19;
    private const int AccentEnableBlurBehind = 3;
    private const int AccentEnableAcrylicBlurBehind = 4;

    // Windows 11 Fluent Dark 层次；Accent 保留主题青蓝。
    public static readonly Color Background = Color.FromArgb(25, 26, 28);       // #191A1C
    public static readonly Color Surface = Color.FromArgb(32, 33, 36);          // #202124
    /// <summary>设置窗口融合标题栏与导航侧栏底色（Fluent Canvas）。</summary>
    public static readonly Color TitleBar = Color.FromArgb(25, 26, 28);         // #191A1C
    public static readonly Color SettingsNavigation = Color.FromArgb(25, 26, 28); // #191A1C
    public static readonly Color SettingsNavigationBorder = Color.FromArgb(46, 48, 54); // #2E3036
    public static readonly Color SurfaceRaised = Color.FromArgb(39, 40, 44);    // #27282C
    public static readonly Color CardBorder = Color.FromArgb(53, 55, 61);       // #35373D
    public static readonly Color CardTopHighlight = Color.FromArgb(66, 69, 76); // #42454C
    public static readonly Color Divider = Color.FromArgb(49, 51, 57);          // #313339
    public static readonly Color Field = Color.FromArgb(47, 49, 54);            // #2F3136
    public static readonly Color ConditionOperandField = Color.FromArgb(66, 69, 74); // 条件左右值：略亮并带浅蓝
    private static readonly Color ConditionOperandHover = Color.FromArgb(76, 80, 86);
    private static readonly Color ConditionOperandPressed = Color.FromArgb(58, 62, 68);
    public static readonly Color Hover = Color.FromArgb(56, 59, 66);            // #383B42
    public static readonly Color Pressed = Color.FromArgb(38, 40, 44);          // #26282C
    public static readonly Color Border = Color.FromArgb(62, 65, 72);           // #3E4148
    public static readonly Color RowAlt = Color.FromArgb(35, 36, 40);           // #232428
    public static readonly Color Text = Color.FromArgb(245, 246, 248);          // #F5F6F8
    public static readonly Color Muted = Color.FromArgb(166, 170, 178);         // #A6AAB2
    public static readonly Color Accent = Color.FromArgb(82, 224, 209);         // #52E0D1
    public static readonly Color AccentSoft = Color.FromArgb(29, 59, 59);       // #1D3B3B
    public static readonly Color Info = Color.FromArgb(108, 180, 255);          // #6CB4FF
    public static readonly Color InfoSoft = Color.FromArgb(28, 44, 64);
    public static readonly Color Success = Color.FromArgb(103, 211, 145);
    public static readonly Color SuccessSoft = Color.FromArgb(26, 52, 38);
    public static readonly Color Warning = Color.FromArgb(232, 196, 106);
    public static readonly Color WarningSoft = Color.FromArgb(58, 48, 26);
    public static readonly Color Danger = Color.FromArgb(240, 122, 122);
    public static readonly Color DangerSoft = Color.FromArgb(64, 30, 35);
    public static readonly Color CloseHover = Color.FromArgb(196, 43, 28);      // Win11 关闭按钮悬停红
    public static readonly Color CategoryConfig = Color.FromArgb(176, 148, 255);
    public static readonly Color CategoryFocus = Color.FromArgb(120, 168, 255);
    public static readonly Color CategoryMouseover = Color.FromArgb(240, 140, 200);
    public static readonly Color CategoryPet = Color.FromArgb(140, 220, 120);
    public static readonly Color CategoryBoss = Color.FromArgb(255, 158, 96);
    public static readonly Color CategoryItem = Color.FromArgb(232, 160, 90);

    internal enum ButtonKind
    {
        Secondary,
        Primary,
        Danger
    }

    internal readonly record struct ListColumn(
        string Text,
        int MinimumWidth,
        int MaximumWidth = 480,
        bool FillRemaining = false,
        bool FixedWidth = false,
        double RemainingWidthWeight = 0);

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

    /// <summary>仅恢复缓存高度，宽度保持锁定。</summary>
    public static void RestoreCachedDialogHeight(Form form, WindowSize? cached)
        => RestoreCachedDialogPlacement(form, cached, location: null);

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

    /// <summary>缓存弹窗外框尺寸（主要用于高度）。</summary>
    public static void SaveCachedDialogSize(Form form, Action<UiCacheState, WindowSize> assign)
        => SaveCachedDialogPlacement(form, assign, locationAssign: null);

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

    public static Button CreateButton(string text, Color backColor, Color foreColor)
    {
        var button = new UiButton();
        StyleButton(button, text, backColor, foreColor);
        return button;
    }

    public static Button CreateExternalLinkButton(string text, Color backColor, Color foreColor)
    {
        var button = (UiButton)CreateButton(text, backColor, foreColor);
        button.ShowExternalLinkIcon = true;
        return button;
    }

    public static void StyleButton(Button button, string text, Color backColor, Color foreColor)
    {
        button.Text = text;
        button.AutoSize = true;
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = backColor;
        button.ForeColor = foreColor;
        button.Padding = new Padding(10, 2, 10, 2);
        button.Margin = new Padding(6, 0, 0, 0);
        button.UseVisualStyleBackColor = false;
        button.Cursor = Cursors.Hand;
        button.TabStop = true;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = backColor == Accent ? Accent : Border;
        button.FlatAppearance.MouseOverBackColor = backColor == Accent ? Color.FromArgb(112, 234, 221)
            : backColor == ConditionOperandField ? ConditionOperandHover : Hover;
        button.FlatAppearance.MouseDownBackColor = backColor == Accent ? Color.FromArgb(62, 194, 181)
            : backColor == ConditionOperandField ? ConditionOperandPressed : Pressed;
        ApplyControlRoundedRegion(button, ControlCornerRadius);

        button.EnabledChanged += (_, _) =>
        {
            button.Cursor = button.Enabled ? Cursors.Hand : Cursors.Default;
            button.ForeColor = button.Enabled ? foreColor : Muted;
            button.BackColor = button.Enabled ? backColor : SurfaceRaised;
            button.FlatAppearance.BorderColor = button.Enabled ? (backColor == Accent ? Accent : Border) : Border;
            button.Invalidate();
        };
        var hovered = false;
        var pressed = false;
        button.MouseEnter += (_, _) => { hovered = true; button.Invalidate(); };
        button.MouseLeave += (_, _) => { hovered = false; pressed = false; button.Invalidate(); };
        button.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                button.Invalidate();
            }
        };
        button.MouseUp += (_, _) => { pressed = false; button.Invalidate(); };
        button.Paint += (_, e) => PaintStyledButton(button, e, hovered, pressed);
    }

    private static void PaintStyledButton(Button button, PaintEventArgs e, bool hovered, bool pressed)
    {
        if (button.ClientSize.Width <= 1 || button.ClientSize.Height <= 1)
        {
            return;
        }

        // 应用级深色模式也会重绘按钮；在 WinForms 绘制后恢复现有平面按钮外观。
        var fill = !button.Enabled ? SurfaceRaised
            : pressed ? button.FlatAppearance.MouseDownBackColor
            : hovered ? button.FlatAppearance.MouseOverBackColor
            : button.BackColor;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, button.ClientSize.Width - 1, button.ClientSize.Height - 1);
        using var path = CreateRoundedRectanglePath(bounds, Scale(button, ControlCornerRadius));
        using var backgroundBrush = new SolidBrush(fill);
        // 卡片实际背景由 FillColor 绘制，透明容器沿父链回溯真实底色避免圆角黑边。
        e.Graphics.Clear(ResolveEffectiveBackColor(button.Parent));
        e.Graphics.FillPath(backgroundBrush, path);
        if (button.FlatAppearance.BorderSize > 0)
        {
            var borderColor = !button.Enabled
                ? Divider
                : hovered && button.FlatAppearance.BorderColor == Border
                    ? CardTopHighlight
                    : button.FlatAppearance.BorderColor;
            using var borderPen = new Pen(borderColor, button.FlatAppearance.BorderSize);
            e.Graphics.DrawPath(borderPen, path);

            // Fluent 2 Dark 控制项顶部柔和微高光（ControlElevationBorder 质感）
            if (button.Enabled && !pressed && button.BackColor != Accent)
            {
                var r = Scale(button, ControlCornerRadius);
                var inset = Math.Min(r, bounds.Width / 4);
                if (bounds.Width > inset * 2 + 4)
                {
                    using var rimPen = new Pen(Color.FromArgb(hovered ? 42 : 28, Color.White), 1f);
                    e.Graphics.DrawLine(rimPen, bounds.Left + inset, bounds.Top + 1, bounds.Right - inset, bounds.Top + 1);
                }
            }
        }
        if (button is UiButton { ShowExternalLinkIcon: true })
        {
            DrawExternalLinkContent(e.Graphics, button.ClientRectangle, button.Text, button.Font,
                button.Enabled ? button.ForeColor : Muted, button.DeviceDpi / 96F);
        }
        else if (button is UiButton { ShowLeadingContent: true })
        {
            var inset = Scale(button, 12);
            var content = Rectangle.Inflate(button.ClientRectangle, -inset, 0);
            if (button.Image is { } icon)
            {
                var side = Math.Min(Scale(button, 24), content.Height - Scale(button, 6));
                e.Graphics.DrawImage(icon, new Rectangle(content.Left, (content.Height - side) / 2, side, side));
                content.X += side + Scale(button, 8);
                content.Width = Math.Max(0, content.Width - side - Scale(button, 8));
            }
            TextRenderer.DrawText(e.Graphics, button.Text, button.Font, content,
                button.Enabled ? button.ForeColor : Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        else
        {
            TextRenderer.DrawText(
                e.Graphics,
                button.Text,
                button.Font,
                button.ClientRectangle,
                button.Enabled ? button.ForeColor : Muted,
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix);
        }
        if (button is UiButton { DisplayFocusCue: true } && button.Focused && !pressed)
        {
            using var focusPen = new Pen(Accent);
            e.Graphics.DrawPath(focusPen, path);
        }
    }

    public static Button CreateButton(string text, ButtonKind kind)
    {
        var button = kind switch
        {
            ButtonKind.Primary => CreateButton(text, Accent, Color.FromArgb(10, 31, 31)),
            ButtonKind.Danger => CreateButton(text, Field, Danger),
            _ => CreateButton(text, Field, Text)
        };
        button.TabStop = true;
        return button;
    }

    public static int Scale(Control control, int logicalPixels)
        => Math.Max(1, (int)Math.Round(logicalPixels * control.DeviceDpi / 96F));

    /// <summary>沿控件父链解析真实不透明底色，供自绘圆角控件清除边角。</summary>
    public static Color ResolveEffectiveBackColor(Control? control)
    {
        for (var current = control; current is not null; current = current.Parent)
        {
            if (current is UiCardPanel card)
            {
                return card.FillColor;
            }

            if (current.BackColor.A == 255)
            {
                return current.BackColor;
            }
        }

        return Surface;
    }

    public static Font CreateUiFont(float sizePt, FontStyle style = FontStyle.Regular)
        => new("Microsoft YaHei UI", sizePt, style, GraphicsUnit.Point);

    public static Font CreateMonoFont(float sizePt, FontStyle style = FontStyle.Regular)
        => new("Cascadia Mono", sizePt, style, GraphicsUnit.Point);

    /// <summary>双栏编辑区在窄宽度下改为上下排布；表格保留自身的横向滚动。</summary>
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
                parentForm = form;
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

    /// <summary>堆叠图标条总高度（含行间距，无卡片内边距）。</summary>
    public static int MeasureIconStripStackHeight(Control host, params int[] stripHeights)
    {
        ArgumentNullException.ThrowIfNull(stripHeights);
        if (stripHeights.Length == 0)
        {
            return 0;
        }

        var gaps = Scale(host, IconStripRowGap) * Math.Max(0, stripHeights.Length - 1);
        var body = 0;
        foreach (var height in stripHeights)
        {
            body += height;
        }

        return gaps + body;
    }

    public static int MeasureIconStripCardHeight(Control host, params int[] stripHeights)
        => MeasureIconStripStackHeight(host, stripHeights);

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

    internal static int RoundedIconRadius(Control control, Rectangle bounds)
        => Math.Min(
            Scale(control, ControlCornerRadius),
            Math.Max(1, Math.Min(bounds.Width, bounds.Height) / 4));

    internal static void DrawImageRounded(Graphics graphics, Image image, Rectangle bounds, int radius)
    {
        if (bounds.Width <= 1 || bounds.Height <= 1)
        {
            return;
        }

        using var scaled = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var canvas = Graphics.FromImage(scaled))
        {
            canvas.Clear(Color.Transparent);
            canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
            canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
            canvas.DrawImage(image, 0, 0, bounds.Width, bounds.Height);
        }

        using var brush = new TextureBrush(scaled);
        brush.TranslateTransform(bounds.X, bounds.Y);
        using var path = CreateRoundedRectanglePath(bounds, radius);
        var previous = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(brush, path);
        graphics.SmoothingMode = previous;
    }

    public static GraphicsPath CreateRoundedRectanglePath(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void DrawExternalLinkContent(
        Graphics graphics,
        Rectangle clientBounds,
        string text,
        Font font,
        Color color,
        float scale)
    {
        var iconSize = 17F * scale;
        var iconGap = 6F * scale;
        var textFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        var textSize = TextRenderer.MeasureText(
            graphics,
            text,
            font,
            Size.Empty,
            textFlags);
        // 文字与图标作为同一组居中绘制；窄按钮只省略文字，始终为图标保留独立区域。
        var availableWidth = Math.Max(0, clientBounds.Width - 4F * scale);
        var groupWidth = Math.Min(textSize.Width + iconGap + iconSize, availableWidth);
        var groupLeft = clientBounds.Left + (clientBounds.Width - groupWidth) / 2F;
        var textWidth = Math.Max(0, (int)Math.Floor(groupWidth - iconGap - iconSize));
        if (textWidth > 0)
        {
            TextRenderer.DrawText(graphics, text, font,
                new Rectangle((int)Math.Round(groupLeft), clientBounds.Top, textWidth, clientBounds.Height),
                color, textFlags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        var left = groupLeft + groupWidth - iconSize;
        var top = clientBounds.Top + (clientBounds.Height - iconSize) / 2F;

        UiIconCatalog.Draw(
            graphics,
            "ExternalLink",
            new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Round(iconSize), (int)Math.Round(iconSize)),
            color);
    }

    public static void ApplyControlRoundedRegion(Control control, int logicalRadius = 8)
    {
        void UpdateRegion()
        {
            if (control.Width <= 0 || control.Height <= 0)
            {
                return;
            }

            var diameter = Math.Min(
                Scale(control, logicalRadius) * 2,
                Math.Min(control.Width, control.Height));
            var regionHandle = CreateRoundRectRgn(0, 0, control.Width + 1, control.Height + 1, diameter, diameter);
            if (regionHandle == 0)
            {
                return;
            }

            try
            {
                var previous = control.Region;
                control.Region = Region.FromHrgn(regionHandle);
                previous?.Dispose();
            }
            finally
            {
                _ = DeleteObject(regionHandle);
            }
        }

        control.Resize -= OnRoundedRegionResize;
        control.Resize += OnRoundedRegionResize;
        control.HandleCreated -= OnRoundedRegionHandleCreated;
        control.HandleCreated += OnRoundedRegionHandleCreated;
        if (control.IsHandleCreated)
        {
            UpdateRegion();
        }

        void OnRoundedRegionResize(object? sender, EventArgs e) => UpdateRegion();
        void OnRoundedRegionHandleCreated(object? sender, EventArgs e) => UpdateRegion();
    }

    public static void StyleTextBox(TextBox textBox)
    {
        textBox.BackColor = Field;
        textBox.ForeColor = Text;
        textBox.BorderStyle = BorderStyle.FixedSingle;
        textBox.Margin = new Padding(0);
        textBox.EnabledChanged += (_, _) =>
        {
            textBox.BackColor = textBox.Enabled ? Field : SurfaceRaised;
            textBox.ForeColor = textBox.Enabled ? Text : Muted;
        };
    }

    public static void StyleNumericUpDown(NumericUpDown numeric)
    {
        numeric.BackColor = Field;
        numeric.ForeColor = Text;
        numeric.BorderStyle = BorderStyle.FixedSingle;
        numeric.Margin = new Padding(0);
        numeric.EnabledChanged += (_, _) =>
        {
            numeric.BackColor = numeric.Enabled ? Field : SurfaceRaised;
            numeric.ForeColor = numeric.Enabled ? Text : Muted;
        };
    }

    public static void StyleCheckedListBox(CheckedListBox listBox)
    {
        listBox.BackColor = Field;
        listBox.ForeColor = Text;
        listBox.BorderStyle = BorderStyle.FixedSingle;
        listBox.CheckOnClick = true;
        listBox.IntegralHeight = false;
        listBox.ItemHeight = Math.Max(30, listBox.Font.Height + 14);
    }

    public static void StyleCheckBox(CheckBox checkBox, Color? backColor = null)
    {
        checkBox.AutoSize = true;
        checkBox.Padding = new Padding(0, 0, Scale(checkBox, 12), 0);
        checkBox.ForeColor = Text;
        checkBox.BackColor = backColor ?? Color.Transparent;
        checkBox.Cursor = Cursors.Hand;
        checkBox.FlatStyle = FlatStyle.Flat;
        checkBox.FlatAppearance.BorderSize = 0;
        checkBox.FlatAppearance.CheckedBackColor = Color.Transparent;
        checkBox.FlatAppearance.MouseOverBackColor = Color.Transparent;
        checkBox.FlatAppearance.MouseDownBackColor = Color.Transparent;
        checkBox.UseVisualStyleBackColor = false;
        var hovered = false;
        checkBox.MouseEnter += (_, _) => { hovered = true; checkBox.Invalidate(); };
        checkBox.MouseLeave += (_, _) => { hovered = false; checkBox.Invalidate(); };
        checkBox.EnabledChanged += (_, _) =>
        {
            checkBox.Cursor = checkBox.Enabled ? Cursors.Hand : Cursors.Default;
            checkBox.ForeColor = checkBox.Enabled ? Text : Muted;
            checkBox.Invalidate();
        };
        checkBox.Paint += (_, e) => PaintFluentCheckBox(checkBox, e, hovered);
    }

    private static void PaintFluentCheckBox(CheckBox checkBox, PaintEventArgs e, bool hovered)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var surface = checkBox.BackColor.A == 255 ? checkBox.BackColor : ResolveEffectiveBackColor(checkBox.Parent);
        g.Clear(surface);

        var boxSize = Scale(checkBox, 15);
        var boxRect = new Rectangle(1, Math.Max(0, (checkBox.ClientSize.Height - boxSize) / 2), boxSize, boxSize);
        DrawFluentCheckGlyph(g, checkBox, boxRect, checkBox.Checked, checkBox.Enabled, hovered);

        if (!string.IsNullOrEmpty(checkBox.Text))
        {
            var textLeft = boxRect.Right + Scale(checkBox, 6);
            var textRect = new Rectangle(textLeft, 0, Math.Max(0, checkBox.ClientSize.Width - textLeft), checkBox.ClientSize.Height);
            TextRenderer.DrawText(
                g,
                checkBox.Text,
                checkBox.Font,
                textRect,
                checkBox.Enabled ? checkBox.ForeColor : Muted,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix);
        }
    }

    internal static void DrawFluentCheckGlyph(
        Graphics g,
        Control owner,
        Rectangle boxRect,
        bool isChecked,
        bool enabled,
        bool hovered)
    {
        var radius = Scale(owner, 4);
        using var path = CreateRoundedRectanglePath(boxRect, radius);
        if (isChecked)
        {
            var fill = !enabled
                ? AccentSoft
                : hovered
                    ? Color.FromArgb(106, 232, 219)
                    : Accent;
            using var fillBrush = new SolidBrush(fill);
            g.FillPath(fillBrush, path);

            var checkColor = enabled ? Color.FromArgb(11, 34, 34) : Muted;
            using var pen = new Pen(checkColor, Math.Max(1.6f, owner.DeviceDpi / 96f * 1.7f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            var p1 = new PointF(boxRect.Left + boxRect.Width * 0.24f, boxRect.Top + boxRect.Height * 0.52f);
            var p2 = new PointF(boxRect.Left + boxRect.Width * 0.43f, boxRect.Top + boxRect.Height * 0.72f);
            var p3 = new PointF(boxRect.Left + boxRect.Width * 0.78f, boxRect.Top + boxRect.Height * 0.30f);
            g.DrawLines(pen, [p1, p2, p3]);
        }
        else
        {
            var fill = !enabled ? SurfaceRaised : hovered ? Hover : Field;
            var border = !enabled ? Divider : hovered ? Text : Color.FromArgb(116, 121, 132);
            using var fillBrush = new SolidBrush(fill);
            using var borderPen = new Pen(border, 1.2f);
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);
        }
    }

    public static void StyleActionButton(Button button, int width = 110)
    {
        button.AutoSize = false;
        button.Size = new Size(width, ActionButtonHeight);
        button.TextAlign = ContentAlignment.MiddleCenter;
    }

    public static Label CreateSectionTitle(Font baseFont, string text)
        => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            ForeColor = Text,
            BackColor = Color.Transparent,
            Font = new Font(baseFont.FontFamily, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        };

    public static Label CreateDescription(string text)
        => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            ForeColor = Muted,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        };

    public static void StyleComboBox(UiDropDown comboBox)
    {
        comboBox.BackColor = Field;
        comboBox.ForeColor = Text;
        comboBox.Margin = new Padding(0);
        comboBox.EnabledChanged += (_, _) => comboBox.Invalidate();
    }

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

    public static void StyleClassIconListBox(
        ListBox listBox,
        Func<object?, int?> classIdSelector,
        int iconSize = 64)
    {
        var logicalIconSize = Math.Clamp(iconSize, 24, 64);
        var logicalItemHeight = Math.Max(40, logicalIconSize + 16);
        listBox.BackColor = Surface;
        listBox.ForeColor = Text;
        listBox.BorderStyle = BorderStyle.None;
        listBox.DrawMode = DrawMode.OwnerDrawFixed;
        listBox.ItemHeight = Math.Max(logicalItemHeight, listBox.Font.Height + 14);
        listBox.IntegralHeight = false;
        listBox.HandleCreated += (_, _) => listBox.ItemHeight = Math.Max(
            Scale(listBox, logicalItemHeight),
            listBox.Font.Height + Scale(listBox, 14));

        var hoveredIndex = -1;
        listBox.DrawItem += (_, e) =>
        {
            if (e.Index < 0)
            {
                return;
            }

            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var hovered = e.Index == hoveredIndex;
            var backgroundColor = selected
                ? Hover
                : e.Index % 2 == 0
                    ? listBox.BackColor
                    : RowAlt;
            using (var background = new SolidBrush(backgroundColor))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            if (selected || hovered)
            {
                using var indicator = new SolidBrush(selected ? Color.White : Muted);
                var indicatorInset = Math.Max(6, (e.Bounds.Height - Scale(listBox, logicalIconSize)) / 2);
                e.Graphics.FillRectangle(
                    indicator,
                    e.Bounds.Left,
                    e.Bounds.Top + indicatorInset,
                    4,
                    e.Bounds.Height - (indicatorInset * 2));
            }

            var item = listBox.Items[e.Index];
            var classId = classIdSelector(item);
            var icon = classId is null ? null : GetClassIcon(classId.Value);
            var iconSize = Math.Min(
                Scale(listBox, logicalIconSize),
                e.Bounds.Height - Scale(listBox, 8));
            var visibleWidth = GetVisibleClientWidth(listBox);
            var iconBounds = new Rectangle(
                e.Bounds.Left + (visibleWidth - iconSize) / 2,
                e.Bounds.Top + (e.Bounds.Height - iconSize) / 2,
                iconSize,
                iconSize);

            if (icon is not null)
            {
                e.Graphics.DrawImage(icon, iconBounds);
                using var border = new Pen(selected ? Accent : Border);
                e.Graphics.DrawRectangle(border, iconBounds);
            }
            else
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    "?",
                    listBox.Font,
                    iconBounds,
                    selected ? Text : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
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

    private static int GetVisibleClientWidth(Control control)
    {
        var visibleBounds = control.RectangleToScreen(control.ClientRectangle);
        for (var parent = control.Parent; parent is not null; parent = parent.Parent)
        {
            visibleBounds = Rectangle.Intersect(
                visibleBounds,
                parent.RectangleToScreen(parent.ClientRectangle));
        }

        return Math.Max(0, visibleBounds.Width);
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

    public static void StyleSpecIconListBox(
        ListBox listBox,
        Func<object?, (int ClassId, int SpecId)?> specIdSelector,
        int iconSize = 56)
    {
        var logicalIconSize = Math.Clamp(iconSize, 24, 64);
        var logicalItemHeight = Math.Max(40, logicalIconSize + 16);
        listBox.BackColor = Surface;
        listBox.ForeColor = Text;
        listBox.BorderStyle = BorderStyle.None;
        listBox.DrawMode = DrawMode.OwnerDrawFixed;
        listBox.ItemHeight = Math.Max(logicalItemHeight, listBox.Font.Height + 14);
        listBox.IntegralHeight = false;
        listBox.HandleCreated += (_, _) => listBox.ItemHeight = Math.Max(
            Scale(listBox, logicalItemHeight),
            listBox.Font.Height + Scale(listBox, 14));

        var hoveredIndex = -1;
        listBox.DrawItem += (_, e) =>
        {
            if (e.Index < 0)
            {
                return;
            }

            var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            var hovered = e.Index == hoveredIndex;
            var backgroundColor = selected
                ? Hover
                : hovered
                    ? SurfaceRaised
                    : e.Index % 2 == 0
                        ? listBox.BackColor
                        : RowAlt;
            using (var background = new SolidBrush(backgroundColor))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            if (selected || hovered)
            {
                using var indicator = new SolidBrush(selected ? Accent : Muted);
                var indicatorInset = Math.Max(6, (e.Bounds.Height - Scale(listBox, logicalIconSize)) / 2);
                e.Graphics.FillRectangle(
                    indicator,
                    e.Bounds.Left,
                    e.Bounds.Top + indicatorInset,
                    4,
                    e.Bounds.Height - (indicatorInset * 2));
            }

            var item = listBox.Items[e.Index];
            var specIds = specIdSelector(item);
            var icon = specIds is { } ids ? GetSpecIcon(ids.ClassId, ids.SpecId) : null;
            var drawnIconSize = Math.Min(
                Scale(listBox, logicalIconSize),
                e.Bounds.Height - Scale(listBox, 12));
            var iconBounds = new Rectangle(
                e.Bounds.Left + 12,
                e.Bounds.Top + (e.Bounds.Height - drawnIconSize) / 2,
                drawnIconSize,
                drawnIconSize);

            if (icon is not null)
            {
                e.Graphics.DrawImage(icon, iconBounds);
                using var border = new Pen(selected ? Accent : Border);
                e.Graphics.DrawRectangle(border, iconBounds);
            }
            else
            {
                using var placeholder = new SolidBrush(Field);
                e.Graphics.FillRectangle(placeholder, iconBounds);
                TextRenderer.DrawText(
                    e.Graphics,
                    "?",
                    listBox.Font,
                    iconBounds,
                    selected ? Text : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            var textBounds = new Rectangle(
                iconBounds.Right + 12,
                e.Bounds.Top,
                Math.Max(0, e.Bounds.Right - iconBounds.Right - 18),
                e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                item?.ToString() ?? string.Empty,
                listBox.Font,
                textBounds,
                selected ? Text : Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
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
            listView.SmallImageList = new ImageList();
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

    private sealed class ListColumnLayoutState(IReadOnlyList<ListColumn> columns)
    {
        public IReadOnlyList<ListColumn> Columns { get; } = columns;
        public HashSet<string> HiddenColumns { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, int>? CachedWidths { get; set; }
        public bool IsApplyingCachedWidths { get; set; }
        public bool IsFitting { get; set; }
    }

    public static string FormatValue(object? value)
    {
        return value switch
        {
            null => "-",
            bool b => b ? "是" : "否",
            _ => value.ToString() ?? "-"
        };
    }
}
