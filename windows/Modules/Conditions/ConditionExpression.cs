using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Core;

/// <summary>
/// 单个比较项: 与上一项的连接方式(且/或)、字段、判断符号、值。
/// </summary>
public sealed record ConditionTerm(bool OrWithPrevious, string Field, string Op, string Value, bool NamedArray = false);

/// <summary>
/// 条件表达式文本与比较项列表之间的双向转换，以及共享词法正则。
/// 平铺调用方只读取叶子；完整的嵌套结构由 ConditionTree 保留。
/// </summary>
public static class ConditionExpression
{
    internal static readonly Regex InRegex = new(
        @"^\s*(?<field>.+?)\s+(?<op>not\s+in|in)(?:\s*\((?<value>.*?)\)|\s+(?<array>[^\s(),&|]+))\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static readonly Regex ComparisonRegex = new(
        @"^\s*(?<field>.+?)\s*(?<op>==|!=|>=|<=|>|<)\s*(?<value>.+?)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex ArrayNameRegex = new(@"^[^\s(),&|]+$", RegexOptions.Compiled);

    public static List<ConditionTerm> Parse(string? expression)
    {
        return ConditionTree.TryParse(expression, out var root, out _)
            ? ConditionTree.EnumerateTerms(root).ToList()
            : [];
    }

    public static string Build(IEnumerable<ConditionTerm> terms)
    {
        var builder = new StringBuilder();
        foreach (var term in terms)
        {
            var op = NormalizeOperator(term.Op);
            var value = IsInOperator(op) ? NormalizeInValue(term.Value) : term.Value.Trim();
            if (string.IsNullOrWhiteSpace(term.Field) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append(term.OrWithPrevious ? " || " : " && ");
            }

            builder.Append(term.Field).Append(' ').Append(op).Append(' ');
            if (IsInOperator(op))
            {
                if (term.NamedArray) builder.Append(value);
                else builder.Append('(').Append(value).Append(')');
            }
            else
            {
                builder.Append(value);
            }
        }

        return builder.ToString();
    }

    public static bool IsInOperator(string? op)
    {
        return NormalizeOperator(op) is "in" or "not in";
    }

    public static string NormalizeOperator(string? op)
    {
        return WhitespaceRegex.Replace(op?.Trim().ToLowerInvariant() ?? string.Empty, " ");
    }

    public static string NormalizeInValue(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.StartsWith('(') && text.EndsWith(')') && text.Length >= 2)
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    public static bool IsArrayName(string? value)
    {
        var text = value?.Trim();
        return !string.IsNullOrEmpty(text)
            && ArrayNameRegex.IsMatch(text)
            && !long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }
}
