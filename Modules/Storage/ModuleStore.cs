using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Shigure;

public sealed class ModuleStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    private readonly object _gate = new();
    private long _generation;
    private ModuleDefinition[]? _runtimeModules;
    private readonly Dictionary<(string?, int?, int?, int?, int?), ModuleDefinition?> _runtimeSelections = new();

    internal long Generation { get { lock (_gate) return _generation; } }

    private void InvalidateRuntime()
    {
        _generation++;
        _runtimeModules = null;
        _runtimeSelections.Clear();
    }

    internal ModuleDefinition? FindRuntimeModule(string? selected, int? classId, int? specId, int? party, int? talent)
    {
        using var measurement = RuntimeMetrics.Measure("module.select");
        lock (_gate)
        {
            var key = (selected, classId, specId, party, talent);
            if (_runtimeSelections.TryGetValue(key, out var cached)) return cached;
            _runtimeModules ??= _modules.Where(module => !_incompatibleVersionModuleIds.Contains(module.Id)
                && !_rejectedModuleIds.Contains(module.Id)).Select(module =>
                {
                    var copy = module.Clone();
                    _ = new ModuleExecutionPlan(copy);
                    return copy;
                }).ToArray();
            var matches = SortMatches(_runtimeModules, classId, specId, party, talent);
            var result = !string.IsNullOrWhiteSpace(selected)
                ? matches.FirstOrDefault(module => string.Equals(module.Id, selected, StringComparison.OrdinalIgnoreCase))
                    ?? matches.FirstOrDefault()
                : matches.FirstOrDefault();
            if (_runtimeSelections.Count >= 256) _runtimeSelections.Clear();
            _runtimeSelections[key] = result;
            return result;
        }
    }
    private List<ModuleDefinition> _modules = new();
    private readonly HashSet<string> _incompatibleVersionModuleIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rejectedModuleIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _importIssueModuleIds = new(StringComparer.OrdinalIgnoreCase);

    public ModuleStore(string moduleDirectory)
    {
        ModuleDirectory = moduleDirectory;
        Directory.CreateDirectory(ModuleDirectory);
        Reload();
    }

    public string ModuleDirectory { get; private set; }

    public void UseDirectory(string directory)
    {
        lock (_gate)
        {
            ModuleDirectory = directory;
            _rejectedModuleIds.Clear();
            _importIssueModuleIds.Clear();
            Reload();
        }
    }

    public static string ResolveModuleDirectory()
    {
        return Path.Combine(AppPaths.UserDataDirectory, "module");
    }

    public IReadOnlyList<ModuleDefinition> GetModules()
    {
        lock (_gate)
        {
            return _modules
                .Where(module => !_incompatibleVersionModuleIds.Contains(module.Id)
                                 && !_rejectedModuleIds.Contains(module.Id))
                .Select(module => module.Clone())
                .ToList();
        }
    }

    /// <summary>
    /// 依赖导入用：包含版本过期模块，仍排除上次导入被拒绝的模块。
    /// </summary>
    public IReadOnlyList<ModuleDefinition> GetModulesForImport()
    {
        lock (_gate)
        {
            return _modules
                .Where(module => !_rejectedModuleIds.Contains(module.Id))
                .Select(module => module.Clone())
                .ToList();
        }
    }

    public IReadOnlyList<ModuleDefinition> GetModulesForDisplay()
    {
        lock (_gate)
        {
            return _modules.Select(module => module.Clone()).ToList();
        }
    }

    public void SetImportIssues(
        IEnumerable<string> rejectedModuleIds,
        IEnumerable<string> conflictedModuleIds)
    {
        lock (_gate)
        {
            _rejectedModuleIds.Clear();
            _rejectedModuleIds.UnionWith(rejectedModuleIds);

            _importIssueModuleIds.Clear();
            _importIssueModuleIds.UnionWith(_rejectedModuleIds);
            _importIssueModuleIds.UnionWith(conflictedModuleIds);
            InvalidateRuntime();
        }
    }

    public bool HasImportIssue(string moduleId)
    {
        lock (_gate)
        {
            return _incompatibleVersionModuleIds.Contains(moduleId)
                || _importIssueModuleIds.Contains(moduleId);
        }
    }

    public static bool HasCompatibleVersion(ModuleDefinition module)
        => string.Equals(module.Version?.Trim(), AppInfo.Version.Trim(), StringComparison.Ordinal);

    public void Reload()
    {
        lock (_gate)
        {
            Directory.CreateDirectory(ModuleDirectory);
            var loaded = new List<ModuleDefinition>();
            _incompatibleVersionModuleIds.Clear();
            foreach (var file in Directory.EnumerateFiles(ModuleDirectory, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var module = JsonSerializer.Deserialize<ModuleDefinition>(File.ReadAllText(file), JsonOptions);
                    if (module is null)
                    {
                        continue;
                    }

                    Normalize(module);
                    module.FilePath = file;
                    loaded.Add(module);
                    if (!HasCompatibleVersion(module))
                    {
                        _incompatibleVersionModuleIds.Add(module.Id);
                    }
                }
                catch
                {
                    // 单个模块损坏时跳过，避免影响其它模块加载。
                }
            }

            _modules = SortModules(loaded).ToList();
            InvalidateRuntime();
            _rejectedModuleIds.Clear();
            _importIssueModuleIds.Clear();
        }
    }

    public ModuleDefinition? FindSelectedOrBestMatch(string? selectedModuleId, int? classId, int? specId, int? partyType, int? heroTalent)
    {
        lock (_gate)
        {
            var matches = SortMatches(
                    _modules.Where(module => !_incompatibleVersionModuleIds.Contains(module.Id)
                                             && !_rejectedModuleIds.Contains(module.Id)),
                    classId,
                    specId,
                    partyType,
                    heroTalent)
                .ToList();
            if (!string.IsNullOrWhiteSpace(selectedModuleId))
            {
                var selected = matches.FirstOrDefault(module =>
                    string.Equals(module.Id, selectedModuleId, StringComparison.OrdinalIgnoreCase));
                if (selected is not null)
                {
                    return selected.Clone();
                }
            }

            return matches.FirstOrDefault()?.Clone();
        }
    }

    public IReadOnlyList<ModuleDefinition> FindMatches(int? classId, int? specId, int? partyType, int? heroTalent)
    {
        lock (_gate)
        {
            return SortMatches(
                    _modules.Where(module => !_incompatibleVersionModuleIds.Contains(module.Id)
                                             && !_rejectedModuleIds.Contains(module.Id)),
                    classId,
                    specId,
                    partyType,
                    heroTalent)
                .Select(module => module.Clone())
                .ToList();
        }
    }

    public ModuleDefinition Save(ModuleDefinition module)
    {
        Normalize(module);
        var oldPath = module.FilePath;
        var path = BuildModulePath(module);
        lock (_gate)
        {
            if (_modules.Any(existing =>
                !string.Equals(existing.Id, module.Id, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existing.Name, module.Name, StringComparison.CurrentCultureIgnoreCase)))
            {
                throw new InvalidOperationException($"模块名称“{module.Name}”已存在。");
            }

            if (File.Exists(path)
                && (string.IsNullOrWhiteSpace(oldPath) || !PathsEqual(oldPath, path)))
            {
                throw new InvalidOperationException($"模块文件“{Path.GetFileName(path)}”已存在，请使用其他名称。");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WriteFileAtomically(path, JsonSerializer.Serialize(module, JsonOptions));

            if (!string.IsNullOrWhiteSpace(oldPath)
                && IsInsideModuleDirectory(oldPath)
                && !PathsEqual(oldPath, path)
                && File.Exists(oldPath))
            {
                try
                {
                    File.Delete(oldPath);
                }
                catch (Exception deleteError)
                {
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception rollbackError)
                    {
                        throw new AggregateException(
                            "模块已写入新文件，但旧文件删除失败，且无法回滚新文件。",
                            deleteError,
                            rollbackError);
                    }

                    throw;
                }
            }

            module.FilePath = path;
            _modules.RemoveAll(existing =>
                string.Equals(existing.Id, module.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(existing.FilePath, path, StringComparison.OrdinalIgnoreCase));
            _modules.Add(module.Clone());
            _modules = SortModules(_modules).ToList();
            UpdateVersionCompatibility(module);
            _rejectedModuleIds.Remove(module.Id);
            _importIssueModuleIds.Remove(module.Id);
            InvalidateRuntime();

            return module.Clone();
        }
    }

    /// <summary>
    /// 回写已更新的模块依赖快照，并保留模块原有文件位置。
    /// </summary>
    public ModuleDefinition SaveDependenciesInPlace(ModuleDefinition module)
    {
        Normalize(module);
        lock (_gate)
        {
            var existing = _modules.FirstOrDefault(item =>
                string.Equals(item.Id, module.Id, StringComparison.OrdinalIgnoreCase));
            if (existing is null || string.IsNullOrWhiteSpace(existing.FilePath))
            {
                throw new InvalidOperationException($"找不到要清理的模块“{module.Name}”。");
            }

            var path = existing.FilePath;
            if (!IsInsideModuleDirectory(path) || !File.Exists(path))
            {
                throw new InvalidOperationException($"模块文件不在模块目录中或已不存在: {path}");
            }

            module.FilePath = path;
            WriteFileAtomically(path, JsonSerializer.Serialize(module, JsonOptions));
            _modules.Remove(existing);
            _modules.Add(module.Clone());
            _modules = SortModules(_modules).ToList();
            UpdateVersionCompatibility(module);
            _rejectedModuleIds.Remove(module.Id);
            _importIssueModuleIds.Remove(module.Id);
            InvalidateRuntime();
            return module.Clone();
        }
    }

    public void Delete(ModuleDefinition module)
    {
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(module.FilePath)
                && IsInsideModuleDirectory(module.FilePath)
                && File.Exists(module.FilePath))
            {
                File.Delete(module.FilePath);
            }

            _modules.RemoveAll(existing =>
                string.Equals(existing.Id, module.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(existing.FilePath, module.FilePath, StringComparison.OrdinalIgnoreCase));
            _incompatibleVersionModuleIds.Remove(module.Id);
            _rejectedModuleIds.Remove(module.Id);
            _importIssueModuleIds.Remove(module.Id);
            InvalidateRuntime();
        }
    }

    private void UpdateVersionCompatibility(ModuleDefinition module)
    {
        if (HasCompatibleVersion(module))
        {
            _incompatibleVersionModuleIds.Remove(module.Id);
        }
        else
        {
            _incompatibleVersionModuleIds.Add(module.Id);
        }
    }

    public static string CreateModuleId(string name)
    {
        return $"{SanitizeFileName(name)}-{DateTimeOffset.Now:yyyyMMddHHmmssfff}";
    }

    public string CreateNextModuleName()
    {
        lock (_gate)
        {
            for (var index = 1; ; index++)
            {
                var name = $"新模块{index.ToString(CultureInfo.InvariantCulture)}";
                if (!_modules.Any(module => string.Equals(module.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                {
                    return name;
                }
            }
        }
    }

    private static void WriteFileAtomically(string path, string content)
    {
        var directory = Path.GetDirectoryName(path)!;
        var tempPath = Path.Combine(
            directory,
            $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(tempPath, content);
            if (File.Exists(path))
            {
                File.Move(tempPath, path, overwrite: true);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // 保留原始写入异常；残留临时文件不会被模块扫描加载。
            }

            throw;
        }
    }

    private static IEnumerable<ModuleDefinition> SortModules(IEnumerable<ModuleDefinition> modules)
    {
        return modules
            .OrderBy(module => module.Match.ClassId ?? int.MaxValue)
            .ThenBy(module => module.Match.SpecId ?? int.MaxValue)
            .ThenBy(module => PartyTypeSortKey(module.Match.PartyType))
            .ThenBy(module => module.Match.HeroTalent ?? int.MaxValue)
            .ThenBy(module => module.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private static IEnumerable<ModuleDefinition> SortMatches(
        IEnumerable<ModuleDefinition> modules,
        int? classId,
        int? specId,
        int? partyType,
        int? heroTalent)
    {
        return modules
            .Where(module => module.Match.Matches(classId, specId, partyType, heroTalent))
            .OrderByDescending(module => module.Match.Specificity)
            .ThenBy(module => module.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private string BuildModulePath(ModuleDefinition module)
    {
        var fileName = $"{SanitizeFileName(module.Name)}.json";
        return Path.Combine(ModuleDirectory, fileName);
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
    }

    private static void Normalize(ModuleDefinition module)
    {
        if (string.IsNullOrWhiteSpace(module.Name))
        {
            module.Name = "新模块";
        }

        if (string.IsNullOrWhiteSpace(module.Id))
        {
            module.Id = CreateModuleId(module.Name);
        }

        module.Match ??= new ModuleMatch();
        module.Match.PartyType = ModuleMatch.NormalizePartyTypeValue(module.Match.PartyType);
        module.Units ??= new List<ModuleUnit>();
        module.Counts ??= new List<ModuleCountField>();
        module.EnemyCounts ??= new List<ModuleEnemyCountField>();
        module.AverageHealthFields ??= new List<ModuleAverageHealthField>();
        module.ValueAdjustments ??= new List<ModuleValueAdjustment>();
        module.NumberArrays ??= new List<ModuleNumberArray>();
        module.Units.RemoveAll(unit => string.IsNullOrWhiteSpace(unit.Name));
        module.Counts.RemoveAll(count => string.IsNullOrWhiteSpace(count.Name));
        module.EnemyCounts.RemoveAll(count => string.IsNullOrWhiteSpace(count.Name));
        module.AverageHealthFields.RemoveAll(field => string.IsNullOrWhiteSpace(field.Name));
        module.ValueAdjustments.RemoveAll(adjustment => string.IsNullOrWhiteSpace(adjustment.Field));
        module.NumberArrays.RemoveAll(array => string.IsNullOrWhiteSpace(array.Name));
        foreach (var array in module.NumberArrays)
        {
            array.Name = array.Name.Trim();
            array.Numbers = (array.Numbers ?? []).Distinct().ToList();
        }
        module.ResetNumberArrayCache();
        foreach (var unit in module.Units)
        {
            unit.Name = unit.Name.Trim();
            unit.ValueName = string.IsNullOrWhiteSpace(unit.ValueName) ? null : unit.ValueName.Trim();
            unit.FilterGroups ??= new List<ModuleCountConditionGroup>();
            NormalizeCountFilterGroups(unit.FilterGroups);
            if (unit.TargetField != UnitTargetFieldKind.Aura)
            {
                unit.TargetAuraSpellId = null;
            }
            else if (unit.TargetAuraSpellId is not > 0)
            {
                unit.TargetAuraSpellId = null;
            }
        }

        foreach (var count in module.Counts)
        {
            count.Name = count.Name.Trim();
            count.FilterGroups ??= new List<ModuleCountConditionGroup>();
            NormalizeCountFilterGroups(count.FilterGroups);
        }

        foreach (var count in module.EnemyCounts)
        {
            count.Name = count.Name.Trim();
            count.FilterGroups ??= new List<ModuleCountConditionGroup>();
            NormalizeCountFilterGroups(count.FilterGroups);
        }

        foreach (var field in module.AverageHealthFields)
        {
            field.Name = field.Name.Trim();
            field.FilterGroups ??= new List<ModuleCountConditionGroup>();
            NormalizeCountFilterGroups(field.FilterGroups);
        }

        foreach (var adjustment in module.ValueAdjustments)
        {
            adjustment.Field = adjustment.Field.Trim();
            adjustment.Condition = adjustment.Condition?.Trim() ?? string.Empty;
            adjustment.Formula = adjustment.Formula?.Trim() ?? string.Empty;
            if (adjustment.TeammateTarget is { } teammateTarget)
            {
                teammateTarget.Field = teammateTarget.Field?.Trim();
                teammateTarget.UnitName = teammateTarget.UnitName?.Trim();
                adjustment.IsCustom = false;
            }
            if (adjustment.IsCustom || !string.IsNullOrWhiteSpace(adjustment.Formula))
                adjustment.IsPostAdjustment = false;
            adjustment.Operation = adjustment.IsCustom ? "=" : adjustment.Operation?.Trim() ?? "+";
            adjustment.Value = adjustment.Value?.Trim() ?? "0";
            if (adjustment.IsCustom && !adjustment.IsCustomNumeric && string.IsNullOrWhiteSpace(adjustment.Formula))
                adjustment.Value = ModuleValueAdjustment.ConditionBooleanValue;
        }

        module.Rules ??= new List<ModuleRule>();
        module.SubLogics ??= [];
        var logicIds = new HashSet<string>(StringComparer.Ordinal);
        var logicNames = new HashSet<string>(StringComparer.Ordinal) { "主逻辑" };
        foreach (var logic in module.SubLogics)
        {
            if (string.IsNullOrWhiteSpace(logic.Id)) logic.Id = Guid.NewGuid().ToString("N");
            if (!logicIds.Add(logic.Id)) throw new InvalidOperationException("次逻辑的 ID 重复。");
            logic.Name = logic.Name?.Trim() ?? string.Empty;
            if (logic.Name.Length == 0 || !logicNames.Add(logic.Name))
                throw new InvalidOperationException($"次逻辑名称“{logic.Name}”为空、重复或使用了保留名称。");
            logic.Rules ??= [];
        }
        var allRules = ModuleApl.Entries(module).Select(entry => entry.Rule).ToArray();
        foreach (var rule in allRules)
        {
            if (string.IsNullOrWhiteSpace(rule.Id)) rule.Id = Guid.NewGuid().ToString("N");
            if (ModuleApl.IsInvocation(rule))
            {
                ModuleApl.ClearCallSettings(rule);
                var target = module.SubLogics.FirstOrDefault(logic => logic.Id == rule.CallTargetId);
                if (target is null) rule.Enabled = false;
                else rule.CallTargetName = target.Name;
            }
            rule.Comment = rule.Comment?.Trim() ?? string.Empty;
            rule.Spell = rule.Spell?.Trim() ?? string.Empty;
            rule.MacroCondition = MacroConditionText.NormalizeCurrent(rule.MacroCondition);
            rule.DelayMs = rule.DelayMs is > 0 ? rule.DelayMs : null;
            rule.LogicDelayMs = rule.LogicDelayMs is > 0 ? rule.LogicDelayMs : null;
            rule.HitDelayMs = rule.HitDelayMs is > 0 ? rule.HitDelayMs : null;
            rule.MatchDelayMs = rule.MatchDelayMs is > 0 ? rule.MatchDelayMs : null;
            rule.ContinueLogic = rule.ContinueLogic is true ? true : null;
        }
    }

    private static void NormalizeCountFilterGroups(List<ModuleCountConditionGroup> groups)
    {
        foreach (var group in groups)
        {
            group.Conditions ??= new List<ModuleCountCondition>();
            foreach (var condition in group.Conditions)
            {
                condition.ValueField = condition.ValueKind is CountConditionValueKind.StateField
                    or CountConditionValueKind.NumberArray
                    && !string.IsNullOrWhiteSpace(condition.ValueField)
                        ? condition.ValueField.Trim()
                        : null;
                condition.AuraSpellId = condition.Field == CountConditionFieldKind.Aura
                    && condition.AuraSpellId is > 0
                        ? condition.AuraSpellId
                        : null;
            }
        }
    }

    private bool IsInsideModuleDirectory(string path)
    {
        var fullDirectory = Path.GetFullPath(ModuleDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullPath = Path.GetFullPath(path);
        return fullPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeFileName(string value)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "module" : value.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            text = text.Replace(invalid, '-');
        }

        text = Regex.Replace(text, @"\s+", "-");
        return text.Length > 64 ? text[..64] : text;
    }

    private static int PartyTypeSortKey(string? value)
    {
        return ModuleMatch.NormalizePartyTypeValue(value) switch
        {
            null => int.MaxValue,
            "0" => 0,
            "1-40" => 1,
            "46" => 46,
            var other when int.TryParse(other, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number,
            _ => int.MaxValue - 1
        };
    }
}
