using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static Core.LuaLiteParser;

namespace Core;

internal static partial class ClassBlocksStore
{
    public static void Save(ClassFileDocument document)
    {
        if (!document.IsModernFormat)
        {
            throw new InvalidOperationException("当前文件仍是旧版稀疏索引 ClassBlocks，无法用图形编辑器保存。");
        }

        var fileStem = AddonConventions.StripVersionFilePrefix(Path.GetFileNameWithoutExtension(document.FilePath));
        var isForever = AddonConventions.TryDetectForeverFromFileName(document.FilePath, out var detectedForever)
            && detectedForever;
        var classId = ClassNames.GetClasses().FirstOrDefault(item =>
            ClassNames.GetConfigFileName(item.Id).Equals(fileStem, StringComparison.OrdinalIgnoreCase)).Id;
        foreach (var (specId, spec) in document.Specs)
            YonaguniConfigConverter.EnsurePixelCapacity(spec, $"{Path.GetFileName(document.FilePath)}[{specId}]",
                NameplateStateLayout.SupportsImprovedGarrote(isForever, classId, specId),
                EncounterTimelineStateLayout.IsSupported(isForever));

        var updated = UpdateSpellsListEntries(
            document.SourceText,
            document.SpellsList,
            document.DeletedSpellsListOriginalIds);
        updated = UpdateItemsListEntries(
            updated,
            document.ItemsList,
            document.DeletedItemsListOriginalIds);
        if (!TryExtractAssignedTable(updated, AddonLuaNames.Assignment(updated, "ClassBlocks"), out _, out var classBlocksStart, out var classBlocksEnd))
        {
            throw new InvalidOperationException("保存前无法重新定位 ClassBlocks 表。");
        }

        var serialized = SerializeClassBlocks(document.Specs);
        updated = updated[..classBlocksStart]
            + serialized
            + updated[classBlocksEnd..];
        AtomicFile.WriteAllText(document.FilePath, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        document.SourceText = updated;
        document.TableStart = classBlocksStart;
        document.TableEndExclusive = classBlocksStart + serialized.Length;
        foreach (var spell in document.SpellsList)
        {
            spell.OriginalSpellId = spell.SpellId;
            spell.OriginalIndex = spell.Index;
            spell.OriginalName = spell.Name;
            spell.OriginalRank = spell.Rank;
        }

        document.DeletedSpellsListOriginalIds.Clear();
        foreach (var item in document.ItemsList)
        {
            item.OriginalItemId = item.ItemId;
            item.OriginalIndex = item.Index;
            item.OriginalName = item.Name;
        }

        document.DeletedItemsListOriginalIds.Clear();
    }

    private static string UpdateSpellsListEntries(
        string source,
        IReadOnlyList<SpellsListEntry> entries,
        IReadOnlySet<long> deletedOriginalIds)
    {
        var spellsListAssignmentName = AddonLuaNames.Assignment(source, "spellsList");
        var newEntries = entries.Where(entry => entry.OriginalSpellId == 0).ToArray();
        var changedEntries = entries
            .Where(entry => entry.OriginalSpellId != 0
                && (entry.SpellId != entry.OriginalSpellId
                || entry.Index != entry.OriginalIndex
                || entry.Rank != entry.OriginalRank
                || !string.Equals(entry.Name, entry.OriginalName, StringComparison.Ordinal)))
            .ToDictionary(entry => entry.OriginalSpellId);
        if (changedEntries.Count == 0 && newEntries.Length == 0 && deletedOriginalIds.Count == 0)
        {
            return source;
        }

        if (!TryExtractAssignedTable(source, spellsListAssignmentName, out _, out var tableStart, out var tableEnd))
        {
            throw new InvalidOperationException($"当前文件中未找到 {spellsListAssignmentName}，无法保存技能列表。");
        }

        var tableText = source[tableStart..tableEnd];
        var updatedOriginalIds = new HashSet<long>();
        var deletedIdsFound = new HashSet<long>();
        var pattern = new Regex(
            """^(?<prefix>[ \t]*\[[ \t]*)(?<spellId>\d+)(?<beforeIndex>[ \t]*\][ \t]*=[ \t]*\{[ \t]*index[ \t]*=[ \t]*)(?<index>\d+)(?<beforeName>[ \t]*,[ \t]*name[ \t]*=[ \t]*)(?<name>"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*')(?<suffix>[^\r\n]*)(?<lineEnd>\r?\n|$)""",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);

        var updatedTable = pattern.Replace(tableText, match =>
        {
            if (!long.TryParse(match.Groups["spellId"].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out var originalSpellId))
            {
                return match.Value;
            }

            if (deletedOriginalIds.Contains(originalSpellId))
            {
                deletedIdsFound.Add(originalSpellId);
                return string.Empty;
            }

            if (!changedEntries.TryGetValue(originalSpellId, out var entry))
            {
                return match.Value;
            }

            updatedOriginalIds.Add(originalSpellId);
            var quotedName = match.Groups["name"].Value;
            var quote = quotedName[0];
            return match.Groups["prefix"].Value
                + entry.SpellId.ToString(CultureInfo.InvariantCulture)
                + match.Groups["beforeIndex"].Value
                + entry.Index.ToString(CultureInfo.InvariantCulture)
                + match.Groups["beforeName"].Value
                + quote
                + EscapeLuaString(entry.Name, quote)
                + quote
                + UpdateSpellRankSuffix(match.Groups["suffix"].Value, entry.Rank)
                + match.Groups["lineEnd"].Value;
        });

        var missing = changedEntries.Keys.Where(id => !updatedOriginalIds.Contains(id)).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"无法在 {spellsListAssignmentName} 中定位法术 ID {string.Join(", ", missing)} 的原始条目。");
        }

