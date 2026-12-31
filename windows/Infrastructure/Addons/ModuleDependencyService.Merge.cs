namespace Core;

internal sealed partial class ModuleDependencyService
{
    private const int MaxSpellsListIndex = 255;

    private static void MergeSpec(
        ClassBlocksStore.SpecBlocks local,
        ModuleSpecSnapshot incoming,
        MergeCounters counters)
    {
        if (local.NestedStates)
        {
            if (incoming.NestedStates)
            {
                foreach (var category in ClassStateCatalog.TopCategories)
                {
                    MergeStrings(local.CategorizedStates[category], incoming.CategorizedStates.GetValueOrDefault(category) ?? [], counters);
                }
            }
            else
            {
                MergeStrings(local.CategorizedStates[ClassStateCatalog.CategoryState], incoming.FlatStates, counters);
            }
        }
        else
        {
            if (incoming.NestedStates)
            {
                foreach (var category in ClassStateCatalog.TopCategories)
                {
                    MergeStrings(local.FlatStates, incoming.CategorizedStates.GetValueOrDefault(category) ?? [], counters);
                }
            }
            else
            {
                MergeStrings(local.FlatStates, incoming.FlatStates, counters);
            }
        }

        ClassBlocksStore.RelocateStateFields(local);

        var reservedNames = new HashSet<string>(StringComparer.Ordinal);
        if (local.NestedStates)
        {
            foreach (var category in ClassStateCatalog.BareStateCategories)
            {
                reservedNames.UnionWith(local.CategorizedStates.GetValueOrDefault(category) ?? []);
            }
        }
        else
        {
            reservedNames.UnionWith(local.FlatStates);
        }
        MergeItems(local.Items, incoming.Items ?? [], reservedNames, counters);
        foreach (var (slot, rawIncomingSlot) in incoming.EquippedItems ?? [])
        {
            if (!EquippedItemLayout.IsValidSlot(slot)) continue;
            var incomingSlot = EquippedItemLayout.Normalize(slot, rawIncomingSlot);
            if (EquippedItemLayout.IsEmpty(incomingSlot)) continue;
            if (!local.EquippedItems.TryGetValue(slot, out var localSlot))
            {
                local.EquippedItems.Add(slot, incomingSlot);
                counters.ConfigAdded++;
                continue;
            }

            var normalizedLocal = EquippedItemLayout.Normalize(slot, localSlot);
            var merged = EquippedItemLayout.Normalize(slot, new EquippedItemSlot(
                ItemId: normalizedLocal.ItemId || incomingSlot.ItemId,
                Cooldown: normalizedLocal.Cooldown || incomingSlot.Cooldown,
                ItemType: normalizedLocal.ItemType || incomingSlot.ItemType,
                ItemSubType: normalizedLocal.ItemSubType || incomingSlot.ItemSubType,
                SetId: normalizedLocal.SetId || incomingSlot.SetId,
                EnchantInfo: normalizedLocal.EnchantInfo || incomingSlot.EnchantInfo));
            if (merged == normalizedLocal) continue;
            local.EquippedItems[slot] = merged;
            counters.ConfigAdded++;
        }

        foreach (var (slot, incomingSlot) in incoming.Totems ?? [])
        {
            if (!TotemLayout.IsValidSlot(slot) || TotemLayout.IsEmpty(incomingSlot)) continue;
            if (!local.Totems.TryGetValue(slot, out var localSlot))
            {
                local.Totems.Add(slot, incomingSlot);
                counters.ConfigAdded++;
                continue;
            }

            var merged = new TotemSlot(
                HaveTotem: localSlot.HaveTotem || incomingSlot.HaveTotem,
                SpellId: localSlot.SpellId || incomingSlot.SpellId,
                Duration: localSlot.Duration || incomingSlot.Duration);
            if (merged == localSlot) continue;
            local.Totems[slot] = merged;
            counters.ConfigAdded++;
        }

        foreach (var statKey in incoming.Stats ?? [])
        {
            if (PlayerStatLayout.IsValidKey(statKey) && local.Stats.Add(statKey))
            {
                counters.ConfigAdded++;
            }
        }

        if (incoming.Traits is { HasAny: true } incomingTraits)
        {
            var localTraits = local.Traits ?? default;
            var mergedTraits = new TraitsConfig(
                Spent: localTraits.Spent || incomingTraits.Spent,
                Ranks: localTraits.Ranks || incomingTraits.Ranks);
            if (mergedTraits != localTraits)
            {
                local.Traits = mergedTraits;
                counters.ConfigAdded++;
            }
        }

        MergeAuras(local.PlayerAuras, incoming.PlayerAuras, PlayerDebuffLayout.HelpfulCategory, counters);
        foreach (var (rank, incomingSlot) in incoming.PlayerDebuffs ?? [])
        {
            if (incomingSlot == default) continue;
            if (!local.PlayerDebuffs.TryGetValue(rank, out var localSlot))
            {
                local.PlayerDebuffs.Add(rank, incomingSlot);
                counters.ConfigAdded++;
                continue;
            }

            var merged = localSlot with
            {
                RemainingDuration = localSlot.RemainingDuration || incomingSlot.RemainingDuration,
                TotalDurationTime = localSlot.TotalDurationTime || incomingSlot.TotalDurationTime
            };
            if (merged == localSlot) continue;
            local.PlayerDebuffs[rank] = merged;
            counters.ConfigAdded++;
        }
        MergeAuras(local.TargetHarmfulAuras, incoming.TargetHarmfulAuras, "目标减益", counters);
        MergeAuras(local.TargetHelpfulAuras, incoming.TargetHelpfulAuras, "目标增益", counters);
        MergeAuras(local.FocusHarmfulAuras, incoming.FocusHarmfulAuras, "焦点减益", counters);
        MergeAuras(local.FocusHelpfulAuras, incoming.FocusHelpfulAuras, "焦点增益", counters);
        MergeAuras(local.Boss1HarmfulAuras, incoming.Boss1HarmfulAuras ?? [], "首领1减益", counters);
        MergeAuras(local.Boss2HarmfulAuras, incoming.Boss2HarmfulAuras ?? [], "首领2减益", counters);
        MergeAuras(local.Boss3HarmfulAuras, incoming.Boss3HarmfulAuras ?? [], "首领3减益", counters);
        MergeAuras(local.Boss4HarmfulAuras, incoming.Boss4HarmfulAuras ?? [], "首领4减益", counters);
        MergeAuras(local.Boss5HarmfulAuras, incoming.Boss5HarmfulAuras ?? [], "首领5减益", counters);
        MergeNameplates(local, incoming.Nameplates, counters);
        MergeSpells(local.Spells, incoming.Spells, counters);
        MergeTalents(local.Talents, incoming.Talents ?? [], counters);
        MergeOverrides(local.Overrides, incoming.Overrides ?? [], counters);
        foreach (var identifier in CurrentSpellLayout.Validate(incoming.Current ?? []))
            if (!local.Current.Contains(identifier, StringComparer.Ordinal))
            {
                local.Current.Add(identifier);
                counters.ConfigAdded++;
            }
        foreach (var entry in UsableSpellLayout.Validate((incoming.Usable ?? [])
                     .Select(item => new UsableSpellLayout.Entry(item?.Identifier ?? "", item?.InsufficientPower == true))))
        {
            if (!local.Usable.Any(existing => string.Equals(existing.Identifier, entry.Identifier, StringComparison.Ordinal)))
            {
                local.Usable.Add(entry);
                counters.ConfigAdded++;
            }
        }
        if (local.Timeline is null && incoming.Timeline is { } timeline)
        {
            local.Timeline = timeline;
            counters.ConfigAdded++;
        }
        MergeGroup(local, incoming.Group, counters);
    }

