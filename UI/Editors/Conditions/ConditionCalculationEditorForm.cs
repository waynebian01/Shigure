using System.Globalization;

namespace Core;

/// <summary>比较值的递归数值表达式编辑器；无法表示的旧公式保留为原文。</summary>
internal sealed class ConditionCalculationEditorForm : UiFluentDialogForm
{
    private enum Kind { Constant, Field, Calculation, Max, Min, Integer, Ceiling, Raw }

    private sealed class Node
    {
        public Kind Kind;
        public string Value = "0";
        public string Operator = "+";
        public Node? Left;
        public Node? Right;
        public Node Copy() => new() { Kind = Kind, Value = Value, Operator = Operator, Left = Left, Right = Right };
    }

    private readonly IReadOnlyList<ConditionField> _fields;
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly Panel _content = new() { BackColor = UiTheme.Surface };
    private readonly Label _preview = new() { Dock = DockStyle.Fill, ForeColor = UiTheme.Muted, AutoEllipsis = true };
    private Node _root;
    private bool _rendering;
    private bool _pending;
    internal string Expression { get; private set; } = "";

    internal ConditionCalculationEditorForm(IReadOnlyList<ConditionField> fields, string? current, string kind)
    {
        _fields = fields.Where(field => field.Type is ConditionFieldType.Int or ConditionFieldType.Number or ConditionFieldType.Bool)
            .Where(field => !BuiltinConditionFields.IsRuleSetting(field.Name)
                && !SpellIdConditionFields.Contains(field.Name) && !ItemIdConditionFields.Contains(field.Name)
                && field.Name is not (BuiltinConditionFields.SoundRecognition or "state.声音识别"))
            .DistinctBy(field => field.Name, StringComparer.Ordinal).ToArray();
        if (ConditionCalculation.TryUnwrap(current, out var formula))
            _root = ParseOrRaw(formula);
        else
        {
            var operand = OperandFromCurrent(current);
            _root = new Node { Kind = ParseKind(kind), Left = operand, Right = new Node() };
        }
        Text = "编辑计算";
        Font = new Font("Microsoft YaHei UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        UiTheme.ConfigureResizableDialog(this, 900, 680, 700, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12),
            ColumnCount = 1, RowCount = 3, BackColor = UiTheme.Surface };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        Controls.Add(root);
        _scroll.BackColor = UiTheme.Surface;
        _scroll.Controls.Add(_content);
        root.Controls.Add(_scroll, 0, 0);
        root.Controls.Add(_preview, 0, 1);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false, BackColor = UiTheme.Surface };
        var ok = UiTheme.CreateButton("确定", UiTheme.ButtonKind.Primary);
        var cancel = UiTheme.CreateButton("取消", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(ok, 84);
        UiTheme.StyleActionButton(cancel, 84);
        ok.Click += (_, _) =>
        {
            if (!TryBuild(_root, out var text, out var error))
            {
                UiContentDialog.Show(this, error, "计算表达式", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!FormulaEvaluator.TryValidateSyntax(text, out var syntaxError))
            {
                UiContentDialog.Show(this, syntaxError, "计算表达式", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Expression = text;
            DialogResult = DialogResult.OK;
        };
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        actions.Controls.Add(ok); actions.Controls.Add(cancel);
        root.Controls.Add(actions, 0, 2);
        AcceptButton = ok; CancelButton = cancel;
        _preview.Font = UiTheme.CreateMonoFont(8.75F);
        InstallFluentChrome(resizable: true, allowMaximize: true);
        RenderTree();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UiTheme.ApplyDarkTitleBar(this); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); RenderTree(); _scroll.AutoScrollPosition = Point.Empty; }

    private Node OperandFromCurrent(string? current)
    {
        var value = current?.Trim() ?? "";
        if (ConditionOperand.TryReference(value, out var reference)) return new Node { Kind = Kind.Field, Value = reference };
        if (ConditionOperand.TryNumber(value, out _)) return new Node { Value = value };
        if (value is "true" or "false") return new Node { Value = value == "true" ? "1" : "0" };
        if (_fields.Any(field => field.Name == value)) return new Node { Kind = Kind.Field, Value = value };
        return new Node();
    }

    private static Kind ParseKind(string name) => name switch
    {
        "最大值" => Kind.Max, "最小值" => Kind.Min, "取整" => Kind.Integer,
        "向上取整" => Kind.Ceiling, _ => Kind.Calculation
    };

    private static readonly string[] KindNames = ["常数", "字段", "计算", "最大值", "最小值", "取整", "向上取整", "原始公式"];
    private int S(int value) => UiTheme.Scale(this, value);
    private static bool IsGroup(Kind kind) => kind is Kind.Calculation or Kind.Max or Kind.Min or Kind.Integer or Kind.Ceiling;
    private static bool IsBinary(Kind kind) => kind is Kind.Calculation or Kind.Max or Kind.Min;

    private void RenderTree()
    {
        if (_rendering || IsDisposed) return;
        _rendering = true;
        var pos = _scroll.AutoScrollPosition;
        using var redraw = new UiRedrawScope(_scroll);
        _scroll.SuspendLayout(); _content.SuspendLayout();
        try
        {
            foreach (var child in _content.Controls.Cast<Control>().ToArray()) child.Dispose();
            _content.Controls.Clear();
            var y = S(8);
            var width = S(650);
            Draw(_root, 0, "如果：", ref y);
            _content.Size = new Size(width + S(16), y + S(10));
            UpdatePreview();

            void Draw(Node node, int depth, string label, ref int top)
            {
                var x = S(12 + 38 * depth);
                var row = new Panel { Location = new Point(x, top), Size = new Size(S(650), S(38)), BackColor = UiTheme.Surface };
                _content.Controls.Add(row);
                width = Math.Max(width, row.Right);
                row.Controls.Add(new Label { Text = label, ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft,
                    Bounds = new Rectangle(0, 0, S(54), S(36)) });
                var selector = new UiDropDown { Name = "CalculationNodeKind", AccessibleName = label + "类型",
                    Bounds = new Rectangle(S(54), 0, S(190), S(36)) };
                UiTheme.StyleComboBox(selector);
                UiTheme.ApplyControlRoundedRegion(selector, UiTheme.ControlCornerRadius);
                foreach (var item in KindNames) selector.Items.Add(item);
                selector.SelectedIndex = (int)node.Kind;
                selector.SelectedIndexChanged += (_, _) =>
                {
                    var next = (Kind)selector.SelectedIndex;
                    var wasGroup = IsGroup(node.Kind);
                    if (IsGroup(next) && !wasGroup)
                    {
                        node.Left = node.Copy();
                        node.Right = new Node();
                    }
                    if (next == Kind.Field && node.Kind != Kind.Field) node.Value = _fields.FirstOrDefault()?.Name ?? "";
                    if (next == Kind.Constant && node.Kind != Kind.Constant) node.Value = "0";
                    if (next == Kind.Raw && node.Kind != Kind.Raw) node.Value = BuildUnchecked(node);
                    node.Kind = next;
                    QueueRender();
                };
                row.Controls.Add(selector);
                if (node.Kind == Kind.Calculation)
                {
                    var op = new UiDropDown { Name = "CalculationOperator", AccessibleName = "运算符",
                        Bounds = new Rectangle(S(254), 0, S(90), S(36)) };
                    UiTheme.StyleComboBox(op);
                    UiTheme.ApplyControlRoundedRegion(op, UiTheme.ControlCornerRadius);
                    foreach (var value in new[] { "+", "-", "*", "/" }) op.Items.Add(value);
                    op.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { "+", "-", "*", "/" }, node.Operator));
                    op.SelectedIndexChanged += (_, _) => { node.Operator = op.SelectedItem?.ToString() ?? "+"; UpdatePreview(); };
                    row.Controls.Add(op);
                }
                else if (node.Kind == Kind.Field)
                {
                    var select = new UiDropDown { Name = "CalculationField", AccessibleName = "选择字段",
                        Bounds = new Rectangle(S(254), 0, S(360), S(36)) };
                    UiTheme.StyleComboBox(select);
                    UiTheme.ApplyControlRoundedRegion(select, UiTheme.ControlCornerRadius);
                    var options = _fields.Select(field => new FieldOption(field.Name,
                        $"{field.Classification ?? field.Category.ToString()} / {field.DisplayName}")).ToList();
                    var index = options.FindIndex(field => field.Name == node.Value);
                    if (index < 0 && node.Value.Length > 0)
                    {
                        options.Insert(0, new FieldOption(node.Value, node.Value + "（未配置）")); index = 0;
                    }
                    foreach (var option in options) select.Items.Add(option);
                    select.SelectedIndex = index;
                    select.SelectedIndexChanged += (_, _) =>
                    {
                        node.Value = (select.SelectedItem as FieldOption)?.Name ?? "";
                        UpdatePreview();
                    };
                    row.Controls.Add(select);
                }
                else if (node.Kind is Kind.Constant or Kind.Raw)
                {
                    var input = new TextBox { Name = node.Kind == Kind.Constant ? "CalculationConstant" : "CalculationRaw",
                        AccessibleName = node.Kind == Kind.Constant ? "常数" : "原始公式",
                        Text = node.Value };
                    var inputFrame = new UiRoundedTextField(input)
                        { Bounds = new Rectangle(S(254), 0, S(360), S(36)) };
                    input.TextChanged += (_, _) => { node.Value = input.Text; UpdatePreview(); };
                    row.Controls.Add(inputFrame);
                }
                top += S(44);
                if (IsGroup(node.Kind))
                {
                    node.Left ??= new Node();
                    Draw(node.Left, depth + 1, IsBinary(node.Kind) ? "左" : "值", ref top);
                    if (IsBinary(node.Kind))
                    {
                        node.Right ??= new Node();
                        Draw(node.Right, depth + 1, "右", ref top);
                    }
                }
            }
        }
        finally
        {
            _content.ResumeLayout(); _scroll.ResumeLayout();
            _scroll.AutoScrollPosition = new Point(-pos.X, -pos.Y);
            _rendering = false;
        }
    }