        var missingDeleted = deletedOriginalIds.Where(id => !deletedIdsFound.Contains(id)).ToArray();
        if (missingDeleted.Length > 0)
        {
            throw new InvalidOperationException(
                $"无法在 {spellsListAssignmentName} 中定位待删除的法术 ID {string.Join(", ", missingDeleted)}。");
        }

        if (newEntries.Length > 0)
        {
            var newline = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var closingBraceIndex = updatedTable.Length - 1;
            var closingLineBreak = updatedTable.LastIndexOf('\n', Math.Max(0, closingBraceIndex - 1));
            var insertionIndex = closingLineBreak >= 0 ? closingLineBreak + 1 : closingBraceIndex;
            var insertion = new StringBuilder();
            if (closingLineBreak < 0)
            {
                insertion.Append(newline);
            }

            foreach (var entry in newEntries.OrderBy(entry => entry.Index))
            {
                insertion.Append("    [")
                    .Append(entry.SpellId.ToString(CultureInfo.InvariantCulture))
                    .Append("] = { index = ")
                    .Append(entry.Index.ToString(CultureInfo.InvariantCulture))
                    .Append(", name = \"")
                    .Append(EscapeLuaString(entry.Name, '"'))
                    .Append('"');
                if (entry.Rank is { } rank)
                {
                    insertion.Append(", Rank = ").Append(rank.ToString(CultureInfo.InvariantCulture));
                }
                insertion.Append(" },")
                    .Append(newline);
            }

            updatedTable = updatedTable.Insert(insertionIndex, insertion.ToString());
        }

