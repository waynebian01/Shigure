using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 2 ContentDialog：统一替代系统原生 MessageBox.Show，提供一致的深色圆角提示与确认体验。
/// </summary>
internal static class UiContentDialog
{
    public static DialogResult Show(
        string? text,
        string? caption = null,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
        => Show(owner: null, text, caption, buttons, icon, defaultButton);

    public static DialogResult Show(
        IWin32Window? owner,
        string? text,
        string? caption = null,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
    {
        var resolvedOwner = owner ?? Form.ActiveForm;
        using var dialog = new ContentDialogForm(
            text ?? string.Empty,
            string.IsNullOrWhiteSpace(caption) ? AppInfo.AppName : caption,
            buttons,
            icon,
            defaultButton,
            resolvedOwner is not null);
        return resolvedOwner is not null
            ? dialog.ShowDialog(resolvedOwner)
            : dialog.ShowDialog();
    }

    private sealed class ContentDialogForm : UiFluentDialogForm
    {
        private readonly string _copyPayload;

        public ContentDialogForm(
            string message,
            string title,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton,
            bool hasOwner)
        {
            _copyPayload = $"{title}{Environment.NewLine}{Environment.NewLine}{message}";
            Text = title;
            ShowInTaskbar = !hasOwner;
            TopMost = !hasOwner;
            StartPosition = hasOwner ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            BackColor = UiTheme.SurfaceRaised;

            var accent = ResolveAccent(icon);
            var isDestructive = buttons is MessageBoxButtons.YesNo or MessageBoxButtons.OKCancel
                && (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Error)
                && (message.Contains("删除", StringComparison.Ordinal) || message.Contains("丢弃", StringComparison.Ordinal));

            var dialogWidth = 460;
            var bodyPad = 24;
            var iconColWidth = icon == MessageBoxIcon.None ? 0 : 40;
            var textMaxWidth = dialogWidth - bodyPad * 2 - iconColWidth;

            var bodyFont = UiTheme.CreateUiFont(9.5F);
            var measured = TextRenderer.MeasureText(
                string.IsNullOrEmpty(message) ? " " : message,
                bodyFont,
                new Size(textMaxWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            var useScrollableBody = measured.Height > 260;
            var bodyHeight = useScrollableBody ? 260 : Math.Clamp(measured.Height + 10, 32, 260);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.SurfaceRaised,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));

            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.SurfaceRaised,
                ColumnCount = icon == MessageBoxIcon.None ? 1 : 2,
                RowCount = 1,
                Padding = new Padding(bodyPad, 18, bodyPad, 18),
                Margin = Padding.Empty
            };
            if (icon != MessageBoxIcon.None)
            {
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, iconColWidth));
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                body.Controls.Add(new SemanticIconGlyph(icon, accent)
                {
                    Size = new Size(28, 28),
                    Margin = new Padding(0, 2, 12, 0),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left
                }, 0, 0);
            }
            else
            {
                body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            }
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Control bodyTextControl;
            if (useScrollableBody)
            {
                bodyTextControl = new UiThemedTextBox
                {
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    BorderStyle = BorderStyle.None,
                    ScrollBars = ScrollBars.Vertical,
                    BackColor = UiTheme.SurfaceRaised,
                    ForeColor = UiTheme.Text,
                    Font = bodyFont,
                    Text = message.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal),
                    TabStop = false,
                    Margin = Padding.Empty
                };
            }
            else
            {
                bodyTextControl = new Label
                {
                    Dock = DockStyle.Fill,
                    ForeColor = UiTheme.Text,
                    BackColor = Color.Transparent,
                    Font = bodyFont,
                    Text = message,
                    TextAlign = ContentAlignment.TopLeft,
                    UseMnemonic = false,
                    Margin = Padding.Empty
                };
            }

            body.Controls.Add(bodyTextControl, icon == MessageBoxIcon.None ? 0 : 1, 0);
            root.Controls.Add(body, 0, 0);

