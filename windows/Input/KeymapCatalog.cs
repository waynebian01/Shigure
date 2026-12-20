using System.Text.Json;
using System.Text.Json.Nodes;

namespace Core;

/// <summary>
/// 从职业 keymap 文件构建模块编辑器可选择的技能与目标(unit)目录。
/// 同名技能只保留一个；unit 去重后升序排列。
/// 只读取职业级 keymap；有效条目规则与 KeymapService 保持一致。
/// </summary>
public sealed class KeymapCatalog
{
    private readonly string _baseDirectory;
    private readonly string _addonRoot;
    private readonly bool _isForever;
    private readonly ConfigService? _config;
    private readonly Dictionary<string, KeymapEntries> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime LastWriteUtc, ClassBlocksStore.ClassFileDocument Doc)> _classDocCache = new(StringComparer.OrdinalIgnoreCase);

    private KeymapCatalog(string baseDirectory, ConfigService? config, string addonRoot)
    {
        _baseDirectory = baseDirectory;
        _config = config;
        _addonRoot = addonRoot;
        _isForever = AddonConventions.IsForeverRuntimeDirectory(baseDirectory);
    }

    public static KeymapCatalog Load(string baseDirectory, string? addonRoot = null)
    {
        addonRoot ??= Path.Combine(baseDirectory, "Yonaguni");
        try
        {
            return new KeymapCatalog(baseDirectory, ConfigService.LoadFromBaseDirectory(baseDirectory), addonRoot);
        }
        catch
        {
            // config 缺失或损坏时仍可回退到 keymap/keymap.json。
            return new KeymapCatalog(baseDirectory, null, addonRoot);
        }
    }

    /// <summary>该职业 keymap 中出现过的技能名, 去重后按文件内首次出现的顺序排列。</summary>
    public IReadOnlyList<string> GetSpells(int? classId)
    {
        return GetEntries(classId).Spells;
    }

    /// <summary>该职业 keymap 中出现过的 unit 编号, 去重后升序排列。</summary>
    public IReadOnlyList<int> GetUnits(int? classId)
    {
        return GetEntries(classId).Units;
    }

    /// <summary>
    /// 指定技能在该职业 keymap 中实际配置过的 unit 编号(去重升序)。
    /// 技能为空时返回该职业全部 unit; 技能不在 keymap 中时返回空列表。
    /// </summary>
    public IReadOnlyList<int> GetUnitsForSpell(int? classId, string? spell)
    {
        var entries = GetEntries(classId);
        if (string.IsNullOrEmpty(spell))
        {
            return entries.Units;
        }

        return entries.UnitsBySpell.TryGetValue(spell, out var units) ? units : [];
    }

    public IReadOnlyList<int> GetUnitsForSpells(int? classId, IEnumerable<string> spells)
    {
        var entries = GetEntries(classId);
        var units = new SortedSet<int>();
        foreach (var spell in spells)
        {
            if (!string.IsNullOrWhiteSpace(spell)
                && entries.UnitsBySpell.TryGetValue(spell, out var spellUnits))
            {
                foreach (var unit in spellUnits)
                {
                    units.Add(unit);
                }
            }
        }

        return units.ToList();
    }

    /// <summary>指定技能和 unit 在 keymap 中配置过的宏条件，按文件内首次出现顺序返回。</summary>
    public IReadOnlyList<string> GetMacroConditions(int? classId, string? spell, int? unit)
    {
        if (string.IsNullOrWhiteSpace(spell))
        {
            return [];
        }

        var entries = GetEntries(classId);
        return entries.MacroConditions.TryGetValue((spell, unit.GetValueOrDefault()), out var conditions)
            ? conditions
            : [];
    }

    public IReadOnlyCollection<string> GetFailedSpellNames(int? classId)
    {
        if (classId is null || _config is null)
        {
            return [];
        }

        var doc = LoadCachedClassDocument(classId.Value);
        if (doc is null) return [];
        var ids = _config.GetFailedSpells(classId).Values.ToHashSet();
        return doc.SpellsList
            .Where(spell => ids.Contains(spell.SpellId) && !string.IsNullOrWhiteSpace(spell.Name))
            .Select(spell => spell.Name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public IReadOnlyCollection<string> GetFailedItemNames(int? classId)
    {
        if (classId is null || _config is null)
        {
            return [];
        }

        var doc = LoadCachedClassDocument(classId.Value);
        if (doc is null) return [];
        var ids = _config.GetInsertItems(classId).Values.ToHashSet();
        return doc.ItemsList
            .Where(item => ids.Contains(item.ItemId) && !string.IsNullOrWhiteSpace(item.Name))
            .Select(item => item.Name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private ClassBlocksStore.ClassFileDocument? LoadCachedClassDocument(int classId)
    {
        var path = Path.Combine(_addonRoot, "class", AddonConventions.GetClassLuaFileName(classId, _isForever));
        if (!File.Exists(path))
        {
            _classDocCache.Remove(path);
            return null;
        }

        try
        {
            var lastWriteUtc = File.GetLastWriteTimeUtc(path);
            if (_classDocCache.TryGetValue(path, out var cached) && cached.LastWriteUtc == lastWriteUtc)
            {
                return cached.Doc;
            }

            var doc = ClassBlocksStore.Load(path);
            _classDocCache[path] = (lastWriteUtc, doc);
            return doc;
        }
        catch
        {
            return null;
        }
    }

    private KeymapEntries GetEntries(int? classId)
    {
        var path = ResolveKeymapPath(classId);
        if (path is null)
        {
            return KeymapEntries.Empty;
        }

        if (_cache.TryGetValue(path, out var cached))
        {
            return cached;
        }

        var entries = ParseKeymap(path);
        _cache[path] = entries;
        return entries;
    }

    private string? ResolveKeymapPath(int? classId)
    {
        var path = ResolveKeymapFilePath(_baseDirectory, _config?.GetKeymapName(classId));
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// keymap 文件路径解析, 由 KeymapCatalog 与 KeymapService 共用以保证行为一致:
    /// .yml 改写为 .json; 绝对路径直接使用, 否则相对 baseDirectory/keymap; 找不到回退 keymap/keymap.json。
    /// 返回的是候选路径(可能仍不存在), 由调用方自行判断 File.Exists。
    /// </summary>
    internal static string ResolveKeymapFilePath(string baseDirectory, string? keymapName)
    {
        var name = keymapName ?? "keymap.json";
        if (name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase))
        {
            name = Path.ChangeExtension(name, ".json");
        }

        var path = Path.IsPathRooted(name)
            ? name
            : Path.Combine(baseDirectory, "keymap", name);

        return File.Exists(path)
            ? path
            : Path.Combine(baseDirectory, "keymap", "keymap.json");
    }

    private static KeymapEntries ParseKeymap(string path)
    {
        var spells = new List<string>();
        var units = new List<int>();
        var unitsBySpell = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var macroConditions = new Dictionary<(string Spell, int Unit), List<string>>();
        try
        {
            var seenSpells = new HashSet<string>(StringComparer.Ordinal);
            var seenUnits = new HashSet<int>();
            foreach (var record in KeymapFileParser.ReadValidRecords(path))
            {
                if (seenSpells.Add(record.Spell))
                {
                    spells.Add(record.Spell);
                }

                if (seenUnits.Add(record.Unit))
                {
                    units.Add(record.Unit);
                }

                if (!unitsBySpell.TryGetValue(record.Spell, out var spellUnits))
                {
                    spellUnits = new List<int>();
                    unitsBySpell[record.Spell] = spellUnits;
                }

                if (!spellUnits.Contains(record.Unit))
                {
                    spellUnits.Add(record.Unit);
                }

                var conditionKey = (record.Spell, record.Unit);
                if (!macroConditions.TryGetValue(conditionKey, out var conditions))
                {
                    conditions = new List<string>();
                    macroConditions[conditionKey] = conditions;
                }

                if (!conditions.Contains(record.MacroCondition, StringComparer.Ordinal))
                {
                    conditions.Add(record.MacroCondition);
                }
            }

            units.Sort();
            foreach (var spellUnits in unitsBySpell.Values)
            {
                spellUnits.Sort();
            }
        }
        catch
        {
            // keymap 损坏时返回空目录, 下拉降级为只有留空项。
            return KeymapEntries.Empty;
        }

        return new KeymapEntries(
            spells,
            units,
            unitsBySpell.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<int>)kvp.Value, StringComparer.Ordinal),
            macroConditions.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<string>)kvp.Value));
    }

    private sealed record KeymapEntries(
        IReadOnlyList<string> Spells,
        IReadOnlyList<int> Units,
        IReadOnlyDictionary<string, IReadOnlyList<int>> UnitsBySpell,
        IReadOnlyDictionary<(string Spell, int Unit), IReadOnlyList<string>> MacroConditions)
    {
        public static readonly KeymapEntries Empty = new(
            [],
            [],
            new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal),
            new Dictionary<(string Spell, int Unit), IReadOnlyList<string>>());
    }
}
