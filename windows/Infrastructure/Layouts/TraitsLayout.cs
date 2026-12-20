using System.Globalization;
using System.Text;
using TableValue = Core.LuaLiteParser.TableValue;

namespace Core;

public readonly record struct TraitsConfig(bool Spent, bool Ranks)
{
    public bool HasAny => Spent || Ranks;
}

/// <summary>双版本天赋树（traits）像素布局与 Lua 读写规则，供配置转换、状态解码、编辑器与条件目录共用。</summary>
internal static class TraitsLayout
{
    public const string Category = "天赋";
    public const string Prefix = "traits.";
    public const string CountField = "traits.count";
    public const string CountDisplayName = "天赋总数";
    public const string SpentPrefix = "traits.spent.";
    public const string RankPrefix = "traits.rank.";
    public const string RetailClassTreeName = "通用天赋";
    public const string RetailSpecTreeName = "专精天赋";

    public const int ForeverTreeCount = 3;
    public const int RetailTreeCount = 2;
    public const int TreeCount = ForeverTreeCount;
    public const int MaxCount = 255;
    public const int CountPixels = 1;
    public const int ClassCountPixels = 1;
    public const int SpentPixels = ForeverTreeCount;
    public const int RankValueOffset = 2;
    public const int PixelsPerRank = 3;

    public static int GetTreeCount(bool isForever) => isForever ? ForeverTreeCount : RetailTreeCount;

    public static string SpentField(int treeIndex) => $"{SpentPrefix}{treeIndex}";

    public static string? GetRetailTreeName(int treeIndex) => treeIndex switch
    {
        1 => RetailClassTreeName,
        2 => RetailSpecTreeName,
        _ => null
    };

    public static string SpentDisplayName(int treeIndex, bool isForever = true) => !isForever
        ? treeIndex switch
        {
            1 => $"{RetailClassTreeName}花费",
            2 => $"{RetailSpecTreeName}花费",
            _ => $"天赋树{treeIndex}花费"
        }
        : $"天赋树{treeIndex}花费";

    public static string RankField(long spellId) => $"{RankPrefix}{spellId}";

    public static string RankDisplayName(long spellId, string? spellName)
        => string.IsNullOrWhiteSpace(spellName) ? $"天赋 {spellId}" : $"{spellName} / {spellId}";

    public static bool IsField(string? fieldName)
    {
        var key = StripStatePrefix(fieldName);
        return string.Equals(key, CountField, StringComparison.Ordinal)
            || TryParseSpentField(key, out _)
            || TryParseRankField(key, out _);
    }

    public static bool TryParseSpentField(string? fieldName, out int treeIndex)
    {
        treeIndex = 0;
        var key = StripStatePrefix(fieldName);
        if (!key.StartsWith(SpentPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(key[SpentPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out treeIndex)
            && treeIndex is >= 1 and <= TreeCount;
    }

    public static bool TryParseRankField(string? fieldName, out long spellId)
    {
        spellId = 0;
        var key = StripStatePrefix(fieldName);
        if (!key.StartsWith(RankPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        return long.TryParse(key[RankPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out spellId)
            && spellId > 0;
    }

    public static bool TryGetDisplayName(string? fieldName, out string displayName)
        => TryGetDisplayName(fieldName, isForever: true, out displayName);

    public static bool TryGetDisplayName(string? fieldName, bool isForever, out string displayName)
    {
        var key = StripStatePrefix(fieldName);
        if (string.Equals(key, CountField, StringComparison.Ordinal))
        {
            displayName = CountDisplayName;
            return true;
        }

        if (TryParseSpentField(key, out var treeIndex))
        {
            displayName = SpentDisplayName(treeIndex, isForever);
            return true;
        }

        displayName = string.Empty;
        return false;
    }

    public static TraitsConfig? Read(TableValue? table)
    {
        if (table is null)
        {
            return null;
        }

        var config = new TraitsConfig(
            Spent: table.GetBool("spent") == true,
            Ranks: table.GetBool("ranks") == true);
        return config.HasAny ? config : null;
    }

    public static void WriteLua(StringBuilder sb, TraitsConfig? config, string indent)
    {
        if (config is not { HasAny: true } value)
        {
            return;
        }

        sb.Append(indent).Append("traits = { ");
        var first = true;
        if (value.Spent)
        {
            sb.Append("spent = true");
            first = false;
        }

        if (value.Ranks)
        {
            if (!first) sb.Append(", ");
            sb.Append("ranks = true");
        }

        sb.AppendLine(" },");
    }

    private static string StripStatePrefix(string? fieldName) => StateFieldName.StripPrefix(fieldName);
}
