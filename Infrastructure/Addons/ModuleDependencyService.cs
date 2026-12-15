using System.Text;
namespace Core;

internal sealed class ModuleDependencyService
{
    private const int MaxSpellsListIndex = 255;

    private static readonly string[] StateCategories =
    [
        ClassStateCatalog.CategoryState,
        ClassStateCatalog.CategorySpecial,
        ClassStateCatalog.CategoryResource,
        ClassStateCatalog.CategoryRegion,
        ClassStateCatalog.CategoryConfig,
        ClassStateCatalog.CategoryTarget,
        ClassStateCatalog.CategoryFocus,
        ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet,
        ClassStateCatalog.CategoryBoss1,
        ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3,
        ClassStateCatalog.CategoryBoss4,
        ClassStateCatalog.CategoryBoss5
    ];

    // “锚点”是配置协议使用但不在可编辑字段目录中展示的固定字段。
    private static readonly HashSet<string> HiddenFixedStateFields = new(StringComparer.Ordinal)
    {
        "锚点"
    };

    private readonly string _classDirectory;
    private readonly string _classMacrosPath;
    private readonly bool _classOnly;
    private readonly object _gate = new();

    public ModuleDependencyService(string addonRoot)
    {
        _classOnly = string.Equals(Path.GetFileName(addonRoot), "Shingen", StringComparison.OrdinalIgnoreCase);
        _classDirectory = Path.Combine(addonRoot, "class");
        _classMacrosPath = Path.Combine(addonRoot, "core", "classmacros.lua");
    }

    public string? Capture(ModuleDefinition module)
    {
        lock (_gate)
        {
            return CaptureCore(module);
        }
    }

    private string? CaptureCore(ModuleDefinition module)
    {
        var classId = module.Match.ClassId;
        var specId = _classOnly ? 1 : module.Match.SpecId;
        if (classId is null || specId is null)
        {
            module.Dependencies = null;
            return _classOnly
                ? "模块未指定职业，已保存模块逻辑，但未携带配置和宏。"
                : "模块未同时指定职业和专精，已保存模块逻辑，但未携带配置和宏。";
        }

        var classPath = ResolveClassPath(classId.Value);
        var configDocument = ClassBlocksStore.Load(classPath);
        if (!configDocument.IsModernFormat)
        {
            throw new InvalidOperationException($"{Path.GetFileName(classPath)} 仍是旧版配置格式，无法随模块保存。");
        }

        if (!configDocument.Specs.TryGetValue(specId.Value, out var spec))
        {
            throw new InvalidOperationException($"职业 {classId} 中不存在专精 {specId} 的配置。");
        }

        FuyutsuiConfigConverter.EnsurePixelCapacity(spec, $"{Path.GetFileName(configDocument.FilePath)}[{specId}]",
            NameplateStateLayout.SupportsImprovedGarrote(_classDirectory, classId, specId),
            EncounterTimelineStateLayout.IsSupported(_classDirectory));

        var macrosDocument = ClassMacrosStore.Load(_classMacrosPath);
        var classKey = ClassMacrosStore.ToClassFileKey(classId.Value);
        if (!macrosDocument.Classes.TryGetValue(classKey, out var macros))
        {
            throw new InvalidOperationException($"classmacros.lua 中不存在职业 {classKey} 的宏配置。");
        }

        EnsureMacroCapacity(classId.Value, macros);
        module.Dependencies = new ModuleDependencySnapshot
        {
            ClassId = classId.Value,
            SpecId = specId.Value,
            Config = new ModuleConfigSnapshot
            {
                Spec = CaptureSpec(spec),
                SpellsList = configDocument.SpellsList.Select(entry => new ModuleSpellListEntrySnapshot
                {
                    SpellId = entry.SpellId,
                    Index = entry.Index,
                    Rank = entry.Rank,
                    Name = entry.Name
                }).ToList(),
                ItemsList = configDocument.ItemsList.Select(entry => new ModuleItemListEntrySnapshot
                {
                    ItemId = entry.ItemId,
                    Index = entry.Index,
                    Name = entry.Name
                }).ToList()
            },
            Macros = new ModuleMacrosSnapshot
            {
                DynamicCommon = new List<string>(macros.DynamicSpells),
                StaticSpells = CompactMacroSnapshots(macros.StaticSpells.Select(CaptureMacro), isSpecial: false),
                SpecialSpells = CompactMacroSnapshots(macros.SpecialSpells.Select(CaptureMacro), isSpecial: true)
            }
        };
        return null;
    }

