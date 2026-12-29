using System.Text;
using static Core.LuaLiteParser;

namespace Core;

/// <summary>
/// 读写 Yonaguni class/*.lua 中的 ClassBlocks（states/auras/spells/items/group/nameplates），
/// 同时读写 spellsList 与 itemsList；保存时替换 ClassBlocks 表字面量，并原位更新列表条目。
/// </summary>
internal static partial class ClassBlocksStore
{
    public static ClassFileDocument Load(string filePath)
    {
        var source = File.ReadAllText(filePath, Encoding.UTF8);
        var assignmentName = AddonLuaNames.Assignment(source, "ClassBlocks");
        if (!TryExtractAssignedTable(source, assignmentName, out var table, out var start, out var end))
        {
            throw new InvalidDataException($"{Path.GetFileName(filePath)} 中未找到 {assignmentName}");
        }

        var specs = new Dictionary<int, SpecBlocks>();
        var modern = false;
        foreach (var (key, value) in table.Entries)
        {
            if (key is not long specId || value is not TableValue specTable)
            {
                continue;
            }

            var spec = ParseSpec(specTable, out var specModern);
            modern |= specModern;
            specs[(int)specId] = spec;
        }

        var spellsList = ParseSpellsList(ExtractAssignedTable(source, AddonLuaNames.Assignment(source, "spellsList")));
        var itemsList = ParseItemsList(ExtractAssignedTable(source, AddonLuaNames.Assignment(source, "itemsList")));
        return new ClassFileDocument
        {
            FilePath = filePath,
            SourceText = source,
            TableStart = start,
            TableEndExclusive = end,
            Specs = specs,
            SpellsList = spellsList,
            ItemsList = itemsList,
            IsModernFormat = modern
        };
    }

