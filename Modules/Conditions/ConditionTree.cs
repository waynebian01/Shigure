using System.Text.RegularExpressions;

namespace Shigure;

public enum ConditionNodeKind { All, Any, Not, Comparison }

/// <summary>条件编辑器的可变树；运行时会编译为独立的只读语法缓存。</summary>
public sealed class ConditionNode
{
    public ConditionNodeKind Kind { get; set; } = ConditionNodeKind.All;
    public ConditionTerm? Term { get; set; }
    public List<ConditionNode> Children { get; } = [];
    internal string? OriginalText { get; set; }
    internal ConditionTerm? OriginalShorthandTerm { get; set; }
}

/// <summary>条件分组与文本之间的转换，保留 && 高于 || 的优先级。</summary>
public static class ConditionTree
{
    private static readonly Regex InRegex = new(
        @"^\s*(?<field>.+?)\s+(?<op>not\s+in|in)(?:\s*\((?<value>.*?)\)|\s+(?<array>[^\s(),&|]+))\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ComparisonRegex = new(
        @"^\s*(?<field>.+?)\s*(?<op>==|!=|>=|<=|>|<)\s*(?<value>.+?)\s*$",
        RegexOptions.Compiled);
    private const int MaximumDepth = 128;

    public static ConditionNode Parse(string? expression)
    {
        if (TryParse(expression, out var root, out var error)) return root;
        throw new FormatException(error);
    }

    public static bool TryParse(string? expression, out ConditionNode root, out string? error)
    {
        try
        {
            root = ParseNode(expression?.Trim() ?? "", 0);
            error = null;
            return true;
        }
        catch (FormatException exception)
        {
            root = new ConditionNode();
            error = exception.Message;
            return false;
        }
    }

    public static string Build(ConditionNode node)
    {
        if (node.Kind == ConditionNodeKind.Comparison)
        {
            if (node.Term is not { } term) return "";
            // 布尔简写使用真值语义；未配置字段的 !字段、非 0 数字不能改写成 == false/true。
            if (node.OriginalShorthandTerm == term && node.OriginalText is { } shorthand) return shorthand;
            return ConditionExpression.Build([term with { OrWithPrevious = false }]);
        }
        if (node.Kind == ConditionNodeKind.Not)
        {
            if (node.Children.Count != 1) return "";
            var child = Build(node.Children[0]);
            return child.Length == 0 ? "" : "!(" + child + ")";
        }
        var children = node.Children.Select(child => (Node: child, Text: Build(child)))
            .Where(child => child.Text.Length > 0).ToArray();
        return string.Join(node.Kind == ConditionNodeKind.Any ? " || " : " && ",
            children.Select(child => child.Node.Kind is ConditionNodeKind.All or ConditionNodeKind.Any
                && child.Node.Children.Count > 1 ? "(" + child.Text + ")" : child.Text));
    }

    public static IEnumerable<ConditionTerm> EnumerateTerms(ConditionNode node)
    {
        return Enumerate(node, false);

        static IEnumerable<ConditionTerm> Enumerate(ConditionNode current, bool orWithPrevious)
        {
            if (current.Kind == ConditionNodeKind.Comparison && current.Term is { } term)
                yield return term with { OrWithPrevious = orWithPrevious };
            for (var i = 0; i < current.Children.Count; i++)
                foreach (var childTerm in Enumerate(current.Children[i],
                             i == 0 ? orWithPrevious : current.Kind == ConditionNodeKind.Any))
                    yield return childTerm;
        }
    }

