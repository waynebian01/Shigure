using System.Drawing.Drawing2D;

namespace Core;

internal enum UiToastKind
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>
/// 非阻塞 Fluent 轻提示（Toast）管理器：停靠在宿主容器右下角，支持自动消隐与点击关闭。
/// </summary>
internal sealed class UiToastHost : IDisposable
{
    private const int MaxVisibleToasts = 3;
    private readonly Control _host;
    private readonly List<ToastItemControl> _activeToasts = [];
    private bool _disposed;

    public UiToastHost(Control host)
    {
        _host = host;
        _host.Resize += OnHostResize;
    }

    public void Show(string message, UiToastKind kind = UiToastKind.Info, int durationMs = 3200)
    {
        if (_disposed || _host.IsDisposed || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (_host.InvokeRequired)
        {
            try
            {
                _host.BeginInvoke(() => Show(message, kind, durationMs));
            }
            catch (InvalidOperationException)
            {
                // 窗口关闭中忽略。
            }

            return;
        }

        while (_activeToasts.Count >= MaxVisibleToasts)
        {
            DismissToast(_activeToasts[0]);
        }

        var toast = new ToastItemControl(message.Trim(), kind, durationMs);
        toast.DismissRequested += (_, _) => DismissToast(toast);
        _activeToasts.Add(toast);
        _host.Controls.Add(toast);
        toast.BringToFront();
        LayoutToasts();
    }

    public void BringToFront()
    {
        if (_disposed || _host.IsDisposed || _activeToasts.Count == 0)
        {
            return;
        }

        foreach (var toast in _activeToasts)
        {
            if (!toast.IsDisposed)
            {
                toast.BringToFront();
            }
        }

        LayoutToasts();
    }

    private void DismissToast(ToastItemControl toast)
    {
        if (!_activeToasts.Remove(toast))
        {
            return;
        }

        if (!toast.IsDisposed)
        {
            _host.Controls.Remove(toast);
            toast.Dispose();
        }

        LayoutToasts();
    }

    private void OnHostResize(object? sender, EventArgs e) => LayoutToasts();

    private void LayoutToasts()
    {
        if (_disposed || _host.IsDisposed || _activeToasts.Count == 0)
        {
            return;
        }

        var marginRight = UiTheme.Scale(_host, 20);
        var marginBottom = UiTheme.Scale(_host, 20);
        var marginTop = UiTheme.Scale(_host, 12);
        var gap = UiTheme.Scale(_host, 8);
        var maxWidth = Math.Clamp(_host.ClientSize.Width - marginRight * 2, UiTheme.Scale(_host, 220), UiTheme.Scale(_host, 380));

        var hasSaveAnchor = TryResolveSaveAnchor(out var saveCenterX, out var saveAnchorTop);
        var bottom = hasSaveAnchor
            ? Math.Max(marginTop + UiTheme.Scale(_host, 42), saveAnchorTop - UiTheme.Scale(_host, 10))
            : _host.ClientSize.Height - marginBottom;

        for (var i = _activeToasts.Count - 1; i >= 0; i--)
        {
            var toast = _activeToasts[i];
            var size = toast.ComputeSize(maxWidth);
            var maxX = Math.Max(marginRight, _host.ClientSize.Width - marginRight - size.Width);
            var x = hasSaveAnchor
                ? Math.Clamp(saveCenterX - size.Width / 2, marginRight, maxX)
                : maxX;
            var y = Math.Max(marginTop, bottom - size.Height);
            toast.SetBounds(x, y, size.Width, size.Height);
            toast.BringToFront();
            bottom = y - gap;
        }
    }

    private bool TryResolveSaveAnchor(out int centerX, out int anchorTop)
    {
        centerX = 0;
        anchorTop = 0;
        if (!_host.IsHandleCreated)
        {
            return false;
        }

        var saveButton = FindVisibleSaveButton(_host);
        if (saveButton is null || !saveButton.IsHandleCreated || saveButton.Parent is null)
        {
            return false;
        }

        var buttonLocation = _host.PointToClient(saveButton.Parent.PointToScreen(saveButton.Location));
        centerX = buttonLocation.X + saveButton.Width / 2;
        anchorTop = buttonLocation.Y;

        // 若保存按钮位于底部操作栏卡片内，则以底栏卡片顶边为锚点，避免提示气泡压住按钮或底栏边框。
        var maxFooterCardHeight = UiTheme.Scale(_host, 96);
        for (var parent = saveButton.Parent; parent is not null && !ReferenceEquals(parent, _host); parent = parent.Parent)
        {
            if (parent is UiCardPanel && parent.Height <= maxFooterCardHeight && parent.Parent is not null)
            {
                var cardTop = _host.PointToClient(parent.Parent.PointToScreen(parent.Location)).Y;
                anchorTop = Math.Min(anchorTop, cardTop);
                break;
            }
        }

        return anchorTop > 0;
    }

    private static Button? FindVisibleSaveButton(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (!child.Visible || child is ToastItemControl)
            {
                continue;
            }

            if (child is Button button && string.Equals(button.Text, "保存", StringComparison.Ordinal))
            {
                return button;
            }

            if (child.HasChildren)
            {
                var nested = FindVisibleSaveButton(child);
                if (nested is not null)
                {
                    return nested;
                }
            }
        }

        return null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _host.Resize -= OnHostResize;
        foreach (var toast in _activeToasts.ToArray())
        {
            DismissToast(toast);
        }
    }