    private static List<SpellsListEntry> ParseSpellsList(TableValue? table)
    {
        var result = new List<SpellsListEntry>();
        if (table is null)
        {
            return result;
        }

        foreach (var (key, value) in table.Entries)
        {
            if (key is not long spellId || value is not TableValue spell)
            {
                continue;
            }

            var indexValue = spell.GetNumber("index");
            var name = spell.GetString("name")?.Trim();
            if (indexValue is null
                || indexValue.Value <= 0
                || indexValue.Value > int.MaxValue
                || indexValue.Value != Math.Truncate(indexValue.Value)
                || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            result.Add(new SpellsListEntry
            {
                SpellId = spellId,
                Index = (int)indexValue.Value,
                Name = name,
                Rank = ReadSpellRank(spell),
                OriginalSpellId = spellId,
                OriginalIndex = (int)indexValue.Value,
                OriginalName = name,
                OriginalRank = ReadSpellRank(spell)
            });
        }

        return result;
    }

    internal static int? ReadSpellRank(TableValue spell)
    {
        var rank = spell.GetNumber("Rank");
        return rank is >= 1 and <= 255 && rank == Math.Truncate(rank.Value)
            ? (int)rank.Value : null;
    }

    private static List<ItemsListEntry> ParseItemsList(TableValue? table)
    {
        var result = new List<ItemsListEntry>();
        if (table is null)
        {
            return result;
        }

        foreach (var (key, value) in table.Entries)
        {
            if (key is not long itemId || itemId <= 0)
            {
                continue;
            }

            int index = 0;
            string? name = null;
            switch (value)
            {
                case StringValue text:
                    name = text.Value.Trim();
                    break;
                case TableValue item:
                    name = item.GetString("name")?.Trim();
                    var indexValue = item.GetNumber("index");
                    if (indexValue is { } number
                        && number > 0
                        && number <= int.MaxValue
                        && number == Math.Truncate(number))
                    {
                        index = (int)number;
                    }

                    break;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            result.Add(new ItemsListEntry
            {
                ItemId = itemId,
                Index = index,
                Name = name,
                OriginalItemId = itemId,
                OriginalIndex = index,
                OriginalName = name
            });
        }

        AssignMissingItemsListIndices(result);
        return result;
    }

    private static void AssignMissingItemsListIndices(List<ItemsListEntry> entries)
    {
        var used = entries.Where(entry => entry.Index > 0).Select(entry => entry.Index).ToHashSet();
        var next = 1;
        foreach (var entry in entries.Where(entry => entry.Index <= 0))
        {
            while (used.Contains(next))
            {
                next++;
            }

            entry.Index = next;
            used.Add(next);
            next++;
        }
    }

    private static SpecBlocks ParseSpec(TableValue spec, out bool isModern)
    {
        var result = new SpecBlocks();
        isModern = spec.GetTable("states") is not null
            || spec.GetTable("auras") is not null
            || spec.GetTable("spells") is not null
            || spec.GetTable("talents") is not null
            || spec.GetTable("override") is not null
            || spec.GetTable("current") is not null
            || spec.GetTable("usable") is not null
            || spec.GetBool("timeline") is not null
            || spec.GetTable("items") is not null
            || spec.GetTable("equippedItems") is not null
            || spec.GetTable("totems") is not null
            || spec.GetTable("stats") is not null
            || spec.GetTable("traits") is not null
            || spec.GetTable("group") is not null
            || spec.GetTable("nameplates") is not null;

        if (!isModern)
        {
            return result;
        }

        if (spec.GetTable("states") is { } states)
        {
            var hasEnglish = ClassStateCatalog.TopCategories.Any(category =>
                ClassStateCatalog.GetLuaCategoryKey(category) is { } enCat
                && states.GetTable(enCat) is not null);
            var hasLegacyChinese = ClassStateCatalog.TopCategories.Any(category => states.GetTable(category) is not null);
            var nested = hasEnglish || hasLegacyChinese;
            result.NestedStates = nested;
            if (hasEnglish)
            {
                foreach (var category in ClassStateCatalog.TopCategories)
                {
                    if (ClassStateCatalog.GetLuaCategoryKey(category) is not { } enCat
                        || states.GetTable(enCat) is not { } tbl)
                    {
                        continue;
                    }

                    var target = result.CategorizedStates[category];
                    foreach (var name in ClassStateCatalog.GetOrderedNames(category))
                    {
                        if (ClassStateCatalog.GetLuaFieldKey(category, name) is { } enField
                            && tbl.GetBool(enField) == true)
                        {
                            target.Add(name);
                        }
                    }
                }

                RelocateStateFields(result);
            }
            else if (hasLegacyChinese)
            {
                foreach (var category in ClassStateCatalog.TopCategories)
                {
                    if (states.GetTable(category) is not { } list)
                    {
                        continue;
                    }

                    var target = result.CategorizedStates[category];
                    foreach (var item in list.IPairs())
                    {
                        if (item is StringValue name && !string.IsNullOrWhiteSpace(name.Value))
                        {
                            target.Add(name.Value);
                        }
                    }
                }

                RelocateStateFields(result);
            }
            else
            {
                foreach (var item in states.IPairs())
                {
                    if (item is StringValue name && !string.IsNullOrWhiteSpace(name.Value))
                    {
                        result.FlatStates.Add(ClassStateCatalog.NormalizeName(name.Value));
                    }
                }
            }
        }

        if (spec.GetTable("auras") is { } auras)
        {
            var nested = auras.GetTable("player") is not null
                || auras.GetTable("target") is not null
                || auras.GetTable("focus") is not null
                || Enumerable.Range(1, 5).Any(index => auras.GetTable($"boss{index}") is not null);
            if (nested)
            {
                if (auras.GetTable("player") is { } player)
                {
                    var helpful = player.GetTable("helpful");
                    var harmful = player.GetTable("harmful");
                    AppendAuraList(helpful ?? (harmful is null ? player : null), result.PlayerAuras);
                    result.PlayerDebuffs = PlayerDebuffLayout.Read(harmful);
                }
                if (auras.GetTable("target") is { } target)
                {
                    AppendAuraList(target.GetTable("harmful"), result.TargetHarmfulAuras);
                    AppendAuraList(target.GetTable("helpful"), result.TargetHelpfulAuras);
                }

                if (auras.GetTable("focus") is { } focus)
                {
                    AppendAuraList(focus.GetTable("harmful"), result.FocusHarmfulAuras);
                    AppendAuraList(focus.GetTable("helpful"), result.FocusHelpfulAuras);
                }

                for (var bossIndex = 1; bossIndex <= 5; bossIndex++)
                {
                    if (auras.GetTable($"boss{bossIndex}") is { } boss)
                    {
                        AppendAuraList(boss.GetTable("harmful"), GetBossHarmfulAuras(result, bossIndex));
                    }
                }
            }
            else
            {
                AppendAuraList(auras, result.PlayerAuras);
            }
        }

        if (spec.GetTable("spells") is { } spells)
        {
            foreach (var item in spells.IPairs())
            {
                if (item is not TableValue spell)
                {
                    continue;
                }

                var spellId = spell.GetNumber("spellId");
                if (spellId is null)
                {
                    continue;
                }

                result.Spells.Add(new SpellEntry
                {
                    SpellId = (long)spellId.Value,
                    HighPrecision = spell.GetBool("highPrecision") == true,
                    Name = spell.GetString("name")?.Trim() ?? string.Empty,
                    Charge = spell.GetBool("charge") == true,
                    ShowDuration = spell.GetBool("showDuration") == true,
                    CastCount = ReadEnabledFlag(spell, "castCount"),
                    ForcedKnown = spell.GetBool("forcedKnown") == true,
                    InSpellBook = spell.GetBool("inSpellBook") == true,
                    UseSpellName = spell.GetBool("useSpellName") == true
                });
            }
        }

        if (spec.GetTable("talents") is { } talents)
        {
            foreach (var item in talents.IPairs())
            {
                if (item is not TableValue talent || talent.GetNumber("spellId") is not { } spellId
                    || spellId <= 0 || spellId >= long.MaxValue || spellId != Math.Truncate(spellId))
                    throw new InvalidDataException("天赋的法术 ID 必须是正整数。");
                result.Talents.Add(new TalentEntry
                {
                    SpellId = (long)spellId,
                    Name = talent.GetString("name")?.Trim() ?? string.Empty
                });
            }
            ValidateTalents(result.Talents);
        }

        result.Overrides.AddRange(OverrideSpellLayout.Read(spec.GetTable("override")));
        result.Current.AddRange(CurrentSpellLayout.ReadSpec(spec));
        result.Usable.AddRange(UsableSpellLayout.ReadSpec(spec));
        result.Timeline = spec.GetBool("timeline");

        if (spec.GetTable("items") is { } items)
        {
            AppendItems(items, result.Items);
        }

        result.EquippedItems = EquippedItemLayout.Read(spec.GetTable("equippedItems"));
        result.Totems = TotemLayout.Read(spec.GetTable("totems"));
        result.Stats = PlayerStatLayout.Read(spec.GetTable("stats"));
        result.Traits = TraitsLayout.Read(spec.GetTable("traits"));

        if (spec.GetTable("group") is { } group)
        {
            var groupBlocks = new GroupBlocks
            {
                GroupSwitch = group.GetBool("groupSwitch") ?? true
            };
            groupBlocks.State.AddRange(GroupStateLayout.Read(group));
            groupBlocks.Debuffs = GroupStateLayout.ReadDebuffs(group);

            if (group.GetTable("aura") is { } auraOffsets)
            {
                foreach (var (key, value) in auraOffsets.Entries.OrderBy(pair => pair.Key is long n ? n : long.MaxValue))
                {
                    if (key is not long || value is not TableValue auraInfo)
                    {
                        continue;
                    }

                    var entry = new GroupAuraEntry
                    {
                        Name = auraInfo.GetString("name")?.Trim() ?? string.Empty,
                        HighPrecision = auraInfo.GetBool("highPrecision") == true,
                        MaxApps = ReadEnabledFlag(auraInfo, "maxApps")
                    };
                    if (auraInfo.GetNumber("spellId") is { } sid)
                    {
                        entry.SpellId = (long)sid;
                    }

                    if (auraInfo.Get("spellIds") is TableValue ids)
                    {
                        foreach (var idItem in ids.IPairs())
                        {
                            if (idItem is NumberValue n)
                            {
                                entry.SpellIds.Add((long)n.Value);
                            }
                        }
                    }

                    groupBlocks.Auras.Add(entry);
                }
            }

            result.Group = groupBlocks;
        }

        if (spec.GetTable("nameplates") is { } nameplates)
        {
            var blocks = new NameplateBlocks
            {
                ImprovedGarrote = nameplates.GetBool("improvedGarrote"),
                Threat = nameplates.GetBool("threat"),
                CastSpell = nameplates.GetBool("castSpell"),
                CastCountdown = nameplates.GetBool("castCountdown"),
                Target = nameplates.GetBool("target")
            };
            AppendAuraList(nameplates.GetTable("auras"), blocks.Auras);
            result.Nameplates = blocks;
        }
        else
        {
            result.Nameplates = new NameplateBlocks();
        }

        return result;
    }

    private static void AppendItems(TableValue list, List<ItemEntry> target)
    {
        var seenIds = new HashSet<long>();
        foreach (var (key, value) in list.Entries)
        {
            if (key is not long itemId
                || itemId <= 0
                || value is not TableValue itemTable
                || !seenIds.Add(itemId))
            {
                continue;
            }

            var name = itemTable.GetString("name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                seenIds.Remove(itemId);
                continue;
            }

            target.Add(new ItemEntry
            {
                ItemId = itemId,
                Name = name,
                HighPrecision = itemTable.GetBool("highPrecision") == true,
                IsEquipped = itemTable.GetBool("isEquipped") == true
            });
        }

        target.Sort((left, right) => CompareItemIds(left.ItemId, right.ItemId));
    }

    private static int CompareItemIds(long? left, long? right)
        => left switch
        {
            null when right is null => 0,
            null => 1,
            _ when right is null => -1,
            _ => left.Value.CompareTo(right.Value)
        };

    private static void AppendAuraList(TableValue? list, List<AuraEntry> target)
    {
        if (list is null)
        {
            return;
        }

        foreach (var item in list.IPairs())
        {
            if (item is not TableValue aura)
            {
                continue;
            }

            var entry = new AuraEntry
            {
                Name = aura.GetString("name")?.Trim() ?? string.Empty,
                HighPrecision = aura.GetBool("highPrecision") == true,
                MaxApps = ReadEnabledFlag(aura, "maxApps"),
                IsPlayer = aura.GetBool("isPlayer") == true
            };
            if (aura.GetNumber("spellId") is { } sid)
            {
                entry.SpellId = (long)sid;
            }

            if (aura.Get("spellIds") is TableValue ids)
            {
                foreach (var idItem in ids.IPairs())
                {
                    if (idItem is NumberValue n)
                    {
                        entry.SpellIds.Add((long)n.Value);
                    }
                }
            }

            target.Add(entry);
        }
    }

    internal static void RelocateStateFields(SpecBlocks spec)
    {
        ClassStateCatalog.NormalizeNames(spec.FlatStates);
        if (!spec.NestedStates)
        {
            return;
        }

        ClassStateCatalog.RelocateRegionFields(spec.CategorizedStates);

        if (!spec.CategorizedStates.TryGetValue(ClassStateCatalog.CategoryState, out var stateList)
            || !spec.CategorizedStates.TryGetValue(ClassStateCatalog.CategorySpecial, out var specialList))
        {
            return;
        }

        for (var index = 0; index < stateList.Count;)
        {
            var name = stateList[index];
            if (!ClassStateCatalog.IsKnown(ClassStateCatalog.CategorySpecial, name)
                || ClassStateCatalog.IsKnown(ClassStateCatalog.CategoryState, name))
            {
                index++;
                continue;
            }

            stateList.RemoveAt(index);
            if (!specialList.Contains(name, StringComparer.Ordinal))
            {
                specialList.Add(name);
            }
        }
    }

    private static List<AuraEntry> GetBossHarmfulAuras(SpecBlocks spec, int bossIndex) => bossIndex switch
    {
        1 => spec.Boss1HarmfulAuras,
        2 => spec.Boss2HarmfulAuras,
        3 => spec.Boss3HarmfulAuras,
        4 => spec.Boss4HarmfulAuras,
        5 => spec.Boss5HarmfulAuras,
        _ => throw new ArgumentOutOfRangeException(nameof(bossIndex))
    };

    // 内部开关使用可空的 1 表示启用；Lua 读取保留布尔及数字格式，保存统一写 true。
    private static int? ReadEnabledFlag(TableValue table, string key)
        => table.GetBool(key) == true || table.GetNumber(key) is > 0 ? 1 : null;
}
