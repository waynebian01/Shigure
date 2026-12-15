using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Core;

/// <summary>
/// Windows 11 Fluent 2 无边框圆角对话框基类：统一提供融合标题栏、拖拽移动、可选八向缩放与 1px 精致外框。
/// </summary>
public class UiFluentDialogForm : Form
{
    internal const int DialogTitleBarHeight = 42;

    private BorderlessFormChrome.EdgeHitTransparentScope? _edgeHitScope;
    private Panel? _titleBar;
    private Label? _titleLabel;
    private DialogCaptionButton? _maxButton;
    private bool _usesDwmRoundedCorners = true;
    private bool _allowDialogResize = true;
    private bool _allowDialogMaximize;
    private bool _chromeInstalled;

    protected UiFluentDialogForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateUiFont(9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected bool AllowDialogResize
    {
        get => _allowDialogResize;
        set => _allowDialogResize = value;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected bool AllowDialogMaximize
    {
        get => _allowDialogMaximize;
        set
        {
            _allowDialogMaximize = value;
            if (_maxButton is not null)
            {
                _maxButton.Visible = value;
                LayoutDialogTitleBar();
            }
        }
    }

    /// <summary>
    /// 在子类构建完内容控件后调用：自动将顶部 42px Fluent 2 标题栏装入窗体，并保持现有子控件完整填充下方区域。
    /// </summary>
    protected void InstallFluentChrome(bool resizable = true, bool allowMaximize = false)
    {
        if (_chromeInstalled)
        {
            return;
        }

        _chromeInstalled = true;
        _allowDialogResize = resizable;
        _allowDialogMaximize = allowMaximize;
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(1);

        var titleBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = DialogTitleBarHeight,
            BackColor = UiTheme.TitleBar,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        titleBar.Paint += (_, e) =>
        {
            if (titleBar.ClientSize.Width <= 0 || titleBar.ClientSize.Height <= 0)
            {
                return;
            }

            using var divider = new Pen(UiTheme.SettingsNavigationBorder, 1f);
            e.Graphics.DrawLine(divider, 0, titleBar.ClientSize.Height - 1, titleBar.ClientSize.Width, titleBar.ClientSize.Height - 1);
        };
        AttachTitleDrag(titleBar);

        var titleLabel = new Label
        {
            Text = Text,
            AutoSize = false,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = UiTheme.CreateUiFont(9.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };
        AttachTitleDrag(titleLabel);

        var closeButton = new DialogCaptionButton(DialogCaptionKind.Close);
        closeButton.Click += (_, _) =>
        {
            if (CancelButton is Button cancel && cancel.Enabled)
            {
                cancel.PerformClick();
            }
            else
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        var maxButton = new DialogCaptionButton(DialogCaptionKind.Maximize)
        {
            Visible = allowMaximize
        };
        maxButton.Click += (_, _) => ToggleDialogMaximize();

        titleBar.Controls.Add(titleLabel);
        titleBar.Controls.Add(maxButton);
        titleBar.Controls.Add(closeButton);
        titleBar.Tag = closeButton;
        titleBar.Resize += (_, _) => LayoutDialogTitleBar();

        _titleBar = titleBar;
        _titleLabel = titleLabel;
        _maxButton = maxButton;

        // Dock=Top 放在 Controls 末尾（Z-order 最底），让 Dock=Fill 的内容控件自动排在标题栏下方。
        Controls.Add(titleBar);
        titleBar.SendToBack();

        if (resizable)
        {
            _edgeHitScope = BorderlessFormChrome.InstallEdgeHitTransparent(this);
        }

        // 将初始高度补足标题栏高度，确保原有内容区域保持预期高度（含锁宽弹窗的 MaximumSize 适配）。
        if (ClientSize.Height > 0)
        {
            var extraH = UiTheme.Scale(this, DialogTitleBarHeight) + 2;
            var prevMax = MaximumSize;
            if (prevMax.Width > 0)
            {
                MaximumSize = new Size(prevMax.Width + 2, prevMax.Height);
            }

            ClientSize = new Size(ClientSize.Width + 2, ClientSize.Height + extraH);
            if (MinimumSize.Height > 0)
            {
                MinimumSize = new Size(MinimumSize.Width + (MinimumSize.Width > 0 ? 2 : 0), MinimumSize.Height + extraH);
            }
        }

        LayoutDialogTitleBar();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (_titleLabel is not null)
        {
            _titleLabel.Text = Text;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UiTheme.ApplyDarkTitleBar(this);
        _usesDwmRoundedCorners = UiTheme.ApplyRoundedCorners(this);
        if (_titleBar is not null)
        {
            _titleBar.Height = UiTheme.Scale(this, DialogTitleBarHeight);
            LayoutDialogTitleBar();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        LayoutDialogTitleBar();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!IsDisposed && IsHandleCreated)
        {
            var maximized = WindowState == FormWindowState.Maximized;
            var targetPadding = maximized ? Padding.Empty : new Padding(1);
            if (_chromeInstalled && Padding != targetPadding)
            {
                Padding = targetPadding;
            }

            if (_maxButton is not null)
            {
                _maxButton.Kind = maximized ? DialogCaptionKind.Restore : DialogCaptionKind.Maximize;
            }

            if (!_usesDwmRoundedCorners)
            {
                if (maximized)
                {
                    var prev = Region;
                    Region = null;
                    prev?.Dispose();
                }
                else
                {
                    UiTheme.ApplyFallbackRoundedCorners(this);
                }
            }

            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (WindowState == FormWindowState.Normal && ClientSize.Width > 2 && ClientSize.Height > 2)
        {
            using var pen = new Pen(UiTheme.SettingsNavigationBorder, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == BorderlessFormChrome.WmGetMinMaxInfo)
        {
            base.WndProc(ref m);
            BorderlessFormChrome.TryHandleGetMinMaxInfo(this, ref m);
            return;
        }

        if (m.Msg == BorderlessFormChrome.WmNcHitTest && _allowDialogResize)
        {
            base.WndProc(ref m);
            if (WindowState == FormWindowState.Normal)
            {
                BorderlessFormChrome.TryHandleNcHitTest(this, ref m);
            }

            return;
        }

        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _edgeHitScope?.Dispose();
            _edgeHitScope = null;
        }

        base.Dispose(disposing);
    }

    private void LayoutDialogTitleBar()
    {
        if (_titleBar is null || _titleLabel is null || _titleBar.Tag is not DialogCaptionButton closeButton)
        {
            return;
        }

        var w = _titleBar.ClientSize.Width;
        var h = _titleBar.ClientSize.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var btnW = UiTheme.Scale(this, 42);
        var btnH = Math.Max(1, h - 1);
        closeButton.SetBounds(w - btnW, 0, btnW, btnH);

        var rightLimit = closeButton.Left;
        if (_maxButton is not null)
        {
            _maxButton.Visible = _allowDialogMaximize;
            if (_allowDialogMaximize)
            {
                _maxButton.SetBounds(w - btnW * 2, 0, btnW, btnH);
                rightLimit = _maxButton.Left;
            }
        }

        var leftPad = UiTheme.Scale(this, 16);
        _titleLabel.SetBounds(leftPad, 0, Math.Max(0, rightLimit - leftPad - UiTheme.Scale(this, 8)), btnH);
    }

    private void AttachTitleDrag(Control control)
    {
        control.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (e.Clicks == 2 && _allowDialogMaximize)
            {
                ToggleDialogMaximize();
                return;
            }

            NativeMethods.ReleaseCapture();
            _ = NativeMethods.SendMessageW(Handle, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
        };
    }

    private void ToggleDialogMaximize()
    {
        WindowState = WindowState == FormWindowState.Maximized
            ? FormWindowState.Normal
            : FormWindowState.Maximized;
    }

    private enum DialogCaptionKind
    {
        Maximize,
        Restore,
        Close
    }

    private sealed class DialogCaptionButton : Control
    {
        private DialogCaptionKind _kind;
        private bool _hovered;
        private bool _pressed;

        public DialogCaptionButton(DialogCaptionKind kind)
        {
            _kind = kind;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            BackColor = UiTheme.TitleBar;
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DialogCaptionKind Kind
        {
            get => _kind;
            set
            {
                if (_kind == value) return;
                _kind = value;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bg = _kind == DialogCaptionKind.Close
                ? (_pressed ? Color.FromArgb(168, 36, 24) : _hovered ? UiTheme.CloseHover : UiTheme.TitleBar)
                : (_pressed ? UiTheme.Pressed : _hovered ? UiTheme.Hover : UiTheme.TitleBar);
            g.Clear(bg);

            var fg = _kind == DialogCaptionKind.Close && (_hovered || _pressed)
                ? Color.White
                : _hovered
                    ? UiTheme.Text
                    : UiTheme.Muted;
            var cx = ClientSize.Width / 2;
            var cy = ClientSize.Height / 2;
            var s = UiTheme.Scale(this, 10);
            var half = s / 2;
            using var pen = new Pen(fg, 1.2f);
            switch (_kind)
            {
                case DialogCaptionKind.Maximize:
                    g.DrawRectangle(pen, cx - half, cy - half, s, s);
                    break;
                case DialogCaptionKind.Restore:
                {
                    var offset = UiTheme.Scale(this, 2);
                    var box = s - offset;
                    g.DrawRectangle(pen, cx - half, cy - half + offset, box, box);
                    g.DrawLine(pen, cx - half + offset, cy - half, cx - half + offset + box, cy - half);
                    g.DrawLine(pen, cx - half + offset + box, cy - half, cx - half + offset + box, cy - half + box);
                    break;
                }
                case DialogCaptionKind.Close:
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                    g.DrawLine(pen, cx + half, cy - half, cx - half, cy + half);
                    break;
            }
        }
    }
}
