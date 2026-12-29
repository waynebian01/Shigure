using System.Text;

namespace Core;

internal sealed partial class ModuleDependencyService
{
    private readonly string _classDirectory;
    private readonly string _classMacrosPath;
    private readonly bool _classOnly;
    private readonly object _gate = new();

    public ModuleDependencyService(string addonRoot, bool isForever)
    {
        _classOnly = isForever;
        _classDirectory = Path.Combine(addonRoot, "class");
        _classMacrosPath = Path.Combine(addonRoot, "core", AddonConventions.GetClassMacrosFileName(isForever));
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

        YonaguniConfigConverter.EnsurePixelCapacity(spec, $"{Path.GetFileName(configDocument.FilePath)}[{specId}]",
            NameplateStateLayout.SupportsImprovedGarrote(_classOnly, classId, specId),
            EncounterTimelineStateLayout.IsSupported(_classOnly));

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
                    ex is YonaguniConfigConverter.PixelCapacityExceededException));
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
            YonaguniConfigConverter.EnsurePixelCapacity(localSpec,
                $"{Path.GetFileName(classPath)}[{snapshot.SpecId}]",
                NameplateStateLayout.SupportsImprovedGarrote(_classOnly, snapshot.ClassId, snapshot.SpecId),
                EncounterTimelineStateLayout.IsSupported(_classOnly));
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

    private string ResolveClassPath(int classId)
    {
        var path = Path.Combine(_classDirectory, AddonConventions.GetClassLuaFileName(classId, _classOnly));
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
        Totems = new(spec.Totems),
        Stats = PlayerStatLayout.AllStats.Where(def => spec.Stats.Contains(def.Key)).Select(def => def.Key).ToList(),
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
        Usable = spec.Usable.Select(entry => new ModuleUsableSpellSnapshot
        {
            Identifier = entry.Identifier,
            InsufficientPower = entry.InsufficientPower
        }).ToList(),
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
            Target = spec.Nameplates.Target,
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