    private static void MergeGroup(
        ClassBlocksStore.SpecBlocks local,
        ModuleGroupSnapshot? incoming,
        MergeCounters counters)
    {
        if (incoming is null)
        {
            return;
        }

        if (local.Group is null)
        {
            local.Group = new ClassBlocksStore.GroupBlocks();
            counters.ConfigAdded++;
        }

        MergeStrings(local.Group.State, GroupStateLayout.EnsureCurrentRequired(incoming.State ?? []), counters);

        foreach (var (rank, incomingSlot) in incoming.Debuffs ?? [])
        {
            if (incomingSlot == default) continue;
            if (!local.Group.Debuffs.TryGetValue(rank, out var localSlot))
            {
                local.Group.Debuffs.Add(rank, incomingSlot);
                counters.ConfigAdded++;
                continue;
            }

            var merged = localSlot with
            {
                RemainingDuration = localSlot.RemainingDuration || incomingSlot.RemainingDuration,
                TotalDurationTime = localSlot.TotalDurationTime || incomingSlot.TotalDurationTime,
                Icon = localSlot.Icon || incomingSlot.Icon
            };
            if (merged == localSlot) continue;
            local.Group.Debuffs[rank] = merged;
            counters.ConfigAdded++;
        }

        foreach (var aura in incoming.Auras ?? [])
        {
            var existing = local.Group.Auras.FirstOrDefault(item => SpellIdentityMatches(
                GetAuraSpellIds(item.SpellId, item.SpellIds), item.Name,
                GetAuraSpellIds(aura.SpellId, aura.SpellIds), aura.Name));
            if (existing is null)
            {
                var added = new ClassBlocksStore.GroupAuraEntry
                {
                    Name = aura.Name,
                    HighPrecision = aura.HighPrecision,
                    SpellId = aura.SpellId,
                    MaxApps = aura.MaxApps
                };
                if (aura.SpellIds is { Count: > 0 })
                {
                    added.SpellIds.AddRange(GetAuraSpellIds(aura.SpellId, aura.SpellIds));
                }
                local.Group.Auras.Add(added);
                counters.ConfigAdded++;
                continue;
            }

            // 复用光环元数据合并规则；队伍光环不携带玩家施放筛选。
            var merged = new ClassBlocksStore.AuraEntry
            {
                Name = existing.Name,
                HighPrecision = existing.HighPrecision,
                SpellId = existing.SpellId ?? existing.SpellIds.Cast<long?>().FirstOrDefault(),
                MaxApps = existing.MaxApps,
                IsPlayer = true
            };
            merged.SpellIds.AddRange(existing.SpellIds);
            MergeAuraMetadataCore(merged, aura.Name, aura.SpellId, aura.SpellIds, aura.MaxApps,
                incomingIsPlayer: true, aura.HighPrecision, "队伍光环", counters);
            existing.Name = merged.Name;
            existing.SpellId = merged.SpellId;
            existing.MaxApps = merged.MaxApps;
            existing.SpellIds.Clear();
            // Lua 序列化在有 spellIds 时只写列表，因此列表必须包含原来的主 ID。
            if (merged.SpellIds.Count > 0)
            {
                existing.SpellIds.AddRange(GetAuraSpellIds(merged.SpellId, merged.SpellIds));
            }
        }
    }