    private sealed class ToastItemControl : Control
    {
        private readonly string _message;
        private readonly UiToastKind _kind;
        private readonly System.Windows.Forms.Timer _dismissTimer;
        private bool _hovered;

        public event EventHandler? DismissRequested;

        public ToastItemControl(string message, UiToastKind kind, int durationMs)
        {
            _message = message;
            _kind = kind;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
            Font = UiTheme.CreateUiFont(9F);
            ForeColor = UiTheme.Text;
            BackColor = UiTheme.SurfaceRaised;
            Cursor = Cursors.Hand;

            _dismissTimer = new System.Windows.Forms.Timer
            {
                Interval = Math.Max(1200, durationMs)
            };
            _dismissTimer.Tick += (_, _) =>
            {
                if (_hovered)
                {
                    return;
                }

                _dismissTimer.Stop();
                DismissRequested?.Invoke(this, EventArgs.Empty);
            };
            _dismissTimer.Start();
        }

        public Size ComputeSize(int maxWidth)
        {
            var padLeft = UiTheme.Scale(this, 18);
            var padRight = UiTheme.Scale(this, 30);
            var padV = UiTheme.Scale(this, 11);
            var textMaxWidth = Math.Max(100, maxWidth - padLeft - padRight);
            var measured = TextRenderer.MeasureText(
                _message,
                Font,
                new Size(textMaxWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
            var width = Math.Clamp(measured.Width + padLeft + padRight + 4, UiTheme.Scale(this, 190), maxWidth);
            var height = Math.Max(UiTheme.Scale(this, 42), measured.Height + padV * 2);
            return new Size(width, height);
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
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            _dismissTimer.Stop();
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 2 && Height > 2)
            {
                using var path = UiTheme.CreateRoundedRectanglePath(
                    new Rectangle(0, 0, Width, Height),
                    UiTheme.Scale(this, 10));
                var previous = Region;
                Region = new Region(path);
                previous?.Dispose();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var accent = _kind switch
            {
                UiToastKind.Success => UiTheme.Success,
                UiToastKind.Warning => UiTheme.Warning,
                UiToastKind.Error => UiTheme.Danger,
                _ => UiTheme.Accent
            };

            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var radius = UiTheme.Scale(this, 10);
            using (var path = UiTheme.CreateRoundedRectanglePath(bounds, radius))
            using (var fill = new SolidBrush(_hovered ? Color.FromArgb(46, 48, 54) : Color.FromArgb(42, 44, 49)))
            using (var border = new Pen(Color.FromArgb(95, accent), 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }

            // 左侧圆角语义色指示条
            var barW = UiTheme.Scale(this, 3);
            var barMarginV = UiTheme.Scale(this, 9);
            var barRect = new Rectangle(
                UiTheme.Scale(this, 8),
                barMarginV,
                barW,
                Math.Max(8, Height - barMarginV * 2));
            using (var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2)))
            using (var barBrush = new SolidBrush(accent))
            {
                g.FillPath(barBrush, barPath);
            }

            var textLeft = UiTheme.Scale(this, 18);
            var closeZone = UiTheme.Scale(this, 26);
            var textRect = new Rectangle(
                textLeft,
                UiTheme.Scale(this, 8),
                Math.Max(0, Width - textLeft - closeZone),
                Math.Max(0, Height - UiTheme.Scale(this, 16)));
            TextRenderer.DrawText(
                g,
                _message,
                Font,
                textRect,
                UiTheme.Text,
                TextFormatFlags.Left
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.WordBreak
                | TextFormatFlags.TextBoxControl
                | TextFormatFlags.NoPrefix);

            // 右上微弱关闭“×”
            var xSize = UiTheme.Scale(this, 8);
            var xRight = Width - UiTheme.Scale(this, 10);
            var xTop = (Height - xSize) / 2;
            using var closePen = new Pen(_hovered ? UiTheme.Text : UiTheme.Muted, 1.3f);
            g.DrawLine(closePen, xRight - xSize, xTop, xRight, xTop + xSize);
            g.DrawLine(closePen, xRight, xTop, xRight - xSize, xTop + xSize);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _dismissTimer.Stop();
                _dismissTimer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