        return source[..tableStart] + updatedTable + source[tableEnd..];
    }

    private static string UpdateSpellRankSuffix(string suffix, int? rank)
    {
        var closingBrace = suffix.IndexOf('}');
        if (closingBrace < 0) return suffix;
        var fields = suffix[..closingBrace];
        var pattern = new Regex(@",\s*Rank\s*=\s*\d+", RegexOptions.CultureInvariant);
        if (pattern.IsMatch(fields))
        {
            fields = pattern.Replace(fields, rank is { } value
                ? ", Rank = " + value.ToString(CultureInfo.InvariantCulture) : "");
        }
        else if (rank is { } value)
        {
            fields = fields.TrimEnd();
            fields += (fields.EndsWith(',') ? " Rank = " : ", Rank = ")
                + value.ToString(CultureInfo.InvariantCulture) + " ";
        }
        return fields + suffix[closingBrace..];
    }

    private static string UpdateItemsListEntries(
        string source,
        IReadOnlyList<ItemsListEntry> entries,
        IReadOnlySet<long> deletedOriginalIds)
    {
        var itemsListAssignmentName = AddonLuaNames.Assignment(source, "itemsList");
        var spellsListAssignmentName = AddonLuaNames.Assignment(source, "spellsList");
        var newline = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        if (!TryExtractAssignedTable(source, itemsListAssignmentName, out _, out var tableStart, out var tableEnd))
        {
            if (!TryExtractAssignedTable(source, spellsListAssignmentName, out _, out _, out var spellsEnd))
            {
                throw new InvalidOperationException(
                    $"当前文件中未找到 {spellsListAssignmentName}，无法写入物品列表。");
            }

            return source[..spellsEnd]
                + newline
                + newline
                + SerializeItemsListAssignment(entries, newline, itemsListAssignmentName)
                + source[spellsEnd..];
        }

        var newEntries = entries.Where(entry => entry.OriginalItemId == 0).ToArray();
        var changedEntries = entries
            .Where(entry => entry.OriginalItemId != 0
                && (entry.ItemId != entry.OriginalItemId
                    || entry.Index != entry.OriginalIndex
                    || !string.Equals(entry.Name, entry.OriginalName, StringComparison.Ordinal)))
            .ToDictionary(entry => entry.OriginalItemId);
        var tableText = source[tableStart..tableEnd];
        var usesIndexedObjectEntries = tableText.Contains("index =", StringComparison.Ordinal);
        if (changedEntries.Count == 0
            && newEntries.Length == 0
            && deletedOriginalIds.Count == 0
            && (entries.Count == 0 || usesIndexedObjectEntries))
        {
            return source;
        }

        return source[..tableStart]
            + SerializeItemsListTableLiteral(entries, newline)
            + source[tableEnd..];
    }

    private static string SerializeItemsListAssignment(IReadOnlyList<ItemsListEntry> entries, string newline, string assignmentName)
        => assignmentName + " = " + SerializeItemsListTableLiteral(entries, newline);

    private static string SerializeItemsListTableLiteral(IReadOnlyList<ItemsListEntry> entries, string newline)
    {
        if (entries.Count == 0)
        {
            return "{}";
        }

        var builder = new StringBuilder();
        builder.Append('{').Append(newline);
        foreach (var entry in entries.OrderBy(item => item.Index).ThenBy(item => item.ItemId))
        {
            builder.Append("    [")
                .Append(entry.ItemId.ToString(CultureInfo.InvariantCulture))
                .Append("] = { index = ")
                .Append(entry.Index.ToString(CultureInfo.InvariantCulture))
                .Append(", name = \"")
                .Append(EscapeLuaString(entry.Name, '"'))
                .Append("\" },")
                .Append(newline);
        }

        builder.Append('}');
        return builder.ToString();
    }

    public static string SerializeClassBlocks(IReadOnlyDictionary<int, SpecBlocks> specs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("{");
        foreach (var specId in specs.Keys.OrderBy(x => x))
        {
            sb.Append("    [").Append(specId).AppendLine("] = {");
            WriteSpec(sb, specs[specId], "        ");
            sb.AppendLine("    },");
        }

        sb.Append('}');
        return sb.ToString();
    }

    private static void WriteSpec(StringBuilder sb, SpecBlocks spec, string indent)
    {
        RelocateStateFields(spec);
        ValidateItemsForSerialization(spec);
        ValidateTalents(spec.Talents);
        OverrideSpellLayout.Validate(spec.Overrides);
        CurrentSpellLayout.Validate(spec.Current);
        UsableSpellLayout.Validate(spec.Usable);

        // states（Lua 端使用英文键布尔表，列出所有可用字段）
        sb.Append(indent).AppendLine("states = {");
        if (spec.NestedStates)
        {
            foreach (var category in ClassStateCatalog.TopCategories)
            {
                if (ClassStateCatalog.GetLuaCategoryKey(category) is not { } enCat)
                {
                    continue;
                }

                var enabledSet = spec.CategorizedStates.GetValueOrDefault(category)?.ToHashSet(StringComparer.Ordinal)
                    ?? [];
                sb.Append(indent).Append("    ").Append(enCat).AppendLine(" = {");
                foreach (var name in ClassStateCatalog.GetOrderedNames(category))
                {
                    if (ClassStateCatalog.GetLuaFieldKey(category, name) is not { } enField)
                    {
                        continue;
                    }

                    sb.Append(indent).Append("        ").Append(enField).Append(" = ")
                        .Append(enabledSet.Contains(name) ? "true" : "false").AppendLine(",");
                }

                sb.Append(indent).AppendLine("    },");
            }
        }
        else
        {
            foreach (var name in spec.FlatStates)
            {
                sb.Append(indent).Append("    \"").Append(Escape(name)).AppendLine("\",");
            }
        }

        sb.Append(indent).AppendLine("},");

        // auras
        var hasAuras = spec.PlayerAuras.Count > 0 || spec.PlayerDebuffs.Count > 0
            || spec.TargetHarmfulAuras.Count > 0
            || spec.TargetHelpfulAuras.Count > 0
            || spec.FocusHarmfulAuras.Count > 0
            || spec.FocusHelpfulAuras.Count > 0
            || Enumerable.Range(1, 5).Any(index => GetBossHarmfulAuras(spec, index).Count > 0);
        if (hasAuras)
        {
            sb.Append(indent).AppendLine("auras = {");
            WritePlayerAuras(sb, spec, indent + "    ");
            WriteAuraSplitUnit(sb, "target", spec.TargetHarmfulAuras, spec.TargetHelpfulAuras, indent + "    ");
            WriteAuraSplitUnit(sb, "focus", spec.FocusHarmfulAuras, spec.FocusHelpfulAuras, indent + "    ");
            for (var bossIndex = 1; bossIndex <= 5; bossIndex++)
            {
                WriteAuraSplitUnit(sb, $"boss{bossIndex}", GetBossHarmfulAuras(spec, bossIndex), [], indent + "    ");
            }
            sb.Append(indent).AppendLine("},");
        }

        // spells
        if (spec.Spells.Count > 0)
        {
            sb.Append(indent).AppendLine("spells = {");
            foreach (var spell in spec.Spells)
            {
                sb.Append(indent).Append("    { spellId = ").Append(spell.SpellId);
                if (!string.IsNullOrWhiteSpace(spell.Name))
                {
                    sb.Append(", name = \"").Append(Escape(spell.Name)).Append('"');
                }

                if (spell.HighPrecision) sb.Append(", highPrecision = true");
                if (spell.ShowDuration) sb.Append(", showDuration = true");
                if (spell.Charge)
                {
                    sb.Append(", charge = true");
                }

                if (spell.CastCount is > 0)
                {
                    sb.Append(", castCount = true");
                }

                if (spell.ForcedKnown)
                {
                    sb.Append(", forcedKnown = true");
                }

                if (spell.InSpellBook)
                {
                    sb.Append(", inSpellBook = true");
                }

                if (spell.UseSpellName) sb.Append(", useSpellName = true");

                sb.AppendLine(" },");
            }

            sb.Append(indent).AppendLine("},");
        }

        if (spec.Talents.Count > 0)
        {
            sb.Append(indent).AppendLine("talents = {");
            foreach (var talent in spec.Talents)
                sb.Append(indent).Append("    { spellId = ").Append(talent.SpellId)
                    .Append(", name = \"").Append(Escape(talent.Name.Trim())).AppendLine("\" },");
            sb.Append(indent).AppendLine("},");
        }

        // 固定数字键保留中间空槽，不能使用连续数组压缩目标序号。
        if (spec.Overrides.Count > 0)
        {
            sb.Append(indent).AppendLine("override = {");
            foreach (var entry in spec.Overrides.OrderBy(entry => entry.OriginalId))
            {
                sb.Append(indent).Append("    [").Append(entry.OriginalId)
                    .Append("] = { overrideSpellID = { ");
                for (var slot = 0; slot < OverrideSpellLayout.TargetCount; slot++)
                    if (entry.TargetIds[slot] is { } id)
                        sb.Append('[').Append(slot + 1).Append("] = ").Append(id).Append(", ");
                sb.Append("}, name = \"").Append(Escape(entry.Name)).AppendLine("\" },");
            }
            sb.Append(indent).AppendLine("},");
        }

        if (spec.Current.Count > 0)
        {
            sb.Append(indent).AppendLine("current = {");
            foreach (var entry in CurrentSpellLayout.Validate(spec.Current))
                sb.Append(indent).Append("    [").Append(CurrentSpellLayout.IsId(entry) ? entry : "\"" + Escape(entry) + "\"").AppendLine("] = true,");
            sb.Append(indent).AppendLine("},");
        }

        if (spec.Usable.Count > 0)
        {
            sb.Append(indent).AppendLine("usable = {");
            foreach (var entry in UsableSpellLayout.Validate(spec.Usable))
            {
                sb.Append(indent).Append("    [")
                    .Append(UsableSpellLayout.IsId(entry.Identifier) ? entry.Identifier : "\"" + Escape(entry.Identifier) + "\"")
                    .Append(entry.InsufficientPower ? "] = { insufficientPower = true }," : "] = true,")
                    .AppendLine();
            }
            sb.Append(indent).AppendLine("},");
        }

        if (spec.Timeline is { } timeline)
            sb.Append(indent).Append("timeline = ").Append(timeline ? "true" : "false").AppendLine(",");

        // items
        if (spec.Items.Count > 0)
        {
            sb.Append(indent).AppendLine("items = {");
            foreach (var item in spec.Items.OrderBy(item => item.ItemId))
            {
                if (item.ItemId is not { } itemId || itemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
                {
                    throw new InvalidOperationException("物品配置包含无效的 itemId 或空名称。");
                }

                sb.Append(indent).Append("    [").Append(itemId).Append("] = { name = \"")
                    .Append(Escape(item.Name)).Append("\", isEquipped = ")
                    .Append(item.IsEquipped ? "true" : "false");
                if (item.HighPrecision) sb.Append(", highPrecision = true");
                sb.AppendLine(" },");
            }

            sb.Append(indent).AppendLine("},");
        }

        // equippedItems
        EquippedItemLayout.WriteLua(sb, spec.EquippedItems, indent);

        // totems
        TotemLayout.WriteLua(sb, spec.Totems, indent);

        // stats
        PlayerStatLayout.WriteLua(sb, spec.Stats, indent);

        // traits
        TraitsLayout.WriteLua(sb, spec.Traits, indent);

        // group
        if (spec.Group is { } group)
        {
            sb.Append(indent).AppendLine("group = {");
            sb.Append(indent).Append("    groupSwitch = ")
                .Append(group.GroupSwitch ? "true" : "false").AppendLine(",");
            var enabledSet = GroupStateLayout.EnsureRequired(group.State).ToHashSet(StringComparer.Ordinal);
            sb.Append(indent).AppendLine("    state = {");
            foreach (var field in GroupStateLayout.SupportedFields)
            {
                sb.Append(indent).Append("        ").Append(field).Append(" = ")
                    .Append(enabledSet.Contains(field) ? "true" : "false").AppendLine(",");
            }
            sb.Append(indent).AppendLine("    },");

            if (group.Auras.Count > 0)
            {
                sb.Append(indent).AppendLine("    aura = {");
                foreach (var aura in group.Auras)
                {
                    sb.Append(indent).Append("        {");
                    if (!string.IsNullOrWhiteSpace(aura.Name))
                    {
                        sb.Append(" name = \"").Append(Escape(aura.Name)).Append("\",");
                    }

                    WriteSpellIdFields(sb, aura.SpellId, aura.SpellIds);
                    if (aura.HighPrecision) sb.Append(" highPrecision = true,");
                    if (aura.MaxApps is > 0)
                    {
                        sb.Append(" maxApps = true,");
                    }
                    sb.AppendLine(" },");
                }

                sb.Append(indent).AppendLine("    },");
            }

            GroupStateLayout.WriteDebuffsLua(sb, group.Debuffs, indent + "    ");
            sb.Append(indent).AppendLine("},");
        }

        var nameplates = spec.Nameplates ?? new NameplateBlocks();
        sb.Append(indent).AppendLine("nameplates = {");
        if (nameplates.ImprovedGarrote is { } improvedGarrote)
        {
            sb.Append(indent).Append("    improvedGarrote = ")
                .Append(improvedGarrote ? "true" : "false").AppendLine(",");
        }
        if (nameplates.Threat is { } threat)
        {
            sb.Append(indent).Append("    threat = ")
                .Append(threat ? "true" : "false").AppendLine(",");
        }
        if (nameplates.CastSpell is { } castSpell)
        {
            sb.Append(indent).Append("    castSpell = ")
                .Append(castSpell ? "true" : "false").AppendLine(",");
        }
        if (nameplates.CastCountdown is { } castCountdown)
        {
            sb.Append(indent).Append("    castCountdown = ")
                .Append(castCountdown ? "true" : "false").AppendLine(",");
        }
        if (nameplates.Target is { } target)
        {
            sb.Append(indent).Append("    target = ")
                .Append(target ? "true" : "false").AppendLine(",");
        }
        if (nameplates.Auras.Count > 0)
        {
            sb.Append(indent).AppendLine("    auras = {");
            foreach (var aura in nameplates.Auras)
            {
                WriteAuraEntry(sb, aura, indent + "        ");
            }

            sb.Append(indent).AppendLine("    },");
        }

        sb.Append(indent).AppendLine("},");
    }

    internal static void ValidateTalents(IEnumerable<TalentEntry> entries)
    {
        var ids = new HashSet<long>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var row = 0;
        foreach (var entry in entries)
        {
            row++;
            if (entry.SpellId <= 0 || !ids.Add(entry.SpellId))
                throw new InvalidDataException($"天赋第 {row} 行的法术 ID 必须是正整数且不能重复。");
            var name = entry.Name?.Trim() ?? string.Empty;
            if (name.Length == 0 || !names.Add(name))
                throw new InvalidDataException($"天赋第 {row} 行的名称不能为空或重复。");
        }
    }

    private static void ValidateItemsForSerialization(SpecBlocks spec)
    {
        if (spec.Items.Count == 0)
        {
            return;
        }

        var ids = new HashSet<long>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var bareNames = new HashSet<string>(StringComparer.Ordinal);
        if (spec.NestedStates)
        {
            foreach (var category in ClassStateCatalog.BareStateCategories)
            {
                bareNames.UnionWith(spec.CategorizedStates.GetValueOrDefault(category) ?? []);
            }
        }
        else
        {
            bareNames.UnionWith(spec.FlatStates);
        }

        foreach (var item in spec.Items)
        {
            if (item.ItemId is not { } itemId || itemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
            {
                throw new InvalidOperationException("物品配置包含无效的 itemId 或空名称。");
            }

            if (!ids.Add(itemId))
            {
                throw new InvalidOperationException($"物品 itemId {itemId} 重复。");
            }

            if (!names.Add(item.Name))
            {
                throw new InvalidOperationException($"物品名称“{item.Name}”重复。");
            }

            if (bareNames.Contains(item.Name))
            {
                throw new InvalidOperationException($"物品名称“{item.Name}”与状态、特殊、能量、区域或配置开关字段重名。");
            }
        }
    }

    private static void WritePlayerAuras(StringBuilder sb, SpecBlocks spec, string indent)
    {
        if (spec.PlayerAuras.Count == 0 && spec.PlayerDebuffs.Count == 0) return;

        sb.Append(indent).AppendLine("player = {");
        if (spec.PlayerAuras.Count > 0)
        {
            sb.Append(indent).AppendLine("    helpful = {");
            foreach (var aura in spec.PlayerAuras) WriteAuraEntry(sb, aura, indent + "        ");
            sb.Append(indent).AppendLine("    },");
        }

        if (spec.PlayerDebuffs.Count > 0)
        {
            sb.Append(indent).AppendLine("    harmful = {");
            var lastRank = spec.PlayerDebuffs.Keys.Max();
            for (var rank = 1; rank <= lastRank; rank++)
            {
                var slot = spec.PlayerDebuffs.GetValueOrDefault(rank);
                sb.Append(indent).Append("        {");
                if (slot.RemainingDuration) sb.Append(" remainingDuration = true,");
                if (slot.TotalDurationTime) sb.Append(" totalDurationTime = true,");
                if (slot.IsPlayer) sb.Append(" isPlayer = true,");
                sb.AppendLine(slot == default ? "}," : " },");
            }
            sb.Append(indent).AppendLine("    },");
        }
        sb.Append(indent).AppendLine("},");
    }

    private static void WriteAuraSplitUnit(
        StringBuilder sb,
        string unit,
        List<AuraEntry> harmful,
        List<AuraEntry> helpful,
        string indent)
    {
        if (harmful.Count == 0 && helpful.Count == 0)
        {
            return;
        }

        sb.Append(indent).Append(unit).AppendLine(" = {");
        if (harmful.Count > 0)
        {
            sb.Append(indent).AppendLine("    harmful = {");
            foreach (var aura in harmful)
            {
                WriteAuraEntry(sb, aura, indent + "        ");
            }

            sb.Append(indent).AppendLine("    },");
        }

        if (helpful.Count > 0)
        {
            sb.Append(indent).AppendLine("    helpful = {");
            foreach (var aura in helpful)
            {
                WriteAuraEntry(sb, aura, indent + "        ");
            }

            sb.Append(indent).AppendLine("    },");
        }

        sb.Append(indent).AppendLine("},");
    }

    private static void WriteAuraEntry(StringBuilder sb, AuraEntry aura, string indent)
    {
        sb.Append(indent).Append("{");
        if (!string.IsNullOrWhiteSpace(aura.Name))
        {
            sb.Append(" name = \"").Append(Escape(aura.Name)).Append("\",");
        }

        WriteSpellIdFields(sb, aura.SpellId, aura.SpellIds);
        if (aura.HighPrecision) sb.Append(" highPrecision = true,");
        if (aura.MaxApps is > 0)
        {
            sb.Append(" maxApps = true,");
        }

        sb.Append(" isPlayer = ").Append(aura.IsPlayer ? "true" : "false").Append(',');

        sb.AppendLine(" },");
    }

    private static void WriteSpellIdFields(StringBuilder sb, long? spellId, List<long> spellIds)
    {
        if (spellIds.Count > 0)
        {
            sb.Append(" spellIds = { ");
            sb.Append(string.Join(", ", spellIds.Select(id => id.ToString(CultureInfo.InvariantCulture))));
            sb.Append(" },");
        }
        else if (spellId is { } id)
        {
            sb.Append(" spellId = ").Append(id).Append(',');
        }
    }

    private static string EscapeLuaString(string value, char quote)
        => AddonConventions.EscapeLuaString(value, quote);

    private static string Escape(string value)
        => EscapeLuaString(value, '"');
}
