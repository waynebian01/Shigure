using System.Globalization;

namespace Core;

internal static class ModuleSpecialActions
{
    public const string PauseSpell = "暂停";
    public const string KeyPress = "按键";

    public static bool IsKeyPress(string? spell) => spell?.Trim() == KeyPress;
    public const string InsertSpellState = "插入法术";
    public const string InsertItemState = "插入物品";
    public const string FailedSpell = "自动插入法术";
    public const string FailedItem = "自动插入物品";
    public const string OneKeySpell = "一键法术";
    public const string OneKeyItem = "一键物品";

    public static bool IsPauseSpell(string? spell)
    {
        return string.Equals(spell?.Trim(), PauseSpell, StringComparison.Ordinal);
    }

    public static bool IsFailedSpell(string? spell)
    {
        return string.Equals(spell?.Trim(), FailedSpell, StringComparison.Ordinal);
    }

    public static bool IsFailedItem(string? spell)
    {
        return string.Equals(spell?.Trim(), FailedItem, StringComparison.Ordinal);
    }

    public static bool IsOneKeySpell(string? spell)
    {
        return string.Equals(spell?.Trim(), OneKeySpell, StringComparison.Ordinal);
    }

    public static long? GetFailedSpell(GameState state, IReadOnlyDictionary<int, long>? failedSpellMap)
    {
        var failedSpellId = state.GetInt(InsertSpellState);
        if (failedSpellMap is null || !failedSpellMap.TryGetValue(failedSpellId, out var spellId))
        {
            return null;
        }

        return state.Spells.TryGetValue($"{spellId}.{SpellFieldKey.SpellCooldown}", out var cooldown)
            && IsZero(cooldown)
                ? spellId
                : null;
    }

    public static long? GetFailedItem(
        GameState state,
        IReadOnlyDictionary<int, long>? insertItemMap)
    {
        var insertItemIndex = state.GetInt(InsertItemState);
        if (insertItemMap is null || !insertItemMap.TryGetValue(insertItemIndex, out var itemId))
        {
            return null;
        }

        foreach (var (name, trackedItemId) in state.ItemIds)
        {
            if (trackedItemId != itemId)
            {
                continue;
            }

            return IsZero(state.GetValue(name)) ? itemId : null;
        }

        return itemId;
    }

    public static long? GetOneKeySpell(GameState state, IReadOnlyDictionary<int, long>? oneKeySpellMap)
    {
        var oneKeyAssist = state.GetInt("一键辅助");
        return oneKeySpellMap is not null && oneKeySpellMap.TryGetValue(oneKeyAssist, out var spellId)
            ? spellId
            : null;
    }

    private static bool IsZero(object? value) => StateValueConverter.IsZero(value);
}