    private sealed record FieldOption(string Name, string Display)
    {
        public override string ToString() => Display;
    }

    private void QueueRender()
    {
        if (_pending || IsDisposed || !IsHandleCreated) return;
        _pending = true;
        BeginInvoke(() => { _pending = false; if (!IsDisposed) RenderTree(); });
    }

    private void UpdatePreview()
    {
        _preview.Text = TryBuild(_root, out var value, out _) ? "预览：" + value : "请填写完整的字段和数值。";
    }

    private static bool TryBuild(Node node, out string result, out string error)
    {
        result = ""; error = "";
        if (node.Kind == Kind.Constant)
        {
            result = node.Value.Trim();
            if (ConditionOperand.TryNumber(result, out _)) return true;
            error = "常数必须是有效的整数或小数。"; return false;
        }
        if (node.Kind == Kind.Field)
        {
            if (string.IsNullOrWhiteSpace(node.Value) || node.Value.Contains(']'))
            { error = "请选择可用于计算的字段。"; return false; }
            result = ConditionOperand.Reference(node.Value); return true;
        }
        if (node.Kind == Kind.Raw)
        {
            result = node.Value.Trim();
            if (result.Length > 0 && !result.Contains('#') && !result.Contains('=')) return true;
            error = "原始公式不能为空，也不能包含赋值或注释。"; return false;
        }
        if (node.Left is null || !TryBuild(node.Left, out var left, out error)) return false;
        if (IsBinary(node.Kind))
        {
            if (node.Right is null || !TryBuild(node.Right, out var right, out error)) return false;
            result = node.Kind switch
            {
                Kind.Calculation => "(" + left + " " + node.Operator + " " + right + ")",
                Kind.Max => "max(" + left + ", " + right + ")",
                _ => "min(" + left + ", " + right + ")"
            };
            return true;
        }
        result = (node.Kind == Kind.Integer ? "int(" : "ceil(") + left + ")";
        return true;
    }

