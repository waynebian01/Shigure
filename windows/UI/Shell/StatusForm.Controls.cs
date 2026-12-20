using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Core;

public sealed partial class StatusForm
{
    private sealed class AboutScaleIcon : Control
    {
        public AboutScaleIcon()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.UserPaint,
                true);
            BackColor = Color.Transparent;
            Size = new Size(AboutScaleIconSize, AboutScaleIconSize);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var w = Math.Max(1, Width - 1);
            var h = Math.Max(1, Height - 1);
            using var pen = new Pen(UiTheme.Accent, 1.4F)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            var fulcrum = new PointF(w * 0.50F, h * 0.18F);
            var leftHang = new PointF(w * 0.20F, h * 0.22F);
            var rightHang = new PointF(w * 0.80F, h * 0.22F);
            graphics.DrawLine(pen, leftHang, fulcrum);
            graphics.DrawLine(pen, fulcrum, rightHang);
            graphics.DrawLine(pen, fulcrum, new PointF(w * 0.50F, h * 0.78F));
            graphics.DrawLine(pen, new PointF(w * 0.32F, h * 0.88F), new PointF(w * 0.68F, h * 0.88F));

            DrawPan(graphics, pen, leftHang, w * 0.18F, h * 0.42F);
            DrawPan(graphics, pen, rightHang, w * 0.18F, h * 0.42F);
        }

        private static void DrawPan(Graphics graphics, Pen pen, PointF hang, float panHalfWidth, float panHeight)
        {
            var panTop = hang.Y + panHeight * 0.28F;
            var panBottom = hang.Y + panHeight;
            graphics.DrawLine(pen, hang, new PointF(hang.X, panTop));
            graphics.DrawLines(pen, [
                new PointF(hang.X - panHalfWidth, panTop),
                new PointF(hang.X, panBottom),
                new PointF(hang.X + panHalfWidth, panTop)]);
        }
    }

    private sealed class AboutLogoBox : Control
    {
        private readonly Bitmap? _logo;
        private readonly int _logoSize;
        private readonly float _opacity;

        public AboutLogoBox(string resourceName, int logoSize, float opacity)
        {
            _logoSize = logoSize;
            _opacity = Math.Clamp(opacity, 0F, 1F);
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.UserPaint,
                true);
            BackColor = UiTheme.SurfaceRaised;
            ResizeRedraw = true;

            using var stream = typeof(StatusForm).Assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                return;
            }

            using var image = Image.FromStream(stream);
            _logo = new Bitmap(image);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_logo is null || ClientSize.Width <= 1 || ClientSize.Height <= 1)
            {
                return;
            }

            var size = Math.Min(_logoSize, Math.Min(ClientSize.Width, ClientSize.Height));
            var bounds = new Rectangle(
                Math.Max(0, (ClientSize.Width - size) / 2),
                Math.Max(0, (ClientSize.Height - size) / 2),
                size,
                size);

            using var attributes = new ImageAttributes();
            attributes.SetColorKey(Color.Black, Color.FromArgb(24, 24, 24));
            var colorMatrix = new ColorMatrix
            {
                Matrix33 = _opacity
            };
            attributes.SetColorMatrix(
                colorMatrix,
                ColorMatrixFlag.Default,
                ColorAdjustType.Bitmap);

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.DrawImage(
                _logo,
                bounds,
                0,
                0,
                _logo.Width,
                _logo.Height,
                GraphicsUnit.Pixel,
                attributes);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _logo?.Dispose();
            }

            base.Dispose(disposing);
        }
    }


    private sealed class SettingsNavButton : UiButton
    {
        private bool _hovered;
        private bool _pressed;
        private bool _isSelected;
        private bool _isDirty;
        private bool _isCompact;

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string IconName { get; set; } = string.Empty;

        public SettingsNavButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = UiTheme.SettingsNavigation;
            ForeColor = UiTheme.Muted;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
                true);
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                Invalidate();
            }
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsDirty
        {
            get => _isDirty;
            set
            {
                if (_isDirty == value)
                {
                    return;
                }

                _isDirty = value;
                Invalidate();
            }
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsCompact
        {
            get => _isCompact;
            set
            {
                if (_isCompact == value)
                {
                    return;
                }

                _isCompact = value;
                Invalidate();
            }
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
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            _pressed = false;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var graphics = pevent.Graphics;
            graphics.Clear(UiTheme.SettingsNavigation);
            var scale = Math.Max(1f, DeviceDpi / 96f);
            var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var oldSmoothingMode = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var backgroundColor = _isSelected
                ? (_pressed ? Color.FromArgb(39, 42, 48) : _hovered ? Color.FromArgb(48, 52, 60) : Color.FromArgb(41, 44, 51))
                : _pressed
                    ? UiTheme.Pressed
                    : _hovered
                        ? Color.FromArgb(35, 37, 42)
                        : UiTheme.SettingsNavigation;
            using (var path = UiTheme.CreateRoundedRectanglePath(bounds, Math.Max(6, (int)Math.Round(6 * scale))))
            using (var background = new SolidBrush(backgroundColor))
            {
                graphics.FillPath(background, path);
                if (_isSelected)
                {
                    // WinUI 3 标志性短圆角垂直指示条
                    var barW = Math.Max(3, (int)Math.Round(3 * scale));
                    var barH = Math.Max(14, (int)Math.Round(16 * scale));
                    var barRect = new Rectangle(
                        Math.Max(1, (int)Math.Round(2 * scale)),
                        (Height - barH) / 2,
                        barW,
                        barH);
                    using var barPath = UiTheme.CreateRoundedRectanglePath(barRect, Math.Max(1, barW / 2));
                    using var indicator = new SolidBrush(UiTheme.Accent);
                    graphics.FillPath(indicator, barPath);
                }
            }

            graphics.SmoothingMode = oldSmoothingMode;

            var iconSize = Math.Max(16, (int)Math.Round(18 * scale));
            var iconLeft = _isCompact
                ? (Width - iconSize) / 2
                : (int)Math.Round(14 * scale);
            var dirtyReserve = _isDirty
                ? (int)Math.Round(NavItemDirtyReserve * scale)
                : (int)Math.Round(6 * scale);
            var itemColor = _isSelected ? UiTheme.Accent : _hovered ? UiTheme.Text : UiTheme.Muted;
            UiIconCatalog.Draw(graphics, IconName,
                new Rectangle(iconLeft, (Height - iconSize) / 2, iconSize, iconSize), itemColor);
            if (!_isCompact)
            {
                var textLeft = iconLeft + iconSize + (int)Math.Round(12 * scale);
                var textBounds = new Rectangle(
                    textLeft,
                    0,
                    Math.Max(0, Width - textLeft - dirtyReserve),
                    Height);
                TextRenderer.DrawText(
                    graphics,
                    Text,
                    Font,
                    textBounds,
                    _isSelected || _hovered ? UiTheme.Text : UiTheme.Muted,
                    TextFormatFlags.Left
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.EndEllipsis);
            }

            if (_isDirty)
            {
                var dotSize = Math.Max(5, (int)Math.Round(6 * scale));
                var reserveLeft = Width - dirtyReserve;
                var dotLeft = _isCompact
                    ? Width - dotSize - Math.Max(6, (int)Math.Round(7 * scale))
                    : reserveLeft + (dirtyReserve - dotSize) / 2;
                using var warning = new SolidBrush(UiTheme.Warning);
                graphics.FillEllipse(
                    warning,
                    Math.Max(0, Math.Min(dotLeft, Width - dotSize)),
                    _isCompact ? Math.Max(5, (int)Math.Round(5 * scale)) : (Height - dotSize) / 2,
                    dotSize,
                    dotSize);
            }

            if (Focused && ShowFocusCues)
            {
                var focusBounds = Rectangle.Inflate(bounds, -(int)Math.Round(2 * scale), -(int)Math.Round(2 * scale));
                using var focusPath = UiTheme.CreateRoundedRectanglePath(focusBounds, Math.Max(5, (int)Math.Round(6 * scale)));
                using var focusPen = new Pen(UiTheme.Accent, 1f);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.DrawPath(focusPen, focusPath);
            }
        }
    }
}
