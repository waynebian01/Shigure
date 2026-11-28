namespace Shigure;

/// <summary>队伍驱散的配置键、像素字段和模块字段共用同一映射。</summary>
internal static class GroupDispelCatalog
{
    internal sealed record Entry(string ConfigName, string Name, string AuraType,
        UnitTargetFieldKind TargetField, CountConditionFieldKind ConditionField)
    {
        public string FieldName => Name;
    }

    public static readonly Entry[] Entries =
    [
        new("dispelMagic", "魔法", "Magic", UnitTargetFieldKind.DispelMagic, CountConditionFieldKind.DispelMagic),
        new("dispelCurse", "诅咒", "Curse", UnitTargetFieldKind.DispelCurse, CountConditionFieldKind.DispelCurse),
        new("dispelDisease", "疾病", "Disease", UnitTargetFieldKind.DispelDisease, CountConditionFieldKind.DispelDisease),
        new("dispelPoison", "中毒", "Poison", UnitTargetFieldKind.DispelPoison, CountConditionFieldKind.DispelPoison),
        new("dispelBleed", "流血", "Bleed", UnitTargetFieldKind.DispelBleed, CountConditionFieldKind.DispelBleed)
    ];

    public static Entry? Find(UnitTargetFieldKind field) => Entries.FirstOrDefault(entry => entry.TargetField == field);
    public static Entry? Find(CountConditionFieldKind field) => Entries.FirstOrDefault(entry => entry.ConditionField == field);

    // 配置仍可读取旧键名；运行时与模块只暴露当前短名称。
    public static string NormalizeFieldName(string name)
        => Entries.FirstOrDefault(entry => "驱散" + entry.Name == name)?.FieldName ?? name;
}
