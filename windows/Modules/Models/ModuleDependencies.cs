namespace Core;

/// <summary>随模块分发的职业配置与宏快照。</summary>
public sealed class ModuleDependencySnapshot
{
    public const int CurrentSchemaVersion = 4;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public int ClassId { get; set; }
    public int SpecId { get; set; }
    public ModuleConfigSnapshot Config { get; set; } = new();
    public ModuleMacrosSnapshot Macros { get; set; } = new();

    public ModuleDependencySnapshot Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        ClassId = ClassId,
        SpecId = SpecId,
        Config = Config?.Clone() ?? new ModuleConfigSnapshot(),
        Macros = Macros?.Clone() ?? new ModuleMacrosSnapshot()
    };
}

public sealed class ModuleConfigSnapshot
{
    public ModuleSpecSnapshot Spec { get; set; } = new();
    public List<ModuleSpellListEntrySnapshot> SpellsList { get; set; } = new();
    public List<ModuleItemListEntrySnapshot> ItemsList { get; set; } = new();

    public ModuleConfigSnapshot Clone() => new()
    {
        Spec = Spec?.Clone() ?? new ModuleSpecSnapshot(),
        SpellsList = (SpellsList ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        ItemsList = (ItemsList ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList()
    };
}

public sealed class ModuleSpecSnapshot
{
    public bool? Timeline { get; set; }
    public bool NestedStates { get; set; } = true;
    public List<string> FlatStates { get; set; } = new();
    public Dictionary<string, List<string>> CategorizedStates { get; set; } = new(StringComparer.Ordinal);
    public List<ModuleItemSnapshot> Items { get; set; } = new();
    public Dictionary<int, EquippedItemSlot> EquippedItems { get; set; } = new();
    public Dictionary<int, TotemSlot> Totems { get; set; } = new();
    public List<string> Stats { get; set; } = new();
    public TraitsConfig? Traits { get; set; }
    public List<ModuleAuraSnapshot> PlayerAuras { get; set; } = new();
    public Dictionary<int, PlayerDebuffSlot> PlayerDebuffs { get; set; } = new();
    public List<ModuleAuraSnapshot> TargetHarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> TargetHelpfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> FocusHarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> FocusHelpfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> Boss1HarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> Boss2HarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> Boss3HarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> Boss4HarmfulAuras { get; set; } = new();
    public List<ModuleAuraSnapshot> Boss5HarmfulAuras { get; set; } = new();
    public List<ModuleSpellSnapshot> Spells { get; set; } = new();
    public List<ModuleTalentSnapshot> Talents { get; set; } = new();
    public List<ModuleOverrideSnapshot> Overrides { get; set; } = new();
    public List<string> Current { get; set; } = new();
    public List<ModuleUsableSpellSnapshot> Usable { get; set; } = new();
    public ModuleGroupSnapshot? Group { get; set; }
    public ModuleNameplateSnapshot? Nameplates { get; set; }

    public ModuleSpecSnapshot Clone() => new()
    {
        Timeline = Timeline,
        NestedStates = NestedStates,
        FlatStates = new List<string>(FlatStates ?? []),
        CategorizedStates = (CategorizedStates ?? new Dictionary<string, List<string>>()).ToDictionary(
            pair => pair.Key,
            pair => new List<string>(pair.Value ?? []),
            StringComparer.Ordinal),
        Items = (Items ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        EquippedItems = new(EquippedItems ?? []),
        Totems = new(Totems ?? []),
        Stats = [.. (Stats ?? []).Where(entry => !string.IsNullOrWhiteSpace(entry))],
        Traits = Traits,
        PlayerAuras = CloneEntries(PlayerAuras),
        PlayerDebuffs = new(PlayerDebuffs ?? []),
        TargetHarmfulAuras = CloneEntries(TargetHarmfulAuras),
        TargetHelpfulAuras = CloneEntries(TargetHelpfulAuras),
        FocusHarmfulAuras = CloneEntries(FocusHarmfulAuras),
        FocusHelpfulAuras = CloneEntries(FocusHelpfulAuras),
        Boss1HarmfulAuras = CloneEntries(Boss1HarmfulAuras),
        Boss2HarmfulAuras = CloneEntries(Boss2HarmfulAuras),
        Boss3HarmfulAuras = CloneEntries(Boss3HarmfulAuras),
        Boss4HarmfulAuras = CloneEntries(Boss4HarmfulAuras),
        Boss5HarmfulAuras = CloneEntries(Boss5HarmfulAuras),
        Spells = (Spells ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        Talents = (Talents ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        Overrides = (Overrides ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        Current = new List<string>(Current ?? []),
        Usable = (Usable ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        Group = Group?.Clone(),
        Nameplates = Nameplates?.Clone()
    };

    private static List<ModuleAuraSnapshot> CloneEntries(IEnumerable<ModuleAuraSnapshot>? entries)
        => (entries ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList();
}

public sealed class ModuleNameplateSnapshot
{
    public bool? ImprovedGarrote { get; set; }
    public bool? Threat { get; set; }
    public bool? CastSpell { get; set; }
    public bool? CastCountdown { get; set; }
    public bool? Target { get; set; }
    public List<ModuleAuraSnapshot> Auras { get; set; } = new();

    public ModuleNameplateSnapshot Clone() => new()
    {
        ImprovedGarrote = ImprovedGarrote,
        Threat = Threat,
        CastSpell = CastSpell,
        CastCountdown = CastCountdown,
        Target = Target,
        Auras = (Auras ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList()
    };
}

public sealed class ModuleItemSnapshot
{
    public bool HighPrecision { get; set; }
    public long ItemId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsEquipped { get; set; }

    public ModuleItemSnapshot Clone() => (ModuleItemSnapshot)MemberwiseClone();
}

public readonly record struct PlayerDebuffSlot(bool RemainingDuration, bool TotalDurationTime, bool IsPlayer);

public readonly record struct GroupDebuffSlot(bool RemainingDuration, bool TotalDurationTime, bool Icon, bool IsPlayer);

public readonly record struct EquippedItemSlot(bool ItemId, bool Cooldown, bool ItemType, bool ItemSubType, bool SetId, bool EnchantInfo);

public readonly record struct TotemSlot(bool HaveTotem, bool SpellId, bool Duration);

public sealed class ModuleAuraSnapshot
{
    public bool HighPrecision { get; set; }
    private int? _maxApps;
    public string Name { get; set; } = string.Empty;
    public long? SpellId { get; set; }
    public List<long> SpellIds { get; set; } = new();
    public int? MaxApps { get => _maxApps; set => _maxApps = value is > 0 ? 1 : null; }
    public bool IsPlayer { get; set; }

    public ModuleAuraSnapshot Clone() => new()
    {
        Name = Name,
        SpellId = SpellId,
        SpellIds = new List<long>(SpellIds ?? []),
        HighPrecision = HighPrecision,
        MaxApps = MaxApps,
        IsPlayer = IsPlayer
    };
}

public sealed class ModuleTalentSnapshot
{
    public long SpellId { get; set; }
    public string Name { get; set; } = string.Empty;

    public ModuleTalentSnapshot Clone() => (ModuleTalentSnapshot)MemberwiseClone();
}

public sealed class ModuleOverrideSnapshot
{
    public string Name { get; set; } = string.Empty;
    public long OriginalId { get; set; }
    public long?[] TargetIds { get; set; } = new long?[5];

    public ModuleOverrideSnapshot Clone() => new()
    {
        Name = Name,
        OriginalId = OriginalId,
        TargetIds = (long?[])(TargetIds ?? []).Clone()
    };
}

public sealed class ModuleUsableSpellSnapshot
{
    public string Identifier { get; set; } = string.Empty;
    public bool InsufficientPower { get; set; }

    public ModuleUsableSpellSnapshot Clone() => (ModuleUsableSpellSnapshot)MemberwiseClone();
}

public sealed class ModuleSpellSnapshot
{
    public bool HighPrecision { get; set; }
    private int? _castCount;
    public string Name { get; set; } = string.Empty;
    public long SpellId { get; set; }
    public bool Charge { get; set; }
    public bool ShowDuration { get; set; }
    public int? CastCount { get => _castCount; set => _castCount = value is > 0 ? 1 : null; }
    public bool ForcedKnown { get; set; }
    public bool InSpellBook { get; set; }
    public bool UseSpellName { get; set; }

    public ModuleSpellSnapshot Clone() => (ModuleSpellSnapshot)MemberwiseClone();
}

public sealed class ModuleSpellListEntrySnapshot
{
    public long SpellId { get; set; }
    public int Index { get; set; }
    public int? Rank { get; set; }
    public string Name { get; set; } = string.Empty;

    public ModuleSpellListEntrySnapshot Clone() => (ModuleSpellListEntrySnapshot)MemberwiseClone();
}

public sealed class ModuleItemListEntrySnapshot
{
    public long ItemId { get; set; }
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;

    public ModuleItemListEntrySnapshot Clone() => (ModuleItemListEntrySnapshot)MemberwiseClone();
}

public sealed class ModuleGroupSnapshot
{
    public List<string> State { get; set; } = new();
    public List<ModuleGroupAuraSnapshot> Auras { get; set; } = new();
    public Dictionary<int, GroupDebuffSlot> Debuffs { get; set; } = new();

    public ModuleGroupSnapshot Clone() => new()
    {
        State = new List<string>(State ?? []),
        Auras = (Auras ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        Debuffs = new(Debuffs ?? [])
    };
}

public sealed class ModuleGroupAuraSnapshot
{
    public bool HighPrecision { get; set; }
    private int? _maxApps;
    public string Name { get; set; } = string.Empty;
    public long? SpellId { get; set; }
    public List<long> SpellIds { get; set; } = new();
    public int? MaxApps { get => _maxApps; set => _maxApps = value is > 0 ? 1 : null; }

    public ModuleGroupAuraSnapshot Clone() => new()
    {
        Name = Name,
        SpellId = SpellId,
        SpellIds = new List<long>(SpellIds ?? []),
        HighPrecision = HighPrecision,
        MaxApps = MaxApps
    };
}

public sealed class ModuleMacrosSnapshot
{
    public List<string> DynamicCommon { get; set; } = new();
    public List<ModuleMacroEntrySnapshot> StaticSpells { get; set; } = new();
    public List<ModuleMacroEntrySnapshot> SpecialSpells { get; set; } = new();

    public ModuleMacrosSnapshot Clone() => new()
    {
        DynamicCommon = new List<string>(DynamicCommon ?? []),
        StaticSpells = (StaticSpells ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList(),
        SpecialSpells = (SpecialSpells ?? []).Where(entry => entry is not null).Select(entry => entry.Clone()).ToList()
    };
}

public sealed class ModuleMacroEntrySnapshot
{
    public string Text { get; set; } = string.Empty;

    // 对特殊宏表示必须手工维护的技能名，并以 Lua 行尾注释持久化。
    public string? Comment { get; set; }

    public ModuleMacroEntrySnapshot Clone() => (ModuleMacroEntrySnapshot)MemberwiseClone();
}