    private static void MergeNameplates(
        ClassBlocksStore.SpecBlocks local,
        ModuleNameplateSnapshot? incoming,
        MergeCounters counters)
    {
        if (incoming is null)
        {
            return;
        }

        if (local.Nameplates is null)
        {
            local.Nameplates = new ClassBlocksStore.NameplateBlocks
            {
                ImprovedGarrote = incoming.ImprovedGarrote,
                Threat = incoming.Threat,
                CastSpell = incoming.CastSpell,
                CastCountdown = incoming.CastCountdown,
                Target = incoming.Target
            };
            counters.ConfigAdded++;
        }
        else
        {
            if (incoming.ImprovedGarrote == true && local.Nameplates.ImprovedGarrote != true)
            {
                local.Nameplates.ImprovedGarrote = true;
                counters.ConfigAdded++;
            }

            if (incoming.Threat == true && local.Nameplates.Threat != true)
            {
                local.Nameplates.Threat = true;
                counters.ConfigAdded++;
            }

            if (incoming.CastSpell == true && local.Nameplates.CastSpell != true)
            {
                local.Nameplates.CastSpell = true;
                counters.ConfigAdded++;
            }

            if (incoming.CastCountdown == true && local.Nameplates.CastCountdown != true)
            {
                local.Nameplates.CastCountdown = true;
                counters.ConfigAdded++;
            }

            if (incoming.Target == true && local.Nameplates.Target != true)
            {
                local.Nameplates.Target = true;
                counters.ConfigAdded++;
            }
        }

        MergeAuras(local.Nameplates.Auras, incoming.Auras ?? [], "姓名板光环", counters);
    }

    private static void MergeStrings(List<string> local, IEnumerable<string> incoming, MergeCounters counters)
    {
        var existing = new HashSet<string>(local, StringComparer.Ordinal);
        foreach (var value in incoming.Select(item => item?.Trim() ?? string.Empty).Where(item => item.Length > 0))
        {
            if (existing.Add(value))
            {
                local.Add(value);
                counters.ConfigAdded++;
            }
        }
    }

    private static void MergeAuras(
        List<ClassBlocksStore.AuraEntry> local,
        IEnumerable<ModuleAuraSnapshot> incoming,
        string label,
        MergeCounters counters)
    {
        CompactLocalAuras(local, label, counters);

        foreach (var entry in incoming)
        {
            var existing = local.FirstOrDefault(item => AuraIdentityMatches(item, entry));
            if (existing is not null)
            {
                MergeAuraMetadata(existing, entry, label, counters);
                continue;
            }

            var added = new ClassBlocksStore.AuraEntry
            {
                Name = entry.Name,
                HighPrecision = entry.HighPrecision,
                SpellId = entry.SpellId,
                MaxApps = entry.MaxApps,
                IsPlayer = entry.IsPlayer
            };
            added.SpellIds.AddRange(entry.SpellIds);
            local.Add(added);
            counters.ConfigAdded++;
        }
    }

    private static void CompactLocalAuras(
        List<ClassBlocksStore.AuraEntry> local,
        string label,
        MergeCounters counters)
    {
        for (var index = 0; index < local.Count; index++)
        {
            var current = local[index];
            var existing = local.Take(index).FirstOrDefault(item => AuraIdentityMatches(item, current));
            if (existing is null)
            {
                continue;
            }

            MergeAuraMetadata(existing, current, label, counters);
            local.RemoveAt(index--);
            counters.ConfigUpdated++;
        }
    }

    private static void MergeAuraMetadata(
        ClassBlocksStore.AuraEntry target,
        ClassBlocksStore.AuraEntry incoming,
        string label,
        MergeCounters counters)
    {
        MergeAuraMetadataCore(
            target,
            incoming.Name,
            incoming.SpellId,
            incoming.SpellIds,
            incoming.MaxApps,
            incoming.IsPlayer,
            incoming.HighPrecision,
            label,
            counters);
    }

