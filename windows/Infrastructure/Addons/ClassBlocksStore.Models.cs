namespace Core;

internal static partial class ClassBlocksStore
{
    public sealed class ClassFileDocument
    {
        public string FilePath { get; set; } = string.Empty;
        public string SourceText { get; set; } = string.Empty;
        public int TableStart { get; set; }
        public int TableEndExclusive { get; set; }
        public Dictionary<int, SpecBlocks> Specs { get; set; } = new();
        public List<SpellsListEntry> SpellsList { get; set; } = new();
        public HashSet<long> DeletedSpellsListOriginalIds { get; } = new();
        public List<ItemsListEntry> ItemsList { get; set; } = new();
        public HashSet<long> DeletedItemsListOriginalIds { get; } = new();
        public bool IsModernFormat { get; set; }
    }

    public sealed class SpellsListEntry
    {
        public long SpellId { get; set; }
        public int Index { get; set; }
        public string Name { get; set; } = string.Empty;
        public int? Rank { get; set; }
        public long OriginalSpellId { get; set; }
        public int OriginalIndex { get; set; }
        public string OriginalName { get; set; } = string.Empty;
        public int? OriginalRank { get; set; }
    }

    public sealed class ItemsListEntry
    {
        public long ItemId { get; set; }
        public int Index { get; set; }
        public string Name { get; set; } = string.Empty;
        public long OriginalItemId { get; set; }
        public int OriginalIndex { get; set; }
        public string OriginalName { get; set; } = string.Empty;
    }

    public sealed class SpecBlocks
    {
        public bool NestedStates { get; set; } = true;
        public List<string> FlatStates { get; } = new();
        public Dictionary<string, List<string>> CategorizedStates { get; } = new(StringComparer.Ordinal)
        {
            [ClassStateCatalog.CategoryState] = new List<string>(),
            [ClassStateCatalog.CategorySpecial] = new List<string>(),
            [ClassStateCatalog.CategoryResource] = new List<string>(),
            [ClassStateCatalog.CategoryRegion] = new List<string>(),
            [ClassStateCatalog.CategoryConfig] = new List<string>(),
            [ClassStateCatalog.CategoryTarget] = new List<string>(),
            [ClassStateCatalog.CategoryFocus] = new List<string>(),
            [ClassStateCatalog.CategoryMouseover] = new List<string>(),
            [ClassStateCatalog.CategoryPet] = new List<string>(),
            [ClassStateCatalog.CategoryBoss1] = new List<string>(),
            [ClassStateCatalog.CategoryBoss2] = new List<string>(),
            [ClassStateCatalog.CategoryBoss3] = new List<string>(),
            [ClassStateCatalog.CategoryBoss4] = new List<string>(),
            [ClassStateCatalog.CategoryBoss5] = new List<string>()
        };

        public List<AuraEntry> PlayerAuras { get; } = new();
        public Dictionary<int, PlayerDebuffSlot> PlayerDebuffs { get; set; } = new();
        public List<ItemEntry> Items { get; } = new();
        public Dictionary<int, EquippedItemSlot> EquippedItems { get; set; } = new();
        public Dictionary<int, TotemSlot> Totems { get; set; } = new();
        public HashSet<string> Stats { get; set; } = new(StringComparer.Ordinal);
        public TraitsConfig? Traits { get; set; }
        public List<AuraEntry> TargetHarmfulAuras { get; } = new();
        public List<AuraEntry> TargetHelpfulAuras { get; } = new();
        public List<AuraEntry> FocusHarmfulAuras { get; } = new();
        public List<AuraEntry> FocusHelpfulAuras { get; } = new();
        public List<AuraEntry> Boss1HarmfulAuras { get; } = new();
        public List<AuraEntry> Boss2HarmfulAuras { get; } = new();
        public List<AuraEntry> Boss3HarmfulAuras { get; } = new();
        public List<AuraEntry> Boss4HarmfulAuras { get; } = new();
        public List<AuraEntry> Boss5HarmfulAuras { get; } = new();
        public List<SpellEntry> Spells { get; } = new();
        public List<TalentEntry> Talents { get; } = new();
        public List<OverrideEntry> Overrides { get; } = new();
        public List<string> Current { get; } = new();
        public List<UsableSpellLayout.Entry> Usable { get; } = new();
        public bool? Timeline { get; set; }
        public GroupBlocks? Group { get; set; }
        public NameplateBlocks? Nameplates { get; set; } = new();
    }

    public sealed class AuraEntry
    {
        public bool HighPrecision { get; set; }
        public string Name { get; set; } = string.Empty;
        public long? SpellId { get; set; }
        public List<long> SpellIds { get; } = new();
        public int? MaxApps { get; set; }
        public bool IsPlayer { get; set; }
    }

    public sealed class ItemEntry
    {
        public bool HighPrecision { get; set; }
        public long? ItemId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsEquipped { get; set; }
    }

    public sealed class TalentEntry
    {
        public long SpellId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public sealed class OverrideEntry
    {
        public string Name { get; set; } = string.Empty;
        public long OriginalId { get; set; }
        public long?[] TargetIds { get; set; } = new long?[OverrideSpellLayout.TargetCount];
    }

    public sealed class SpellEntry
    {
        public bool HighPrecision { get; set; }
        public string Name { get; set; } = string.Empty;
        public long SpellId { get; set; }
        public bool Charge { get; set; }
        public bool ShowDuration { get; set; }
        public int? CastCount { get; set; }
        public bool ForcedKnown { get; set; }
        public bool InSpellBook { get; set; }
        public bool UseSpellName { get; set; }
    }

    public sealed class GroupBlocks
    {
        public bool GroupSwitch { get; set; } = true;
        public List<string> State { get; } = new();
        public List<GroupAuraEntry> Auras { get; } = new();
        public Dictionary<int, GroupDebuffSlot> Debuffs { get; set; } = new();
    }

    public sealed class GroupAuraEntry
    {
        public bool HighPrecision { get; set; }
        public string Name { get; set; } = string.Empty;
        public long? SpellId { get; set; }
        public List<long> SpellIds { get; } = new();
        public int? MaxApps { get; set; }
    }

    // 生命值/距离/战斗是固定像素；配置保存光环列表及可选的锁喉类型、仇恨值、施法和目标开关。
    public sealed class NameplateBlocks
    {
        // null 保留旧配置省略值；正式服奇袭的有效默认值为 true。
        public bool? ImprovedGarrote { get; set; }
        public bool? Threat { get; set; }
        public bool? CastSpell { get; set; }
        public bool? CastCountdown { get; set; }
        public bool? Target { get; set; }
        public List<AuraEntry> Auras { get; } = new();
    }
}