    public ModuleDependencyImportResult Import(IReadOnlyList<ModuleDefinition> modules)
    {
        lock (_gate)
        {
            return ImportCore(modules);
        }
    }

    private ModuleDependencyImportResult ImportCore(IReadOnlyList<ModuleDefinition> modules)
    {
        var result = new ModuleDependencyImportResult();
        foreach (var module in modules
                     .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                     .ThenBy(item => item.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            if (module.Dependencies is null)
            {
                continue;
            }

            try
            {
                ValidateSnapshot(module, module.Dependencies);
                var removedFields = RemoveUnknownStateFields(module.Dependencies.Config.Spec);
                if (removedFields.Count > 0)
                {
                    result.SanitizedModules.Add(module.Clone());
                    result.RemovedStateFields.AddRange(removedFields.Select(field =>
                        new RemovedModuleStateField(module.Name, field.Category, field.Name)));
                }

                ImportOne(module, result);
            }
            catch (Exception ex)
            {
                result.Rejected.Add(new RejectedModuleDependency(module.Id, module.Name, ex.Message,
                    ex is FuyutsuiConfigConverter.PixelCapacityExceededException));
            }
        }

        return result;
    }

    private void ImportOne(ModuleDefinition module, ModuleDependencyImportResult result)
    {
        var snapshot = module.Dependencies!;

        var classPath = ResolveClassPath(snapshot.ClassId);
        var configDocument = ClassBlocksStore.Load(classPath);
        if (!configDocument.IsModernFormat)
        {
            throw new InvalidOperationException($"{Path.GetFileName(classPath)} 仍是旧版配置格式。");
        }

        if (!configDocument.Specs.TryGetValue(snapshot.SpecId, out var localSpec))
        {
            localSpec = new ClassBlocksStore.SpecBlocks();
            configDocument.Specs[snapshot.SpecId] = localSpec;
        }

        var macrosDocument = ClassMacrosStore.Load(_classMacrosPath);
        var classKey = ClassMacrosStore.ToClassFileKey(snapshot.ClassId);
        if (!macrosDocument.Classes.TryGetValue(classKey, out var localMacros))
        {
            throw new InvalidOperationException($"classmacros.lua 中不存在职业 {classKey} 的宏配置。");
        }

        var counters = new MergeCounters();
        MergeSpec(localSpec, snapshot.Config.Spec, counters);
        MergeSpellsList(configDocument.SpellsList, snapshot.Config.SpellsList, counters);
        MergeItemsList(configDocument.ItemsList, snapshot.Config.ItemsList, counters);
        MergeMacros(localMacros, snapshot.Macros, counters);
        EnsureMacroCapacity(snapshot.ClassId, localMacros);

        if (counters.HasConfigChanges)
        {
            FuyutsuiConfigConverter.EnsurePixelCapacity(localSpec,
                $"{Path.GetFileName(classPath)}[{snapshot.SpecId}]",
                NameplateStateLayout.SupportsImprovedGarrote(_classDirectory, snapshot.ClassId, snapshot.SpecId),
                EncounterTimelineStateLayout.IsSupported(_classDirectory));
        }

        if (!counters.HasConfigChanges && counters.MacrosAdded == 0)
        {
            result.Conflicts.AddRange(counters.Conflicts.Select(message => $"{module.Name}: {message}"));
            if (counters.Conflicts.Count > 0)
            {
                result.ConflictedModuleIds.Add(module.Id);
            }
            return;
        }

        CommitDocuments(configDocument, macrosDocument, counters.HasConfigChanges, counters.MacrosAdded > 0);
        result.ConfigAdded += counters.ConfigAdded;
        result.ConfigUpdated += counters.ConfigUpdated;
        result.MacrosAdded += counters.MacrosAdded;
        result.ChangedModules.Add(module.Name);
        result.Conflicts.AddRange(counters.Conflicts.Select(message => $"{module.Name}: {message}"));
        if (counters.Conflicts.Count > 0)
        {
            result.ConflictedModuleIds.Add(module.Id);
        }
    }

    private void ValidateSnapshot(ModuleDefinition module, ModuleDependencySnapshot snapshot)
    {
        if (snapshot.SchemaVersion is < 1 or > ModuleDependencySnapshot.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"不支持依赖快照版本 {snapshot.SchemaVersion}。");
        }

        OverrideSpellLayout.Validate((snapshot.Config.Spec.Overrides ?? []).Select(entry =>
            new ClassBlocksStore.OverrideEntry
            {
                Name = entry.Name,
                OriginalId = entry.OriginalId,
                TargetIds = entry.TargetIds ?? []
            }));

        CurrentSpellLayout.Validate(snapshot.Config.Spec.Current ?? []);
        var talentIds = new HashSet<long>();
        var talentNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var talent in snapshot.Config.Spec.Talents ?? [])
        {
            if (talent is null || talent.SpellId <= 0 || string.IsNullOrWhiteSpace(talent.Name)
                || !talentIds.Add(talent.SpellId) || !talentNames.Add(talent.Name.Trim()))
                throw new InvalidDataException("依赖快照中的天赋名称及法术 ID 必须有效且不能重复。");
        }