    private static void MergeAuraMetadata(
        ClassBlocksStore.AuraEntry target,
        ModuleAuraSnapshot incoming,
        string label,
        MergeCounters counters)
    {
        MergeAuraMetadataCore(
            target,
            incoming.Name,
            incoming.SpellId,
            incoming.SpellIds,
            incoming.MaxApps,
            incoming.IsPlayer,
            incoming.HighPrecision,
            label,
            counters);
    }

    private static void MergeAuraMetadataCore(
        ClassBlocksStore.AuraEntry target,
        string? incomingName,
        long? incomingSpellId,
        IEnumerable<long>? incomingSpellIds,
        int? incomingMaxApps,
        bool incomingIsPlayer,
        bool incomingHighPrecision,
        string label,
        MergeCounters counters)
    {
        var changed = false;
        if (target.SpellId is null && incomingSpellId is > 0)
        {
            target.SpellId = incomingSpellId;
            changed = true;
        }

        foreach (var spellId in GetAuraSpellIds(incomingSpellId, incomingSpellIds))
        {
            if (target.SpellId != spellId && !target.SpellIds.Contains(spellId))
            {
                target.SpellIds.Add(spellId);
                changed = true;
            }
        }

        if (target.MaxApps is null && incomingMaxApps is not null)
        {
            target.MaxApps = incomingMaxApps;
            changed = true;
        }
        else if (target.MaxApps is not null
                 && incomingMaxApps is not null
                 && target.MaxApps != incomingMaxApps)
        {
            counters.Conflicts.Add(
                $"{label}“{DisplayName(incomingName, incomingSpellId)}”的 maxApps 存在差异："
                + $"本地 {target.MaxApps}、模块 {incomingMaxApps}，已保留本地。");
        }

        if (string.IsNullOrWhiteSpace(target.Name) && !string.IsNullOrWhiteSpace(incomingName))
        {
            target.Name = incomingName;
            changed = true;
        }

        ReportPrecisionConflict(target.HighPrecision, incomingHighPrecision, label, counters);

        if (target.IsPlayer != incomingIsPlayer)
        {
            counters.Conflicts.Add(
                $"{label}“{DisplayName(incomingName, incomingSpellId)}”的玩家施放筛选存在差异："
                + $"本地 {target.IsPlayer}、模块 {incomingIsPlayer}，已保留本地。");
        }

        if (changed)
        {
            counters.ConfigUpdated++;
        }
    }

    private static void MergeTalents(
        List<ClassBlocksStore.TalentEntry> local,
        IEnumerable<ModuleTalentSnapshot> incoming,
        MergeCounters counters)
    {
        foreach (var entry in incoming)
        {
            var existing = local.FirstOrDefault(item => item.SpellId == entry.SpellId);
            if (existing is not null)
            {
                if (!string.Equals(existing.Name.Trim(), entry.Name.Trim(), StringComparison.Ordinal))
                    counters.Conflicts.Add($"天赋 {entry.SpellId} 名称不同，已保留本地“{existing.Name}”。");
                continue;
            }

            var sameName = local.FirstOrDefault(item =>
                string.Equals(item.Name.Trim(), entry.Name.Trim(), StringComparison.Ordinal));
            if (sameName is not null)
            {
                counters.Conflicts.Add($"天赋名称“{entry.Name}”已被本地法术 ID {sameName.SpellId} 使用，已跳过法术 ID {entry.SpellId}。");
                continue;
            }

            local.Add(new ClassBlocksStore.TalentEntry { SpellId = entry.SpellId, Name = entry.Name.Trim() });
            counters.ConfigAdded++;
        }
    }

    private static void MergeOverrides(
        List<ClassBlocksStore.OverrideEntry> local,
        IEnumerable<ModuleOverrideSnapshot> incoming,
        MergeCounters counters)
    {
        foreach (var entry in incoming.OrderBy(entry => entry.OriginalId))
        {
            var existing = local.FirstOrDefault(item => item.OriginalId == entry.OriginalId);
            if (existing is null)
            {
                var sameName = local.FirstOrDefault(item =>
                    string.Equals(item.Name.Trim(), entry.Name.Trim(), StringComparison.Ordinal));
                if (sameName is not null)
                {
                    counters.Conflicts.Add($"替换技名称“{entry.Name}”已被本地原始 ID {sameName.OriginalId} 使用，已跳过原始 ID {entry.OriginalId}。");
                    continue;
                }
                local.Add(new ClassBlocksStore.OverrideEntry
                {
                    Name = entry.Name,
                    OriginalId = entry.OriginalId,
                    TargetIds = (long?[])entry.TargetIds.Clone()
                });
                counters.ConfigAdded++;
                continue;
            }
            if (!string.Equals(existing.Name, entry.Name, StringComparison.Ordinal))
                counters.Conflicts.Add($"替换技 {entry.OriginalId} 名称不同，已保留本地“{existing.Name}”。");
            for (var slot = 0; slot < OverrideSpellLayout.TargetCount; slot++)
            {
                if (entry.TargetIds[slot] is not { } target) continue;
                if (existing.TargetIds[slot] == target) continue;
                // 同一目标出现在其它槽位时不能补齐，否则会改变模块的返回值含义。
                if (existing.TargetIds[slot] is not null || existing.TargetIds.Contains(target))
                {
                    counters.Conflicts.Add($"替换技 {entry.OriginalId} 目标ID({slot + 1}) 冲突，已保留本地槽位。");
                    continue;
                }
                existing.TargetIds[slot] = target;
                counters.ConfigUpdated++;
            }
        }
        OverrideSpellLayout.Validate(local);
    }

