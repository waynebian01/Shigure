namespace Shigure;

// 仅处理 keymap 的历史单位编号与宏条件；模块使用当前协议。
internal static class KeymapCompatibility
{
    private const int LegacyPlayerUnit = 31;
    private const int LegacyTargetUnit = 32;
    private const int LegacyFocusUnit = 33;
    private const int LegacyCursorUnit = 34;
    private const int LegacyMouseoverUnit = 35;
    private const int LegacyChannelingUnit = 36;
    private const int LegacyNoChannelingUnit = 37;

    /// <summary>兼容旧版误把引导条件写入 unit=36/37 的 keymap。</summary>
    private static (int Unit, string Condition) NormalizeLegacyUnit(int unit, string? condition)
    {
        var normalizedCondition = NormalizeCondition(condition);
        return unit switch
        {
            LegacyChannelingUnit => (ReservedUnit.None,
                normalizedCondition.Length == 0 ? MacroConditionText.Channeling : normalizedCondition),
            LegacyNoChannelingUnit => (ReservedUnit.None,
                normalizedCondition.Length == 0 ? MacroConditionText.NoChanneling : normalizedCondition),
            _ => (unit, normalizedCondition)
        };
    }

    /// <summary>
    /// 旧 keymap 没有版本字段，按 v3 解释：31-35 是保留单位，36/37 是历史宏条件。
    /// v4 起 31-40 都是团队槽位，不再执行这些兼容转换。
    /// </summary>
    public static (int Unit, string Condition) NormalizeKeymapUnit(
        int unit,
        string? condition,
        int mappingVersion)
    {
        if (mappingVersion >= ReservedUnit.CurrentMappingVersion)
        {
            return (unit, NormalizeCondition(condition));
        }

        var legacy = NormalizeLegacyUnit(unit, condition);
        return legacy.Unit switch
        {
            LegacyPlayerUnit => (ReservedUnit.Player, legacy.Condition),
            LegacyTargetUnit => (ReservedUnit.Target, legacy.Condition),
            LegacyFocusUnit => (ReservedUnit.Focus, legacy.Condition),
            LegacyCursorUnit => (ReservedUnit.Cursor, legacy.Condition),
            LegacyMouseoverUnit => (ReservedUnit.Mouseover, legacy.Condition),
            _ => legacy
        };
    }

    public static string NormalizeCondition(string? text)
    {
        var parts = (text ?? string.Empty)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.ToLowerInvariant() switch
            {
                // 只兼容读取旧版中文值；新数据及界面统一保留 WoW 宏条件名称。
                "channeling" or "引导中" => MacroConditionText.Channeling,
                "nochanneling" or "非引导" => MacroConditionText.NoChanneling,
                _ => part
            });
        return string.Join(", ", parts);
    }

}
