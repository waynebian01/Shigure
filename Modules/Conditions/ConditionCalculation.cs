namespace Shigure;

/// <summary>条件比较中的数值表达式，显式标记以免改变历史文本常量的含义。</summary>
internal static class ConditionCalculation
{
    private const string Prefix = "$calc[";

    internal static string Wrap(string expression) => Prefix + expression.Trim() + "]";

    internal static bool TryUnwrap(string? text, out string expression)
    {
        var value = text?.Trim() ?? "";
        if (value.StartsWith(Prefix, StringComparison.Ordinal) && value.EndsWith(']'))
        {
            expression = value[Prefix.Length..^1].Trim();
            return true;
        }
        expression = "";
        return false;
    }

    internal static IEnumerable<string> References(ConditionTerm term)
    {
        if (TryUnwrap(term.Field, out var left))
        {
            foreach (var name in FormulaEvaluator.ReferencedFields(left)) yield return name;
        }
        else if (!ConditionOperand.TryNumber(term.Field, out _)) yield return term.Field;
        if (TryUnwrap(term.Value, out var right))
        {
            foreach (var name in FormulaEvaluator.ReferencedFields(right)) yield return name;
        }
        else if (ConditionOperand.TryReference(term.Value, out var reference)) yield return reference;
    }
}