        if (module.Match.ClassId != snapshot.ClassId
            || (_classOnly ? 1 : module.Match.SpecId) != snapshot.SpecId)
        {
            throw new InvalidDataException(_classOnly
                ? "依赖快照的职业与模块匹配条件不一致。"
                : "依赖快照的职业/专精与模块匹配条件不一致。");
        }

        var unknownCategory = snapshot.Config.Spec.CategorizedStates.Keys
            .FirstOrDefault(key => !StateCategories.Contains(key, StringComparer.Ordinal));
        if (unknownCategory is not null)
        {
            throw new InvalidDataException($"依赖快照包含未知状态分类“{unknownCategory}”。");
        }

        var auraGroups = new[]
        {
            snapshot.Config.Spec.PlayerAuras,
            snapshot.Config.Spec.TargetHarmfulAuras,
            snapshot.Config.Spec.TargetHelpfulAuras,
            snapshot.Config.Spec.FocusHarmfulAuras,
            snapshot.Config.Spec.FocusHelpfulAuras,
            snapshot.Config.Spec.Boss1HarmfulAuras,
            snapshot.Config.Spec.Boss2HarmfulAuras,
            snapshot.Config.Spec.Boss3HarmfulAuras,
            snapshot.Config.Spec.Boss4HarmfulAuras,
            snapshot.Config.Spec.Boss5HarmfulAuras,
            snapshot.Config.Spec.Nameplates?.Auras ?? []
        };
        if (auraGroups.SelectMany(entries => entries ?? [])
            .Any(aura => !GetAuraSpellIds(aura.SpellId, aura.SpellIds).Any()))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的光环。");
        }

        if (snapshot.Config.Spec.PlayerDebuffs?.Keys.Any(rank => rank is < 1 or > PlayerDebuffLayout.SlotCount) == true)
        {
            throw new InvalidDataException("依赖快照的玩家减益槽号必须为 1–3。");
        }

        if (snapshot.Config.Spec.EquippedItems?.Keys.Any(slot => !EquippedItemLayout.IsValidSlot(slot)) == true)
        {
            throw new InvalidDataException($"依赖快照的装备槽号必须为 1–{EquippedItemLayout.SlotCount}。");
        }

        if ((snapshot.Config.Spec.Group?.Auras ?? [])
            .Any(aura => !GetAuraSpellIds(aura.SpellId, aura.SpellIds).Any()))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的队伍光环。");
        }

        if (snapshot.Config.Spec.Group?.Debuffs?.Keys.Any(rank => rank is < 1 or > GroupStateLayout.DebuffSlotCount) == true)
        {
            throw new InvalidDataException("依赖快照的队伍减益槽号必须为 1–3。");
        }

        if ((snapshot.Config.Spec.Spells ?? []).Any(spell => !IsValidSpellId(spell.SpellId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的法术。");
        }

        var items = snapshot.Config.Spec.Items ?? [];
        var itemReservedNames = new HashSet<string>(StringComparer.Ordinal);
        if (snapshot.Config.Spec.NestedStates)
        {
            foreach (var category in new[]
                     {
                         ClassStateCatalog.CategoryState,
                         ClassStateCatalog.CategorySpecial,
                         ClassStateCatalog.CategoryResource,
                         ClassStateCatalog.CategoryRegion,
                         ClassStateCatalog.CategoryConfig
                     })
            {
                itemReservedNames.UnionWith(
                    snapshot.Config.Spec.CategorizedStates.GetValueOrDefault(category) ?? []);
            }
        }
        else
        {
            itemReservedNames.UnionWith(snapshot.Config.Spec.FlatStates ?? []);
        }
        if (items.Any(item => item.ItemId <= 0 || string.IsNullOrWhiteSpace(item.Name))
            || items.Select(item => item.ItemId).Distinct().Count() != items.Count
            || items.Select(item => item.Name).Distinct(StringComparer.Ordinal).Count() != items.Count
            || items.Any(item => itemReservedNames.Contains(item.Name)))
        {
            throw new InvalidDataException("依赖快照包含无效或重复的物品 itemId/name。");
        }

        if ((snapshot.Config.SpellsList ?? []).Any(spell => !IsValidSpellId(spell.SpellId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 spellId 的技能列表条目。");
        }
        if ((snapshot.Config.SpellsList ?? []).Any(spell => spell.Index < 0
                || spell.Rank is { } rank && rank is < 1 or > 255))
        {
            throw new InvalidDataException("依赖快照中的技能等级必须为 1–255，技能组索引不能为负数。");
        }

        if ((snapshot.Config.ItemsList ?? []).Any(item => !IsValidItemId(item.ItemId)))
        {
            throw new InvalidDataException("依赖快照包含缺少有效 itemId 的物品列表条目。");
        }
    }

    private static List<RemovedStateField> RemoveUnknownStateFields(ModuleSpecSnapshot spec)
    {
        var removed = new List<RemovedStateField>();
        if (spec.NestedStates)
        {
            foreach (var (category, fields) in spec.CategorizedStates)
            {
                if (fields is null)
                {
                    continue;
                }

                for (var index = fields.Count - 1; index >= 0; index--)
                {
                    var field = fields[index]?.Trim() ?? string.Empty;
                    if (IsRecognizedStateField(category, field))
                    {
                        continue;
                    }

                    fields.RemoveAt(index);
                    if (field.Length > 0)
                    {
                        removed.Add(new RemovedStateField(category, field));
                    }
                }
            }
        }
        else
        {
            for (var index = spec.FlatStates.Count - 1; index >= 0; index--)
            {
                var field = spec.FlatStates[index]?.Trim() ?? string.Empty;
                if (HiddenFixedStateFields.Contains(field) || ClassStateCatalog.FindCategory(field) is not null)
                {
                    continue;
                }

                spec.FlatStates.RemoveAt(index);
                if (field.Length > 0)
                {
                    removed.Add(new RemovedStateField(ClassStateCatalog.CategoryState, field));
                }
            }
        }

        removed.Reverse();
        return removed;
    }

    private static bool IsRecognizedStateField(string category, string field)
        => field.Length > 0
           && (ClassStateCatalog.IsKnown(category, field)
               || string.Equals(category, ClassStateCatalog.CategoryState, StringComparison.Ordinal)
               && HiddenFixedStateFields.Contains(field));

    private string ResolveClassPath(int classId)
    {
        var path = Path.Combine(_classDirectory, ClassNames.GetConfigFileName(classId) + ".lua");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"找不到职业配置文件: {path}", path);
        }

        if (!File.Exists(_classMacrosPath))
        {
            throw new FileNotFoundException($"找不到职业宏文件: {_classMacrosPath}", _classMacrosPath);
        }

        return path;
    }

    private static ModuleSpecSnapshot CaptureSpec(ClassBlocksStore.SpecBlocks spec) => new()
    {
        Timeline = spec.Timeline,
        NestedStates = spec.NestedStates,
        FlatStates = new List<string>(spec.FlatStates),
        CategorizedStates = spec.CategorizedStates.ToDictionary(
            pair => pair.Key,
            pair => new List<string>(pair.Value),
            StringComparer.Ordinal),
        Items = spec.Items
            .Where(item => item.ItemId is > 0 && !string.IsNullOrWhiteSpace(item.Name))
            .Select(item => new ModuleItemSnapshot
            {
                ItemId = item.ItemId!.Value,
                Name = item.Name,
                HighPrecision = item.HighPrecision,
                IsEquipped = item.IsEquipped
            })
            .ToList(),
        EquippedItems = new(spec.EquippedItems),
        Traits = spec.Traits,
        PlayerAuras = spec.PlayerAuras.Select(CaptureAura).ToList(),
        PlayerDebuffs = new(spec.PlayerDebuffs),
        TargetHarmfulAuras = spec.TargetHarmfulAuras.Select(CaptureAura).ToList(),
        TargetHelpfulAuras = spec.TargetHelpfulAuras.Select(CaptureAura).ToList(),
        FocusHarmfulAuras = spec.FocusHarmfulAuras.Select(CaptureAura).ToList(),
        FocusHelpfulAuras = spec.FocusHelpfulAuras.Select(CaptureAura).ToList(),
        Boss1HarmfulAuras = spec.Boss1HarmfulAuras.Select(CaptureAura).ToList(),
        Boss2HarmfulAuras = spec.Boss2HarmfulAuras.Select(CaptureAura).ToList(),
        Boss3HarmfulAuras = spec.Boss3HarmfulAuras.Select(CaptureAura).ToList(),
        Boss4HarmfulAuras = spec.Boss4HarmfulAuras.Select(CaptureAura).ToList(),
        Boss5HarmfulAuras = spec.Boss5HarmfulAuras.Select(CaptureAura).ToList(),
        Spells = spec.Spells.Select(entry => new ModuleSpellSnapshot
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
        }).ToList(),
        Talents = spec.Talents.Select(entry => new ModuleTalentSnapshot
        {
            Name = entry.Name,
            SpellId = entry.SpellId
        }).ToList(),
        Overrides = spec.Overrides.Select(entry => new ModuleOverrideSnapshot
        {
            Name = entry.Name,
            OriginalId = entry.OriginalId,
            TargetIds = (long?[])entry.TargetIds.Clone()
        }).ToList(),
        Current = new List<string>(spec.Current),
        Group = spec.Group is null ? null : new ModuleGroupSnapshot
        {
            State = new List<string>(spec.Group.State),
            Auras = spec.Group.Auras.Select(entry => new ModuleGroupAuraSnapshot
            {
                Name = entry.Name,
                HighPrecision = entry.HighPrecision,
                SpellId = entry.SpellId,
                SpellIds = new List<long>(entry.SpellIds),
                MaxApps = entry.MaxApps
            }).ToList(),
            Debuffs = new(spec.Group.Debuffs)
        },
        Nameplates = spec.Nameplates is null ? null : new ModuleNameplateSnapshot
        {
            ImprovedGarrote = spec.Nameplates.ImprovedGarrote,
            Threat = spec.Nameplates.Threat,
            CastSpell = spec.Nameplates.CastSpell,
            CastCountdown = spec.Nameplates.CastCountdown,
            Auras = spec.Nameplates.Auras.Select(CaptureAura).ToList()
        }
    };

    private static ModuleAuraSnapshot CaptureAura(ClassBlocksStore.AuraEntry entry) => new()
    {
        Name = entry.Name,
        HighPrecision = entry.HighPrecision,
        SpellId = entry.SpellId,
        SpellIds = new List<long>(entry.SpellIds),
        MaxApps = entry.MaxApps,
        IsPlayer = entry.IsPlayer
    };

    private static ModuleMacroEntrySnapshot CaptureMacro(ClassMacrosStore.ArrayEntry entry) => new()
    {
        Text = entry.Text,
        Comment = entry.Comment
    };

    private static void MergeSpec(
        ClassBlocksStore.SpecBlocks local,
        ModuleSpecSnapshot incoming,
        MergeCounters counters)
    {
        if (local.NestedStates)
        {
            if (incoming.NestedStates)
            {
                foreach (var category in StateCategories)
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
                foreach (var category in StateCategories)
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
            foreach (var category in new[]
                     {
                         ClassStateCatalog.CategoryState,
                         ClassStateCatalog.CategorySpecial,
                         ClassStateCatalog.CategoryResource,
                         ClassStateCatalog.CategoryRegion,
                         ClassStateCatalog.CategoryConfig
                     })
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
                CastCountdown = incoming.CastCountdown
            };
            counters.ConfigAdded++;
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

    private static bool AuraIdentityMatches(
        ClassBlocksStore.AuraEntry left,
        ClassBlocksStore.AuraEntry right)
    {
        return SpellIdentityMatches(
            GetAuraSpellIds(left.SpellId, left.SpellIds),
            left.Name,
            GetAuraSpellIds(right.SpellId, right.SpellIds),
            right.Name);
    }

    private static bool AuraIdentityMatches(
        ClassBlocksStore.AuraEntry left,
        ModuleAuraSnapshot right)
    {
        return SpellIdentityMatches(
            GetAuraSpellIds(left.SpellId, left.SpellIds),
            left.Name,
            GetAuraSpellIds(right.SpellId, right.SpellIds),
            right.Name);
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

    private static bool SpellIdentityMatches(
        ClassBlocksStore.SpellEntry left,
        ClassBlocksStore.SpellEntry right)
    {
        return IsValidSpellId(left.SpellId) && left.SpellId == right.SpellId;
    }

    private static bool SpellIdentityMatches(
        ClassBlocksStore.SpellEntry left,
        ModuleSpellSnapshot right)
    {
        return IsValidSpellId(left.SpellId) && left.SpellId == right.SpellId;
    }

    private static bool SpellIdentityMatches(
        IEnumerable<long> leftIds,
        string? leftName,
        IEnumerable<long> rightIds,
        string? rightName)
    {
        var leftIdSet = leftIds.Where(IsValidSpellId).ToHashSet();
        var rightIdSet = rightIds.Where(IsValidSpellId).ToHashSet();
        return leftIdSet.Count > 0
            && rightIdSet.Count > 0
            && leftIdSet.Overlaps(rightIdSet);
    }

    private static IEnumerable<long> GetSpellIds(long spellId)
        => IsValidSpellId(spellId) ? [spellId] : [];

    private static IEnumerable<long> GetAuraSpellIds(long? spellId, IEnumerable<long>? spellIds)
    {
        var result = new HashSet<long>();
        if (spellId is { } primary && IsValidSpellId(primary))
        {
            result.Add(primary);
        }

        foreach (var id in spellIds ?? [])
        {
            if (IsValidSpellId(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    private static bool IsValidSpellId(long spellId) => spellId > 0;

    private static bool IsValidItemId(long itemId) => itemId > 0;

    private static string DisplayName(string? name, long? spellId)
        => string.IsNullOrWhiteSpace(name) ? spellId?.ToString() ?? "未命名" : name.Trim();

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

            local.Add(new ClassBlocksStore.ItemsListEntry
            {
                ItemId = entry.ItemId,
                Index = entry.Index,
                Name = entry.Name,
                OriginalItemId = 0
            });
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

    private static MacroIdentity GetMacroIdentity(string text, string? comment, bool isSpecial)
    {
        var parsed = isSpecial
            ? FuyutsuiKeymapConverter.ParseSpecialMacro(text, comment)
            : FuyutsuiKeymapConverter.ParseStaticMacro(text, comment);
        var spell = parsed.Spell.Trim();
        return spell.Length > 0
            ? new MacroIdentity(isSpecial, parsed.Unit, spell, parsed.Condition)
            : new MacroIdentity(isSpecial, parsed.Unit, NormalizeMacroText(text), parsed.Condition);
    }

    private static string NormalizeMacroText(string? value)
        => (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private static void EnsureMacroCapacity(int classId, ClassMacrosStore.ClassMacros macros)
    {
        var slots = checked(macros.DynamicSpells.Count * GroupStateLayout.SlotCount
            + macros.StaticSpells.Count
            + macros.SpecialSpells.Count);
        if (slots > FuyutsuiKeymapConverter.MacroSlotCapacity)
        {
            var className = ClassNames.GetClassAndSpecName(classId, null).ClassName ?? $"职业{classId}";
            throw new InvalidOperationException(
                $"宏容量超限：{className} 合并后 {slots} 个槽位，最大 {FuyutsuiKeymapConverter.MacroSlotCapacity}。模块未导入。");
        }
    }

    private static void CommitDocuments(
        ClassBlocksStore.ClassFileDocument config,
        ClassMacrosStore.MacrosDocument macros,
        bool saveConfig,
        bool saveMacros)
    {
        var originalConfig = saveConfig ? File.ReadAllText(config.FilePath, Encoding.UTF8) : null;
        var originalMacros = saveMacros ? File.ReadAllText(macros.FilePath, Encoding.UTF8) : null;
        try
        {
            if (saveConfig)
            {
                ClassBlocksStore.Save(config);
            }
            if (saveMacros)
            {
                ClassMacrosStore.Save(macros);
            }
        }
        catch (Exception saveError)
        {
            var rollbackErrors = new List<Exception>();
            TryRestore(config.FilePath, originalConfig, rollbackErrors);
            TryRestore(macros.FilePath, originalMacros, rollbackErrors);
            if (rollbackErrors.Count > 0)
            {
                throw new AggregateException("模块依赖写入失败，且回滚未完全成功。", [saveError, .. rollbackErrors]);
            }
            throw;
        }
    }

    private static void TryRestore(string path, string? contents, ICollection<Exception> errors)
    {
        if (contents is null)
        {
            return;
        }
        try
        {
            AtomicFile.WriteAllText(path, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
    }

    private static bool SpellEquals(ClassBlocksStore.SpellEntry left, ModuleSpellSnapshot right)
        => left.SpellId == right.SpellId
           && left.HighPrecision == right.HighPrecision
           && left.Charge == right.Charge
           && left.ShowDuration == right.ShowDuration
           && left.CastCount == right.CastCount
           && left.ForcedKnown == right.ForcedKnown
           && left.InSpellBook == right.InSpellBook
           && left.UseSpellName == right.UseSpellName;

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

    // 仅用于冲突提示：静态宏按解析出的目标/技能/条件；特殊宏按手工技能名。
    private readonly record struct MacroIdentity(bool IsSpecial, int Unit, string Spell, string Condition);
}

internal sealed class ModuleDependencyImportResult
{
    public int ConfigAdded { get; set; }
    public int ConfigUpdated { get; set; }
    public int MacrosAdded { get; set; }
    public List<string> ChangedModules { get; } = new();
    public List<string> Conflicts { get; } = new();
    public HashSet<string> ConflictedModuleIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<RejectedModuleDependency> Rejected { get; } = new();
    public List<ModuleDefinition> SanitizedModules { get; } = new();
    public List<RemovedModuleStateField> RemovedStateFields { get; } = new();
    public bool HasChanges => ConfigAdded > 0 || ConfigUpdated > 0 || MacrosAdded > 0;
}

internal sealed record RejectedModuleDependency(
    string ModuleId, string ModuleName, string Reason, bool PixelCapacityExceeded = false);
internal sealed record RemovedModuleStateField(string ModuleName, string Category, string Name);
internal sealed record RemovedStateField(string Category, string Name);
