namespace Core;

internal sealed class KeyRecordingForm : UiFluentDialogForm
{
    private readonly Label _recordArea;
    private readonly Button _saveButton;
    public string Hotkey { get; private set; }

    public KeyRecordingForm(string current)
    {
        Hotkey = KeySender.IsValidHotkey(current) ? current : string.Empty;
        Text = "录制按键";
        Font = UiTheme.CreateUiFont(9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        UiTheme.ConfigureResizableDialog(this, 520, 300, 420, 280);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3,
            BackColor = UiTheme.Surface
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(new Label
        {
            Text = "按下一个键或组合键，或在下方点击鼠标键。\n录制后点击保存；Esc 取消。",
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(0, 0, 0, 10)
        }, 0, 0);
        var recordCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            FillColor = UiTheme.Field,
            BorderColor = Hotkey.Length > 0 ? UiTheme.Accent : UiTheme.CardBorder,
            ColumnCount = 1,
            RowCount = 1,
            Padding = new Padding(8),
            Margin = new Padding(0, 4, 0, 4)
        };
        recordCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recordCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _recordArea = new Label
        {
            Text = Hotkey.Length == 0 ? "等待按键…" : Hotkey,
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ForeColor = Hotkey.Length == 0 ? UiTheme.Muted : UiTheme.Accent,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = UiTheme.CreateMonoFont(15F, FontStyle.Bold),
            TabStop = true
        };
        _recordArea.MouseDown += (_, e) =>
        {
            var key = e.Button switch
            {
                MouseButtons.Left => "LBUTTON", MouseButtons.Right => "RBUTTON",
                MouseButtons.Middle => "MBUTTON", MouseButtons.XButton1 => "XBUTTON1",
                MouseButtons.XButton2 => "XBUTTON2", _ => null
            };
            if (key is not null) Record(WithModifiers(key, ModifierKeys));
        };
        recordCard.Controls.Add(_recordArea, 0, 0);
        root.Controls.Add(recordCard, 0, 1);
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = new Padding(0, 12, 0, 0),
            BackColor = UiTheme.Surface
        };
        var cancel = UiTheme.CreateButton("取消", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(cancel, 88);
        cancel.Margin = new Padding(8, 0, 0, 0);
        cancel.DialogResult = DialogResult.Cancel;
        _saveButton = UiTheme.CreateButton("保存", UiTheme.ButtonKind.Primary);
        UiTheme.StyleActionButton(_saveButton, 88);
        _saveButton.Margin = Padding.Empty;
        _saveButton.Enabled = Hotkey.Length > 0;
        _saveButton.DialogResult = DialogResult.OK;
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_saveButton);
        root.Controls.Add(buttons, 0, 2);
        Controls.Add(root);
        AcceptButton = _saveButton;
        CancelButton = cancel;
        InstallFluentChrome(resizable: false, allowMaximize: false);
        Shown += (_, _) => _recordArea.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key == Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
        var name = KeyName(key);
        if (name is not null)
        {
            Record(WithModifiers(name, keyData));
            return true;
        }
        return key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin
            || base.ProcessCmdKey(ref msg, keyData);
    }

    private void Record(string hotkey)
    {
        Hotkey = hotkey;
        _recordArea.Text = hotkey;
        _recordArea.ForeColor = UiTheme.Accent;
        if (_recordArea.Parent is UiCardPanel card)
        {
            card.BorderColor = UiTheme.Accent;
            card.PulseHighlight();
        }
        _saveButton.Enabled = true;
    }

    internal static string WithModifiers(string name, Keys data)
        => (data.HasFlag(Keys.Control) ? "CTRL-" : "")
            + (data.HasFlag(Keys.Alt) ? "ALT-" : "")
            + (data.HasFlag(Keys.Shift) ? "SHIFT-" : "") + name;

    internal static string? KeyName(Keys key)
    {
        if (key is >= Keys.A and <= Keys.Z) return key.ToString();
        if (key is >= Keys.D0 and <= Keys.D9) return ((int)(key - Keys.D0)).ToString();
        if (key is >= Keys.NumPad0 and <= Keys.NumPad9) return $"NUMPAD{key - Keys.NumPad0}";
        var name = key switch
        {
            Keys.Oemcomma => ",", Keys.OemPeriod => ".", Keys.OemQuestion => "/",
            Keys.OemSemicolon => ";", Keys.OemQuotes => "'", Keys.OemOpenBrackets => "[",
            Keys.OemCloseBrackets => "]", Keys.Oemplus => "=", Keys.OemMinus => "-",
            Keys.Oemtilde => "`", Keys.OemBackslash or Keys.OemPipe => "\\",
            Keys.Decimal => "NUMPADDECIMAL", Keys.Add => "NUMPADPLUS", Keys.Subtract => "NUMPADMINUS",
            Keys.Multiply => "NUMPADMULTIPLY", Keys.Divide => "NUMPADDIVIDE",
            _ => key.ToString().ToUpperInvariant()
        };
        return KeySender.IsValidHotkey(name) ? name : null;
    }
}