    private static void MergeSpells(
        List<ClassBlocksStore.SpellEntry> local,
        IEnumerable<ModuleSpellSnapshot> incoming,
        MergeCounters counters)
    {
        CompactLocalSpells(local, counters);

        foreach (var entry in incoming)
        {
            var name = DisplayName(entry.Name, entry.SpellId);
            var existing = local.FirstOrDefault(item => SpellIdentityMatches(item, entry));
            if (existing is not null)
            {
                MergeSpellMetadata(existing, entry, name, counters);
                continue;
            }

            local.Add(new ClassBlocksStore.SpellEntry
            {
                Name = entry.Name,
                HighPrecision = entry.HighPrecision,
                SpellId = entry.SpellId,
                Charge = entry.Charge,
                ShowDuration = entry.ShowDuration,
                CastCount = entry.CastCount,
                ForcedKnown = entry.ForcedKnown,
                InSpellBook = entry.InSpellBook,
                UseSpellName = entry.UseSpellName
            });
            counters.ConfigAdded++;
        }
    }

    private static void CompactLocalSpells(
        List<ClassBlocksStore.SpellEntry> local,
        MergeCounters counters)
    {
        for (var index = 0; index < local.Count; index++)
        {
            var current = local[index];
            var existing = local.Take(index).FirstOrDefault(item => SpellIdentityMatches(item, current));
            if (existing is null)
            {
                continue;
            }

            MergeSpellMetadata(existing, current, DisplayName(current.Name, current.SpellId), counters);
            local.RemoveAt(index--);
            counters.ConfigUpdated++;
        }
    }

    private static void MergeItems(
        List<ClassBlocksStore.ItemEntry> local,
        IEnumerable<ModuleItemSnapshot> incoming,
        IReadOnlySet<string> reservedNames,
        MergeCounters counters)
    {
        CompactLocalItems(local, counters);

        foreach (var item in incoming.OrderBy(entry => entry.ItemId))
        {
            if (!IsValidItemId(item.ItemId))
            {
                continue;
            }

            var byId = local.FirstOrDefault(existing => existing.ItemId == item.ItemId);
            if (byId is not null)
            {
                MergeItemMetadata(byId, item, counters);
                continue;
            }

            var byName = local.FirstOrDefault(existing =>
                string.Equals(existing.Name, item.Name, StringComparison.Ordinal));
            if (byName is not null)
            {
                counters.Conflicts.Add(
                    $"物品名称“{item.Name}”的 itemId 不同：本地 {byName.ItemId}、模块 {item.ItemId}，已保留本地。");
                continue;
            }

            if (reservedNames.Contains(item.Name))
            {
                counters.Conflicts.Add($"物品名称“{item.Name}”与本地状态、特殊、能量或配置开关字段重名，已跳过。");
                continue;
            }

            local.Add(new ClassBlocksStore.ItemEntry
            {
                ItemId = item.ItemId,
                Name = item.Name,
                HighPrecision = item.HighPrecision,
                IsEquipped = item.IsEquipped
            });
            counters.ConfigAdded++;
        }

        local.Sort((left, right) => (left.ItemId ?? long.MaxValue).CompareTo(right.ItemId ?? long.MaxValue));
    }

    private static void CompactLocalItems(
        List<ClassBlocksStore.ItemEntry> local,
        MergeCounters counters)
    {
        for (var index = 0; index < local.Count; index++)
        {
            var current = local[index];
            if (current.ItemId is not > 0)
            {
                continue;
            }

            var existing = local.Take(index).FirstOrDefault(item => item.ItemId == current.ItemId);
            if (existing is null)
            {
                continue;
            }

            MergeItemMetadata(existing, current, counters);
            local.RemoveAt(index--);
            counters.ConfigUpdated++;
        }
    }

    private static void MergeItemMetadata(
        ClassBlocksStore.ItemEntry target,
        ModuleItemSnapshot incoming,
        MergeCounters counters)
        => MergeItemMetadataCore(target, incoming.Name, incoming.IsEquipped, incoming.HighPrecision, counters);

