using System.Drawing;

namespace Core;

public sealed partial class MainForm
{
    private sealed class RotatableLabel : Label
    {
        private string _displayText = string.Empty;
        private bool _rotated;
        private bool _suppressBaseText;

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Rotated
        {
            get => _rotated;
            set
            {
                if (_rotated == value)
                {
                    return;
                }

                _rotated = value;
                var size = Size;
                Size = new Size(size.Height, size.Width);
                base.Text = value ? string.Empty : _displayText;
                Invalidate();
            }
        }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : _displayText;
            set
            {
                _displayText = value ?? string.Empty;
                base.Text = _rotated ? string.Empty : _displayText;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!_rotated)
            {
                base.OnPaint(e);
                return;
            }

            _suppressBaseText = true;
            try
            {
                base.OnPaint(e);
            }
            finally
            {
                _suppressBaseText = false;
            }

            if (string.IsNullOrEmpty(_displayText))
            {
                return;
            }
            DrawRotatedText(e.Graphics, ClientRectangle, _displayText, Font, ForeColor);
        }
    }

    private sealed class TopBarIconButton : UiButton
    {
        private string _iconName = string.Empty;
        private bool _suppressBaseText;

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string IconName
        {
            get => _iconName;
            set
            {
                var next = value ?? string.Empty;
                if (string.Equals(_iconName, next, StringComparison.Ordinal))
                {
                    return;
                }

                _iconName = next;
                Invalidate();
            }
        }

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : base.Text;
            set => base.Text = string.Empty;
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            _suppressBaseText = true;
            try
            {
                base.OnPaint(pevent);
            }
            finally
            {
                _suppressBaseText = false;
            }

            if (string.IsNullOrEmpty(_iconName) || ClientSize.Width <= 1 || ClientSize.Height <= 1)
            {
                return;
            }

            var scale = Math.Max(1f, DeviceDpi / 96f);
            var iconSize = Math.Max(14, (int)Math.Round(16 * scale));
            iconSize = Math.Min(iconSize, Math.Min(ClientSize.Width, ClientSize.Height) - 8);
            if (iconSize <= 0)
            {
                return;
            }

            UiIconCatalog.Draw(
                pevent.Graphics,
                _iconName,
                new Rectangle(
                    (ClientSize.Width - iconSize) / 2,
                    (ClientSize.Height - iconSize) / 2,
                    iconSize,
                    iconSize),
                ForeColor);
        }
    }

    private sealed class StackedTextButton : UiButton
    {
        private string _displayText = string.Empty;
        private bool _suppressBaseText;

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public override string Text
        {
            get => _suppressBaseText ? string.Empty : _displayText;
            set
            {
                _displayText = value ?? string.Empty;
                base.Text = string.Empty;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            _suppressBaseText = true;
            try
            {
                base.OnPaint(pevent);
            }
            finally
            {
                _suppressBaseText = false;
            }

            var lines = _displayText.Replace("\r", string.Empty).Split('\n');
            if (lines.Length == 0)
            {
                return;
            }

            var flags = TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix;
            var lineHeight = TextRenderer.MeasureText(
                pevent.Graphics,
                "开",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding).Height;
            var totalHeight = lineHeight * lines.Length;
            var top = Math.Max(0, (ClientSize.Height - totalHeight) / 2);
            for (var index = 0; index < lines.Length; index++)
            {
                var lineBounds = new Rectangle(0, top + (index * lineHeight), ClientSize.Width, lineHeight);
                TextRenderer.DrawText(pevent.Graphics, lines[index], Font, lineBounds, ForeColor, flags);
            }
        }
    }

    private static void DrawRotatedText(
        Graphics graphics,
        Rectangle bounds,
        string text,
        Font font,
        Color color)
    {
        var state = graphics.Save();
        try
        {
            graphics.TranslateTransform(bounds.Left + bounds.Width / 2F, bounds.Top + bounds.Height / 2F);
            graphics.RotateTransform(90F);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            graphics.DrawString(
                text,
                font,
                brush,
                new RectangleF(-bounds.Height / 2F, -bounds.Width / 2F, bounds.Height, bounds.Width),
                format);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    private sealed record ModuleSelectionOption(string? ModuleId, string Text)
    {
        public static readonly ModuleSelectionOption Auto = new(null, "自动选择（最匹配）");

        public override string ToString()
        {
            return Text;
        }
    }

    private sealed record DefaultFilterOption(string Text, int? Value)
    {
        public override string ToString() => Text;
    }

    private sealed record DefaultPartyTypeOption(string Text, string? Value)
    {
        public override string ToString() => Text;
    }

    private sealed record DefaultModuleOption(string? ModuleId, string Text)
    {
        public static readonly DefaultModuleOption Empty = new(null, "暂无符合筛选的模块");

        public override string ToString() => Text;
    }

}