    private static string BuildUnchecked(Node node) => TryBuild(node, out var text, out _) ? text : "";
    private static Node ParseOrRaw(string text)
    {
        try { return new Parser(text).Parse(); }
        catch (FormatException) { return new Node { Kind = Kind.Raw, Value = text }; }
    }

    // 表达式解析只覆盖可视化节点；其他合法公式保留为可编辑原文。
    private sealed class Parser(string text)
    {
        private int _position;
        private char Current => _position < text.Length ? text[_position] : '\0';
        private void Space() { while (char.IsWhiteSpace(Current)) _position++; }
        private bool Match(char ch) { Space(); if (Current != ch) return false; _position++; return true; }
        private void Require(char ch) { if (!Match(ch)) throw new FormatException(); }
        internal Node Parse()
        {
            var node = Expression(); Space();
            if (Current != '\0') throw new FormatException();
            return node;
        }
        private Node Expression()
        {
            var left = Term();
            while (true)
            {
                Space(); var op = Current;
                if (op is not ('+' or '-')) return left;
                _position++;
                left = Binary(left, op, Term());
            }
        }
        private Node Term()
        {
            var left = Primary();
            while (true)
            {
                Space(); var op = Current;
                if (op is not ('*' or '/')) return left;
                _position++;
                left = Binary(left, op, Primary());
            }
        }
        private static Node Binary(Node left, char op, Node right)
            => new() { Kind = Kind.Calculation, Operator = op.ToString(), Left = left, Right = right };
        private Node Primary()
        {
            Space();
            if (text.AsSpan(_position).StartsWith("$field[", StringComparison.Ordinal))
            {
                _position += 7; var end = text.IndexOf(']', _position);
                if (end < 0 || end == _position) throw new FormatException();
                var field = text[_position..end]; _position = end + 1;
                return new Node { Kind = Kind.Field, Value = field };
            }
            if (Match('(')) { var inner = Expression(); Require(')'); return inner; }
            if (Current is '+' or '-' || char.IsDigit(Current) || Current == '.')
            {
                var start = _position;
                if (Current is '+' or '-') _position++;
                while (char.IsDigit(Current) || Current == '.') _position++;
                var number = text[start.._position];
                if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) throw new FormatException();
                return new Node { Value = number };
            }
            var begin = _position;
            while (char.IsLetterOrDigit(Current) || Current is '_' or '$' or '.') _position++;
            if (_position == begin) throw new FormatException();
            var name = text[begin.._position];
            if (!Match('(')) return new Node { Kind = Kind.Field, Value = name };
            var kind = name.ToLowerInvariant() switch
            {
                "max" => Kind.Max, "min" => Kind.Min, "int" => Kind.Integer, "ceil" => Kind.Ceiling,
                _ => throw new FormatException()
            };
            var left = Expression();
            Node? right = null;
            if (IsBinary(kind)) { Require(','); right = Expression(); }
            Require(')');
            return new Node { Kind = kind, Left = left, Right = right };
        }
    }
}