    private static void MergeItemMetadata(
        ClassBlocksStore.ItemEntry target,
        ClassBlocksStore.ItemEntry incoming,
        MergeCounters counters)
        => MergeItemMetadataCore(target, incoming.Name, incoming.IsEquipped, incoming.HighPrecision, counters);

    private static void MergeItemMetadataCore(
        ClassBlocksStore.ItemEntry target,
        string? incomingName,
        bool incomingIsEquipped,
        bool incomingHighPrecision,
        MergeCounters counters)
    {
        var changed = false;
        ReportPrecisionConflict(target.HighPrecision, incomingHighPrecision, $"物品 {target.ItemId}", counters);
        if (!target.IsEquipped && incomingIsEquipped)
        {
            target.IsEquipped = true;
            changed = true;
        }

        if (string.IsNullOrWhiteSpace(target.Name) && !string.IsNullOrWhiteSpace(incomingName))
        {
            target.Name = incomingName.Trim();
            changed = true;
        }
        else if (!string.IsNullOrWhiteSpace(target.Name)
                 && !string.IsNullOrWhiteSpace(incomingName)
                 && !string.Equals(target.Name, incomingName.Trim(), StringComparison.Ordinal))
        {
            counters.Conflicts.Add(
                $"物品 itemId {target.ItemId} 的名称不同：本地“{target.Name}”、模块“{incomingName.Trim()}”，已保留本地。");
        }

        if (changed)
        {
            counters.ConfigUpdated++;
        }
    }

    private static void MergeSpellMetadata(
        ClassBlocksStore.SpellEntry target,
        ModuleSpellSnapshot incoming,
        string name,
        MergeCounters counters)
        => MergeSpellMetadataCore(
            target,
            incoming.Name,
            incoming.Charge,
            incoming.ShowDuration,
            incoming.CastCount,
            incoming.ForcedKnown,
            incoming.InSpellBook,
            incoming.UseSpellName,
            incoming.HighPrecision,
            name,
            counters);

    private static void MergeSpellMetadata(
        ClassBlocksStore.SpellEntry target,
        ClassBlocksStore.SpellEntry incoming,
        string name,
        MergeCounters counters)
        => MergeSpellMetadataCore(
            target,
            incoming.Name,
            incoming.Charge,
            incoming.ShowDuration,
            incoming.CastCount,
            incoming.ForcedKnown,
            incoming.InSpellBook,
            incoming.UseSpellName,
            incoming.HighPrecision,
            name,
            counters);

    private static void MergeSpellMetadataCore(
        ClassBlocksStore.SpellEntry target,
        string? incomingName,
        bool incomingCharge,
        bool incomingShowDuration,
        int? incomingCastCount,
        bool incomingForcedKnown,
        bool incomingInSpellBook,
        bool incomingUseSpellName,
        bool incomingHighPrecision,
        string name,
        MergeCounters counters)
    {
        var changed = false;
        ReportPrecisionConflict(target.HighPrecision, incomingHighPrecision, $"技能 {name}", counters);
        if (!target.Charge && incomingCharge)
        {
            target.Charge = true;
            changed = true;
        }
        if (!target.ShowDuration && incomingShowDuration)
        {
            target.ShowDuration = true;
            changed = true;
        }
        if (!target.ForcedKnown && incomingForcedKnown)
        {
            target.ForcedKnown = true;
            changed = true;
        }
        if (!target.InSpellBook && incomingInSpellBook)
        {
            target.InSpellBook = true;
            changed = true;
        }

        if (!target.UseSpellName && incomingUseSpellName)
        {
            target.UseSpellName = true;
            changed = true;
        }

        MergeNullable(
            target.CastCount,
            incomingCastCount,
            value => target.CastCount = value,
            "施法次数");

        if (string.IsNullOrWhiteSpace(target.Name) && !string.IsNullOrWhiteSpace(incomingName))
        {
            target.Name = incomingName.Trim();
            changed = true;
        }

        if (changed)
        {
            counters.ConfigUpdated++;
        }

        void MergeNullable(int? localValue, int? incomingValue, Action<int> assign, string field)
        {
            if (localValue is null && incomingValue is { } supplied)
            {
                assign(supplied);
                changed = true;
            }
            else if (localValue is not null && incomingValue is not null && localValue != incomingValue)
            {
                counters.Conflicts.Add(
                    $"法术“{name}”的{field}存在差异：本地 {localValue}、模块 {incomingValue}，已保留本地。");
            }
        }
    }

