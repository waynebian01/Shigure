using System.Globalization;
using System.Text.RegularExpressions;

namespace Core;

public static class FormulaEvaluator
{
    private sealed record CompiledFormula(Func<GameState, double>? Evaluate, string? Error);
    private static readonly BoundedCache<string, CompiledFormula> Formulas = new(2048, text =>
    {
        try { return new(new Parser(text).Parse(), null); }
        catch (FormulaParseException ex) { return new(null, ex.Message); }
    });
    internal static void Prepare(string expression) => _ = Formulas.Get(NormalizeExpression(expression));
    internal static bool TryValidateSyntax(string? expression, out string? error)
    {
        var normalized = NormalizeExpression(expression);
        if (normalized.Length == 0) { error = "公式为空。"; return false; }
        error = Formulas.Get(normalized).Error;
        return error is null;
    }
    internal static IEnumerable<string> ReferencedFields(string? expression)
    {
        var text = NormalizeExpression(expression);
        foreach (Match match in Regex.Matches(text, @"\$field\[(?<field>[^\]]+)\]|(?<name>[_$\p{L}][_$\p{L}\p{N}.]*)"))
        {
            if (match.Groups["field"].Success) { yield return match.Groups["field"].Value; continue; }
            var end = match.Index + match.Length;
            while (end < text.Length && char.IsWhiteSpace(text[end])) end++;
            if (end == text.Length || text[end] != '(') yield return match.Groups["name"].Value;
        }
    }

    public static bool TryEvaluateInt(string? expression, GameState state, out int value, out string? error)
    {
        value = 0;
        if (!TryEvaluateDouble(expression, state, out var result, out error)) return false;
        value = (int)result;
        return true;
    }

    public static bool TryEvaluateDouble(string? expression, GameState state, out double value, out string? error)
    {
        value = 0;
        error = null;

        var normalized = NormalizeExpression(expression);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            error = "公式为空。";
            return false;
        }

