using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Core;

internal static partial class UiTheme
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
    /// <summary>队伍页分组卡片固定宽（不再随父宽均分）。</summary>
    public const int GroupCardFixedWidth = 176;
    /// <summary>模块 Match 筛选项下拉固定宽（四项等宽；相对原 160 加宽约 50%）。</summary>
    public const int ModuleMatchFieldWidth = 240;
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
    public static readonly Color AccentHover = Color.FromArgb(106, 232, 219);
    public static readonly Color AccentPressed = Color.FromArgb(62, 194, 181);
    public static readonly Color AccentOnFillText = Color.FromArgb(11, 34, 34);
    public static readonly Color AccentSoft = Color.FromArgb(29, 59, 59);       // #1D3B3B
    public static readonly Color MenuHover = Color.FromArgb(50, 54, 62);
    public static readonly Color CyberYellow = Color.FromArgb(252, 238, 10);
    public static readonly Color CyberYellowHover = Color.FromArgb(255, 244, 64);
    public static readonly Color CyberYellowPressed = Color.FromArgb(220, 207, 8);
    public static readonly Color Info = Color.FromArgb(108, 180, 255);          // #6CB4FF
    public static readonly Color InfoSoft = Color.FromArgb(28, 44, 64);
    public static readonly Color Success = Color.FromArgb(103, 211, 145);
    public static readonly Color SuccessSoft = Color.FromArgb(26, 52, 38);
    public static readonly Color Warning = Color.FromArgb(232, 196, 106);
    public static readonly Color WarningSoft = Color.FromArgb(58, 48, 26);
    public static readonly Color Danger = Color.FromArgb(240, 122, 122);
    public static readonly Color DangerSoft = Color.FromArgb(64, 30, 35);
    public static readonly Color CloseHover = Color.FromArgb(196, 43, 28);      // Win11 关闭按钮悬停红
    public static readonly Color ClosePressed = Color.FromArgb(168, 36, 24);    // Win11 关闭按钮按下红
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

    private sealed class RoundedRegionBinding
    {
        public EventHandler? Handler;
    }

    private static readonly ConditionalWeakTable<Control, RoundedRegionBinding> RoundedRegionBindings = new();

    public static void ApplyControlRoundedRegion(Control control, int logicalRadius = 8)
    {
        void UpdateRegion()
        {
            if (control.IsDisposed || control.Width <= 0 || control.Height <= 0)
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

        var binding = RoundedRegionBindings.GetOrCreateValue(control);
        if (binding.Handler is { } existing)
        {
            control.Resize -= existing;
            control.HandleCreated -= existing;
        }

        EventHandler handler = (_, _) => UpdateRegion();
        binding.Handler = handler;
        control.Resize += handler;
        control.HandleCreated += handler;
        if (control.IsHandleCreated)
        {
            UpdateRegion();
        }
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

    public static void StyleComboBox(UiDropDown comboBox)
    {
        comboBox.BackColor = Field;
        comboBox.ForeColor = Text;
        comboBox.Margin = new Padding(0);
        comboBox.EnabledChanged += (_, _) => comboBox.Invalidate();
    }


    public static Button CreateExternalYellowButton(string text)
    {
        var button = CreateExternalLinkButton(text, CyberYellow, Color.Black);
        button.FlatAppearance.BorderColor = CyberYellow;
        button.FlatAppearance.MouseOverBackColor = CyberYellowHover;
        button.FlatAppearance.MouseDownBackColor = CyberYellowPressed;
        return button;
    }

    public static string FormatValue(object? value) => ValueFormatter.Format(value);
}
