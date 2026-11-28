using System.Drawing.Drawing2D;

namespace Shigure;

/// <summary>带主题边框的单行输入框，内部文本仍使用原生编辑控件。</summary>
internal sealed class UiRoundedTextField : Panel
{
    internal TextBox Input { get; }

    internal UiRoundedTextField(TextBox input, Color? fillColor = null)
    {
        Input = input;
        BackColor = fillColor ?? UiTheme.Field;
        Margin = Padding.Empty;
        DoubleBuffered = true;
        UiTheme.StyleTextBox(input);
        input.BackColor = BackColor;
        input.EnabledChanged += (_, _) => input.BackColor = input.Enabled ? BackColor : UiTheme.SurfaceRaised;
        input.BorderStyle = BorderStyle.None;
        input.Margin = Padding.Empty;
        Controls.Add(input);
        input.GotFocus += (_, _) => Invalidate();
        input.LostFocus += (_, _) => Invalidate();
        input.FontChanged += (_, _) => LayoutInput();
        input.EnabledChanged += (_, _) => Invalidate();
        UiTheme.ApplyControlRoundedRegion(this, UiTheme.ControlCornerRadius);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInput();
    }

    private void LayoutInput()
    {
        var inset = UiTheme.Scale(this, 10);
        Input.SetBounds(inset, Math.Max(0, (ClientSize.Height - Input.PreferredHeight) / 2),
            Math.Max(0, ClientSize.Width - inset * 2), Input.PreferredHeight);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) Input.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        using var path = UiTheme.CreateRoundedRectanglePath(bounds, UiTheme.Scale(this, UiTheme.ControlCornerRadius));
        using var brush = new SolidBrush(Input.Enabled ? BackColor : UiTheme.SurfaceRaised);
        using var border = new Pen(Input.Focused ? UiTheme.Accent : UiTheme.Border);
        e.Graphics.FillPath(brush, path);
        e.Graphics.DrawPath(border, path);
    }
}