    private static void MergeSpellsList(
        List<ClassBlocksStore.SpellsListEntry> local,
        IEnumerable<ModuleSpellListEntrySnapshot> incoming,
        MergeCounters counters)
    {
        CompactLocalSpellsList(local, counters);
        var usedIndices = local
            .Where(item => item.Index is >= 1 and <= MaxSpellsListIndex)
            .Select(item => item.Index)
            .ToHashSet();

        // 新快照的来源索引描述技能组，不能直接当成本地索引使用。
        var incomingGroups = incoming.GroupBy(entry => entry.Index > 0
            ? "index:" + entry.Index : "spell:" + entry.SpellId);
        foreach (var group in incomingGroups)
        {
            var entries = group.ToArray();
            var anchors = entries.Select(entry => local.FirstOrDefault(item => item.SpellId == entry.SpellId))
                .Where(item => item is not null).Cast<ClassBlocksStore.SpellsListEntry>()
                .OrderBy(item => item.Rank ?? int.MaxValue).ThenBy(item => item.SpellId).ToArray();
            var index = anchors.FirstOrDefault()?.Index ?? 0;
            if (index == 0)
            {
                var names = entries.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).ToArray();
                var namedIndices = entries[0].Index == 0 && names.Length == 1
                    ? local.Where(item => string.Equals(item.Name, names[0], StringComparison.Ordinal))
                        .Select(item => item.Index).Distinct().ToArray() : [];
                index = namedIndices.Length == 1 ? namedIndices[0]
                    : Enumerable.Range(1, MaxSpellsListIndex).FirstOrDefault(candidate => !usedIndices.Contains(candidate));
            }
            if (index == 0)
            {
                throw new InvalidOperationException(
                    $"技能列表索引 1–{MaxSpellsListIndex} 已全部使用，无法导入 spellId {entries[0].SpellId}。");
            }
            foreach (var entry in entries)
            {
                var byId = local.FirstOrDefault(item => item.SpellId == entry.SpellId);
                if (byId is not null)
                {
                    // 保留本地索引、名称与等级，只补齐缺失的等级。
                    if (byId.Rank is null && entry.Rank is >= 1 and <= 255)
                    {
                        byId.Rank = entry.Rank;
                        counters.ConfigUpdated++;
                    }
                    continue;
                }
                local.Add(new ClassBlocksStore.SpellsListEntry
                {
                    SpellId = entry.SpellId,
                    Index = index,
                    Name = anchors.FirstOrDefault()?.Name ?? entry.Name,
                    Rank = entry.Rank,
                    OriginalSpellId = 0
                });
                counters.ConfigAdded++;
            }
            usedIndices.Add(index);
        }
    }

    private static void CompactLocalSpellsList(
        List<ClassBlocksStore.SpellsListEntry> local,
        MergeCounters counters)
    {
        var seen = new HashSet<long>();
        for (var index = 0; index < local.Count; index++)
        {
            if (seen.Add(local[index].SpellId))
            {
                continue;
            }

            local.RemoveAt(index--);
            counters.ConfigUpdated++;
        }
    }

    private static void MergeItemsList(
        List<ClassBlocksStore.ItemsListEntry> local,
        IEnumerable<ModuleItemListEntrySnapshot>? incoming,
        MergeCounters counters)
    {
        CompactLocalItemsList(local, counters);
        var usedIndices = local
            .Where(item => item.Index is >= 1 and <= MaxSpellsListIndex)
            .Select(item => item.Index)
            .ToHashSet();

        foreach (var entry in incoming ?? [])
        {
            if (!IsValidItemId(entry.ItemId))
            {
                continue;
            }

            var byId = local.FirstOrDefault(item => item.ItemId == entry.ItemId);
            if (byId is not null)
            {
                // itemId 是跨模块稳定标识；索引是当前职业文件的本地编码。
                // 同一 itemId 已存在时保留本地索引/名称，不因来源索引不同产生冲突。
                continue;
            }

            var targetIndex = entry.Index is >= 1 and <= MaxSpellsListIndex && !usedIndices.Contains(entry.Index)
                ? entry.Index
                : Enumerable.Range(1, MaxSpellsListIndex).FirstOrDefault(candidate => !usedIndices.Contains(candidate));
            if (targetIndex == 0)
            {
                throw new InvalidOperationException(
                    $"物品列表索引 1–{MaxSpellsListIndex} 已全部使用，无法导入 itemId {entry.ItemId}。");
            }

            local.Add(new ClassBlocksStore.ItemsListEntry
            {
                ItemId = entry.ItemId,
                Index = targetIndex,
                Name = entry.Name,
                OriginalItemId = 0
            });
            usedIndices.Add(targetIndex);
            counters.ConfigAdded++;
        }
    }

    private static void CompactLocalItemsList(
        List<ClassBlocksStore.ItemsListEntry> local,
        MergeCounters counters)
    {
        var seen = new HashSet<long>();
        for (var index = 0; index < local.Count; index++)
        {
            if (seen.Add(local[index].ItemId))
            {
                continue;
            }

            local.RemoveAt(index--);
            counters.ConfigUpdated++;
        }
    }

    private static void MergeMacros(
        ClassMacrosStore.ClassMacros local,
        ModuleMacrosSnapshot incoming,
        MergeCounters counters)
    {
        var commonNames = new HashSet<string>(local.DynamicSpells.Select(NormalizeMacroText), StringComparer.Ordinal);
        foreach (var value in incoming.DynamicCommon ?? [])
        {
            var normalized = NormalizeMacroText(value);
            if (normalized.Length > 0 && commonNames.Add(normalized))
            {
                local.DynamicSpells.Add(value.Trim());
                counters.MacrosAdded++;
            }
        }

        MergeMacroEntries(local.StaticSpells, incoming.StaticSpells, isSpecial: false, counters);
        MergeMacroEntries(local.SpecialSpells, incoming.SpecialSpells, isSpecial: true, counters);
    }

    private static void MergeMacroEntries(
        List<ClassMacrosStore.ArrayEntry> local,
        IEnumerable<ModuleMacroEntrySnapshot> incoming,
        bool isSpecial,
        MergeCounters counters)
    {
        foreach (var entry in CompactMacroSnapshots(incoming, isSpecial))
        {
            var overlapIndex = IndexOfOverlappingArrayEntry(local, entry, isSpecial);
            if (overlapIndex >= 0)
            {
                var existing = local[overlapIndex];
                if (string.IsNullOrWhiteSpace(existing.Comment) && !string.IsNullOrWhiteSpace(entry.Comment))
                {
                    existing.Comment = entry.Comment;
                    counters.MacrosAdded++;
                    continue;
                }

                if (!string.Equals(NormalizeMacroText(existing.Text), NormalizeMacroText(entry.Text), StringComparison.Ordinal)
                    || CommentsConflict(existing.Comment, entry.Comment))
                {
                    var identity = GetMacroIdentity(entry.Text, entry.Comment, isSpecial);
                    counters.Conflicts.Add($"宏“{identity.Spell}”与本地内容不同，已保留本地。");
                }

                continue;
            }

            local.Add(new ClassMacrosStore.ArrayEntry { Text = entry.Text, Comment = entry.Comment });
            counters.MacrosAdded++;
        }
    }

    private static List<ModuleMacroEntrySnapshot> CompactMacroSnapshots(
        IEnumerable<ModuleMacroEntrySnapshot>? entries,
        bool isSpecial)
    {
        var result = new List<ModuleMacroEntrySnapshot>();
        foreach (var entry in entries ?? [])
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Text))
            {
                continue;
            }

            var index = IndexOfOverlappingMacroSnapshot(result, entry, isSpecial);
            if (index >= 0)
            {
                UpgradeMacroComment(result[index], entry);
                continue;
            }

            result.Add(entry.Clone());
        }

        return result;
    }

    private static void UpgradeMacroComment(ModuleMacroEntrySnapshot target, ModuleMacroEntrySnapshot source)
    {
        if (string.IsNullOrWhiteSpace(target.Comment) && !string.IsNullOrWhiteSpace(source.Comment))
        {
            target.Comment = source.Comment;
        }
    }

    private static int IndexOfOverlappingMacroSnapshot(
        IReadOnlyList<ModuleMacroEntrySnapshot> entries,
        ModuleMacroEntrySnapshot candidate,
        bool isSpecial)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (MacrosOverlap(entries[i].Text, entries[i].Comment, candidate.Text, candidate.Comment, isSpecial))
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOfOverlappingArrayEntry(
        IReadOnlyList<ClassMacrosStore.ArrayEntry> entries,
        ModuleMacroEntrySnapshot candidate,
        bool isSpecial)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (MacrosOverlap(entries[i].Text, entries[i].Comment, candidate.Text, candidate.Comment, isSpecial))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool MacrosOverlap(
        string leftText,
        string? leftComment,
        string rightText,
        string? rightComment,
        bool isSpecial)
    {
        var leftNormalized = NormalizeMacroText(leftText);
        var rightNormalized = NormalizeMacroText(rightText);
        if (leftNormalized.Length > 0 && leftNormalized == rightNormalized)
        {
            return true;
        }

        if (!isSpecial)
        {
            return false;
        }

        var leftName = leftComment?.Trim() ?? string.Empty;
        var rightName = rightComment?.Trim() ?? string.Empty;
        return leftName.Length > 0 && string.Equals(leftName, rightName, StringComparison.Ordinal);
    }

    private static bool CommentsConflict(string? left, string? right)
    {
        var leftName = left?.Trim() ?? string.Empty;
        var rightName = right?.Trim() ?? string.Empty;
        return leftName.Length > 0
               && rightName.Length > 0
               && !string.Equals(leftName, rightName, StringComparison.Ordinal);
    }

    private static void ReportPrecisionConflict(bool local, bool incoming, string label, MergeCounters counters)
    {
        if (local != incoming)
            counters.Conflicts.Add($"{label}的高精度设置存在差异：本地 {local}、模块 {incoming}，已保留本地。");
    }

    private sealed class MergeCounters
    {
        public int ConfigAdded { get; set; }
        public int ConfigUpdated { get; set; }
        public int MacrosAdded { get; set; }
        public List<string> Conflicts { get; } = new();

        public bool HasConfigChanges => ConfigAdded > 0 || ConfigUpdated > 0;
    }
}