    private static ConditionNode ParseNode(string text, int depth)
    {
        if (depth > MaximumDepth) throw new FormatException("条件嵌套过深，请减少分组层级。");
        if (text.Length == 0) return new ConditionNode();
        // 只有包住整段条件的括号才是分组；in 列表和数值表达式内部的括号不拆开。
        var operators = Scan(text, out var firstClosingParenthesis);
        while (text.StartsWith('(') && firstClosingParenthesis == text.Length - 1)
        {
            text = text[1..^1].Trim();
            if (text.Length == 0) throw new FormatException("条件分组不能为空。");
            operators = Scan(text, out firstClosingParenthesis);
            if (++depth > MaximumDepth) throw new FormatException("条件嵌套过深，请减少分组层级。");
        }
        var splits = operators.Where(item => item.Any).ToArray();
        if (splits.Length == 0) splits = operators.Where(item => !item.Any).ToArray();
        if (splits.Length > 0)
        {
            var group = new ConditionNode { Kind = splits[0].Any ? ConditionNodeKind.Any : ConditionNodeKind.All };
            var start = 0;
            foreach (var split in splits)
            {
                var part = text[start..split.Offset].Trim();
                if (part.Length == 0) throw new FormatException("连接符两侧都需要条件。");
                group.Children.Add(ParseNode(part, depth + 1));
                start = split.Offset + 2;
            }
            var last = text[start..].Trim();
            if (last.Length == 0) throw new FormatException("连接符两侧都需要条件。");
            group.Children.Add(ParseNode(last, depth + 1));
            return group;
        }
        if (text.StartsWith('!') && text.Length > 1 && text[1..].TrimStart() is { } rest
            && (rest.StartsWith('(') || rest.StartsWith('!')))
        {
            var not = new ConditionNode { Kind = ConditionNodeKind.Not };
            not.Children.Add(ParseNode(rest, depth + 1));
            return not;
        }
        var inMatch = InRegex.Match(text);
        ConditionTerm term;
        var shorthand = false;
        if (inMatch.Success)
        {
            term = new ConditionTerm(false, inMatch.Groups["field"].Value.Trim(),
                ConditionExpression.NormalizeOperator(inMatch.Groups["op"].Value),
                inMatch.Groups["array"].Success ? inMatch.Groups["array"].Value
                    : ConditionExpression.NormalizeInValue(inMatch.Groups["value"].Value),
                inMatch.Groups["array"].Success);
        }
        else if (ComparisonRegex.Match(text) is { Success: true } comparison)
        {
            term = new ConditionTerm(false, comparison.Groups["field"].Value.Trim(),
                comparison.Groups["op"].Value, comparison.Groups["value"].Value.Trim());
        }
        else
        {
            if (text is "!" || text.IndexOfAny(['&', '|', '=', '<', '>']) >= 0)
                throw new FormatException("条件比较不完整，请检查字段、判断符号和值。");
            term = text.StartsWith('!') ? new ConditionTerm(false, text[1..].Trim(), "==", "false")
                : new ConditionTerm(false, text, "==", "true");
            shorthand = true;
        }
        return new ConditionNode { Kind = ConditionNodeKind.Comparison, Term = term, OriginalText = text,
            OriginalShorthandTerm = shorthand ? term : null };
    }

    private static List<(int Offset, bool Any)> Scan(string text, out int firstClosingParenthesis)
    {
        var operators = new List<(int Offset, bool Any)>();
        var parentheses = 0;
        var brackets = 0;
        var quote = '\0';
        firstClosingParenthesis = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quote != '\0')
            {
                if (ch == '\\' && i + 1 < text.Length) i++;
                else if (ch == quote && IsQuoteEnd(text, i)) quote = '\0';
                continue;
            }
            if (ch == '[') { brackets++; continue; }
            if (ch == ']') { if (--brackets < 0) throw new FormatException("字段引用的方括号不匹配。"); continue; }
            if (brackets > 0) continue;
            if (ch is '\'' or '"' && IsQuoteStart(text, i)) { quote = ch; continue; }
            if (ch == '(') parentheses++;
            else if (ch == ')')
            {
                if (--parentheses < 0) throw new FormatException("条件括号不匹配。");
                if (parentheses == 0 && firstClosingParenthesis < 0) firstClosingParenthesis = i;
            }
            else if (parentheses == 0 && ch is '&' or '|' && i + 1 < text.Length && text[i + 1] == ch)
            {
                operators.Add((i, ch == '|'));
                i++;
            }
        }
        if (quote != '\0') throw new FormatException("条件文本的引号不匹配。");
        if (parentheses != 0) throw new FormatException("条件括号不匹配。");
        if (brackets != 0) throw new FormatException("字段引用的方括号不匹配。");
        return operators;
    }

    // 裸文本中的撇号是名称的一部分（如 O'Brien），只在值边界识别字符串引号。
    internal static bool IsQuoteStart(string text, int index)
        => index == 0 || char.IsWhiteSpace(text[index - 1]) || text[index - 1] is '(' or ',' or '=' or '!' or '<' or '>';

    internal static bool IsQuoteEnd(string text, int index)
        => index == text.Length - 1 || char.IsWhiteSpace(text[index + 1]) || text[index + 1] is ')' or ',' or '&' or '|';
}