            root.Controls.Add(new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.Divider,
                Margin = Padding.Empty
            }, 0, 1);

            var footer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.Background,
                Padding = new Padding(20, 12, 20, 12),
                Margin = Padding.Empty
            };
            var buttonFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = UiTheme.Background,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            AddButtons(buttonFlow, buttons, isDestructive, defaultButton);
            footer.Controls.Add(buttonFlow);
            root.Controls.Add(footer, 0, 2);

            Controls.Add(root);
            ClientSize = new Size(dialogWidth, bodyHeight + 36 + 65);
            InstallFluentChrome(resizable: useScrollableBody, allowMaximize: false);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.C))
            {
                try
                {
                    Clipboard.SetText(_copyPayload);
                }
                catch
                {
                    // 忽略剪贴板占用异常。
                }

                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void AddButtons(FlowLayoutPanel host, MessageBoxButtons buttons, bool destructivePrimary, MessageBoxDefaultButton defaultButton)
        {
            Button CreateDialogButton(string text, UiTheme.ButtonKind kind, DialogResult result, bool isAccept = false, bool isCancel = false)
            {
                var button = UiTheme.CreateButton(text, kind);
                UiTheme.StyleActionButton(button, 96);
                button.Margin = new Padding(8, 0, 0, 0);
                button.Click += (_, _) =>
                {
                    DialogResult = result;
                    Close();
                };
                if (isAccept) AcceptButton = button;
                if (isCancel) CancelButton = button;
                return button;
            }

            var defaultSecond = defaultButton == MessageBoxDefaultButton.Button2;
            // FlowDirection = RightToLeft：先加入的按钮显示在最右侧。
            switch (buttons)
            {
                case MessageBoxButtons.OKCancel:
                    host.Controls.Add(CreateDialogButton("取消", UiTheme.ButtonKind.Secondary, DialogResult.Cancel, isAccept: defaultSecond, isCancel: true));
                    host.Controls.Add(CreateDialogButton("确定", destructivePrimary ? UiTheme.ButtonKind.Danger : UiTheme.ButtonKind.Primary, DialogResult.OK, isAccept: !defaultSecond));
                    break;
                case MessageBoxButtons.YesNo:
                    host.Controls.Add(CreateDialogButton("否", UiTheme.ButtonKind.Secondary, DialogResult.No, isAccept: defaultSecond, isCancel: true));
                    host.Controls.Add(CreateDialogButton("是", destructivePrimary ? UiTheme.ButtonKind.Danger : UiTheme.ButtonKind.Primary, DialogResult.Yes, isAccept: !defaultSecond));
                    break;
                case MessageBoxButtons.YesNoCancel:
                    host.Controls.Add(CreateDialogButton("取消", UiTheme.ButtonKind.Secondary, DialogResult.Cancel, isCancel: true));
                    host.Controls.Add(CreateDialogButton("否", UiTheme.ButtonKind.Secondary, DialogResult.No, isAccept: defaultSecond));
                    host.Controls.Add(CreateDialogButton("是", UiTheme.ButtonKind.Primary, DialogResult.Yes, isAccept: !defaultSecond));
                    break;
                default:
                    host.Controls.Add(CreateDialogButton("确定", UiTheme.ButtonKind.Primary, DialogResult.OK, isAccept: true, isCancel: true));
                    break;
            }
        }

        private static Color ResolveAccent(MessageBoxIcon icon) => icon switch
        {
            MessageBoxIcon.Error => UiTheme.Danger,
            MessageBoxIcon.Warning => UiTheme.Warning,
            MessageBoxIcon.Question => UiTheme.Accent,
            MessageBoxIcon.Information => UiTheme.Info,
            _ => UiTheme.Accent
        };

        private sealed class SemanticIconGlyph : Control
        {
            private readonly MessageBoxIcon _icon;
            private readonly Color _accent;

            public SemanticIconGlyph(MessageBoxIcon icon, Color accent)
            {
                _icon = icon;
                _accent = accent;
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint
                    | ControlStyles.SupportsTransparentBackColor,
                    true);
                BackColor = Color.Transparent;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                using (var bg = new SolidBrush(Color.FromArgb(36, _accent)))
                using (var border = new Pen(Color.FromArgb(140, _accent), 1.25f))
                {
                    g.FillEllipse(bg, rect);
                    g.DrawEllipse(border, rect);
                }

                var symbol = _icon switch
                {
                    MessageBoxIcon.Error => "×",
                    MessageBoxIcon.Warning => "!",
                    MessageBoxIcon.Question => "?",
                    _ => "i"
                };
                using var font = UiTheme.CreateUiFont(11F, FontStyle.Bold);
                TextRenderer.DrawText(
                    g,
                    symbol,
                    font,
                    ClientRectangle,
                    _accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }
    }
}