        try
        {
            var compiled = Formulas.Get(normalized);
            if (compiled.Error is not null) { error = compiled.Error; return false; }
            var result = compiled.Evaluate!(state);
            if (double.IsNaN(result) || double.IsInfinity(result))
            {
                error = "公式结果不是有效数字。";
                return false;
            }

            value = result;
            return true;
        }
        catch (FormulaParseException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static string NormalizeExpression(string? expression)
    {
        var text = StripComment(expression).Trim();
        var equals = text.IndexOf('=');
        if (equals > 0 && equals < text.Length - 1)
        {
            text = text[(equals + 1)..].Trim();
        }

        return text;
    }

    public static bool TrySplitAssignment(string? expression, out string field, out string formula)
    {
        field = string.Empty;
        formula = NormalizeExpression(expression);
        var text = StripComment(expression).Trim();
        var equals = text.IndexOf('=');
        if (equals <= 0 || equals >= text.Length - 1)
        {
            return false;
        }

        field = text[..equals].Trim();
        return field.Length > 0 && formula.Length > 0;
    }

    private static string StripComment(string? expression)
    {
        var text = expression ?? string.Empty;
        var comment = text.IndexOf('#');
        return comment < 0 ? text : text[..comment];
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _position;

        public Parser(string text)
        {
            _text = text;
        }

        public Func<GameState, double> Parse()
        {
            var value = ParseExpression();
            SkipWhiteSpace();
            if (!IsEnd)
            {
                throw Error($"无法识别“{Current}”。");
            }

            return value;
        }

        private Func<GameState, double> ParseExpression()
        {
            var value = ParseTerm();
            while (true)
            {
                SkipWhiteSpace();
                if (Match('+'))
                {
                    var left = value;
                    var right = ParseTerm();
                    value = state => left(state) + right(state);
                }
                else if (Match('-'))
                {
                    var left = value;
                    var right = ParseTerm();
                    value = state => left(state) - right(state);
                }
                else
                {
                    return value;
                }
            }
        }

        private Func<GameState, double> ParseTerm()
        {
            var value = ParseFactor();
            while (true)
            {
                SkipWhiteSpace();
                if (Match('*'))
                {
                    var left = value;
                    var right = ParseFactor();
                    value = state => left(state) * right(state);
                }
                else if (Match('/'))
                {
                    var divisor = ParseFactor();
                    var left = value;
                    var error = Error("公式中出现除以 0。").Message;
                    value = state =>
                    {
                        var numerator = left(state);
                        var denominator = divisor(state);
                        if (Math.Abs(denominator) < double.Epsilon) throw new FormulaParseException(error);
                        return numerator / denominator;
                    };
                }
                else
                {
                    return value;
                }
            }
        }

        private Func<GameState, double> ParseFactor()
        {
            SkipWhiteSpace();
            if (Match('+'))
            {
                return ParseFactor();
            }

            if (Match('-'))
            {
                var operand = ParseFactor();
                return state => -operand(state);
            }

            return ParsePrimary();
        }

        private Func<GameState, double> ParsePrimary()
        {
            SkipWhiteSpace();
            if (_text.AsSpan(_position).StartsWith("$field[", StringComparison.Ordinal))
            {
                _position += 7;
                var end = _text.IndexOf(']', _position);
                if (end < 0) throw Error("字段引用缺少“]”。");
                var field = _text[_position..end].Trim();
                _position = end + 1;
                if (field.Length == 0) throw Error("字段引用不能为空。");
                return ResolveField(field);
            }
            if (Match('('))
            {
                var value = ParseExpression();
                Require(')');
                return value;
            }

            if (char.IsDigit(Current) || Current == '.')
            {
                return ParseNumber();
            }

            if (IsIdentifierStart(Current))
            {
                var name = ParseIdentifier();
                SkipWhiteSpace();
                return Match('(') ? ParseFunction(name) : ResolveField(name);
            }

            throw Error("公式不完整。");
        }

        private Func<GameState, double> ParseFunction(string name)
        {
            var args = new List<Func<GameState, double>>();
            SkipWhiteSpace();
            if (!Match(')'))
            {
                while (true)
                {
                    args.Add(ParseExpression());
                    SkipWhiteSpace();
                    if (Match(')'))
                    {
                        break;
                    }

                    Require(',');
                }
            }

            var operation = name.ToLowerInvariant();
            if (!(operation is "min" or "max" && args.Count > 0
                || operation is "int" or "round" or "floor" or "ceil" && args.Count == 1))
                throw Error($"不支持函数“{name}”。");
            return state =>
            {
                var value = args[0](state);
                if (operation is "min" or "max")
                {
                    for (var i = 1; i < args.Count; i++)
                    {
                        var next = args[i](state);
                        // 与原 Enumerable.Max 一致：存在正常数值时忽略 NaN。
                        value = operation == "min" ? Math.Min(value, next)
                            : double.IsNaN(value) || next > value ? next : value;
                    }
                    return value;
                }
                return operation switch
                {
                    "int" => (int)value, "round" => Math.Round(value), "floor" => Math.Floor(value), _ => Math.Ceiling(value)
                };
            };
        }

        private Func<GameState, double> ParseNumber()
        {
            var start = _position;
            while (char.IsDigit(Current) || Current == '.')
            {
                _position++;
            }

            var text = _text[start.._position];
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out number))
            {
                return _ => number;
            }

            throw Error($"数字“{text}”无效。");
        }

        private string ParseIdentifier()
        {
            var start = _position;
            while (IsIdentifierPart(Current))
            {
                _position++;
            }

            return _text[start.._position].Trim();
        }

        private Func<GameState, double> ResolveField(string name)
        {
            var error = Error($"无法读取数值“{name}”。").Message;
            return state =>
            {
                if (ModuleDerivedComputation.UnavailableReference(state, name) is not null)
                    throw new FormulaParseException(error);
                var raw = ModuleConditionEvaluator.ResolveValue(state, name);
                if (raw is null) return 0;
                return ModuleConditionEvaluator.TryConvertToDouble(raw, out var value)
                    ? value : throw new FormulaParseException(error);
            };
        }

        private void Require(char expected)
        {
            SkipWhiteSpace();
            if (!Match(expected))
            {
                throw Error($"缺少“{expected}”。");
            }
        }

        private bool Match(char expected)
        {
            if (Current != expected)
            {
                return false;
            }

            _position++;
            return true;
        }

        private void SkipWhiteSpace()
        {
            while (char.IsWhiteSpace(Current))
            {
                _position++;
            }
        }

        private bool IsEnd => _position >= _text.Length;

        private char Current => IsEnd ? '\0' : _text[_position];

        private FormulaParseException Error(string message)
            => new($"{message} 位置: {_position + 1}");

        private static bool IsIdentifierStart(char value)
            => value == '_' || value == '$' || char.IsLetter(value) || IsCjk(value);

        private static bool IsIdentifierPart(char value)
            => IsIdentifierStart(value) || char.IsDigit(value) || value == '.';

        private static bool IsCjk(char value)
            => value is >= '\u3400' and <= '\u9fff';
    }

    private sealed class FormulaParseException : Exception
    {
        public FormulaParseException(string message) : base(message)
        {
        }
    }
}
