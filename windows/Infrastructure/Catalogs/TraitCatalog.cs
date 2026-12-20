using System.Globalization;
using System.Text.Json;

namespace Core;

internal sealed record TraitTalentEntry(long SpellId, string Name, int MaxRanks);

internal sealed record TraitTreeCatalogEntry(int Index, string Name, IReadOnlyList<TraitTalentEntry> Talents);

internal readonly record struct ObservedTraitEntry(long SpellId, int TreeIndex);

/// <summary>职业天赋树目录（从 config/traits.json 与运行期观测结果读取），供条件目录、编辑器菜单和名称解析共用。</summary>
internal sealed class TraitCatalog
{
    public static readonly TraitCatalog Empty = new(
        new Dictionary<int, IReadOnlyList<TraitTreeCatalogEntry>>(),
        new Dictionary<long, string>());

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly Dictionary<string, (DateTime Modified, TraitCatalog Catalog)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<(string Version, int ClassId, int SpecId), List<ObservedTraitEntry>> ObservedTraits = [];
    private static readonly object Gate = new();

    private readonly Dictionary<int, IReadOnlyList<TraitTreeCatalogEntry>> _treesByClass;
    private readonly Dictionary<long, string> _namesBySpellId;

    private sealed record RawClassTraits(string? Class, RawTree[]? Trees);
    private sealed record RawTree(int Index, string? Name, RawTalent[]? Talents);
    private sealed record RawTalent(long SpellId, string? Name, int MaxRanks);

    private TraitCatalog(
        Dictionary<int, IReadOnlyList<TraitTreeCatalogEntry>> treesByClass,
        Dictionary<long, string> namesBySpellId)
    {
        _treesByClass = treesByClass;
        _namesBySpellId = namesBySpellId;
    }

    public static TraitCatalog Load(string runtimeDirectory)
    {
        if (string.IsNullOrWhiteSpace(runtimeDirectory))
        {
            return Empty;
        }

        var path = Path.Combine(runtimeDirectory, "config", "traits.json");
        lock (Gate)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return Empty;
                }

                var modified = File.GetLastWriteTimeUtc(path);
                if (Cache.TryGetValue(path, out var cached) && cached.Modified == modified)
                {
                    return cached.Catalog;
                }

                var raw = JsonSerializer.Deserialize<Dictionary<string, RawClassTraits>>(
                    File.ReadAllText(path), JsonOptions);
                var treesByClass = new Dictionary<int, IReadOnlyList<TraitTreeCatalogEntry>>();
                var namesBySpellId = new Dictionary<long, string>();
                if (raw is not null)
                {
                    foreach (var (key, classTraits) in raw)
                    {
                        if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var classId)
                            || classId <= 0 || classTraits?.Trees is not { Length: > 0 })
                        {
                            continue;
                        }

                        var trees = new List<TraitTreeCatalogEntry>(classTraits.Trees.Length);
                        foreach (var tree in classTraits.Trees.OrderBy(item => item.Index))
                        {
                            if (tree.Index <= 0 || string.IsNullOrWhiteSpace(tree.Name))
                            {
                                continue;
                            }

                            var talents = new List<TraitTalentEntry>();
                            var seenSpells = new HashSet<long>();
                            if (tree.Talents is not null)
                            {
                                foreach (var talent in tree.Talents)
                                {
                                    if (talent.SpellId <= 0 || string.IsNullOrWhiteSpace(talent.Name)
                                        || !seenSpells.Add(talent.SpellId))
                                    {
                                        continue;
                                    }

                                    var name = talent.Name.Trim();
                                    talents.Add(new TraitTalentEntry(talent.SpellId, name, Math.Max(1, talent.MaxRanks)));
                                    namesBySpellId.TryAdd(talent.SpellId, name);
                                }
                            }

                            trees.Add(new TraitTreeCatalogEntry(tree.Index, tree.Name.Trim(), talents));
                        }

                        if (trees.Count > 0)
                        {
                            treesByClass[classId] = trees;
                        }
                    }
                }

                var catalog = new TraitCatalog(treesByClass, namesBySpellId);
                Cache[path] = (modified, catalog);
                return catalog;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return Empty;
            }
        }
    }

    /// <summary>记录运行中游戏上报的天赋法术 ID 及所属树（1=通用天赋，2=专精天赋，0=未分组），兼容无静态目录的场景。</summary>
    public static void RegisterObservedRanks(
        string version,
        int classId,
        int? specId,
        IReadOnlyDictionary<long, int> traitRanks,
        IReadOnlyDictionary<long, int>? traitTrees = null)
    {
        if (classId <= 0 || traitRanks.Count == 0)
        {
            return;
        }

        var key = (NormalizeVersion(version), classId, NormalizeSpecId(version, specId));
        lock (Gate)
        {
            if (!ObservedTraits.TryGetValue(key, out var list))
            {
                list = new List<ObservedTraitEntry>(traitRanks.Count);
                ObservedTraits[key] = list;
            }

            if (list.Count == traitRanks.Count)
            {
                var same = true;
                var index = 0;
                foreach (var spellId in traitRanks.Keys)
                {
                    var treeIndex = traitTrees is not null && traitTrees.TryGetValue(spellId, out var t) ? t : 0;
                    if (list[index].SpellId != spellId || list[index].TreeIndex != treeIndex)
                    {
                        same = false;
                        break;
                    }
                    index++;
                }

                if (same)
                {
                    return;
                }
            }

            list.Clear();
            foreach (var spellId in traitRanks.Keys)
            {
                if (spellId > 0)
                {
                    var treeIndex = traitTrees is not null && traitTrees.TryGetValue(spellId, out var t) ? t : 0;
                    list.Add(new ObservedTraitEntry(spellId, treeIndex));
                }
            }
        }
    }

    public static IReadOnlyList<ObservedTraitEntry> GetObservedTraits(string version, int? classId, int? specId)
    {
        if (classId is not > 0)
        {
            return [];
        }

        var key = (NormalizeVersion(version), classId.Value, NormalizeSpecId(version, specId));
        lock (Gate)
        {
            return ObservedTraits.TryGetValue(key, out var list)
                ? list.ToArray()
                : [];
        }
    }

    private static string NormalizeVersion(string? version)
        => AddonConventions.IsForeverVersion(version) ? AddonConventions.ForeverVersion : AddonConventions.RetailVersion;

    private static int NormalizeSpecId(string? version, int? specId)
        => AddonConventions.IsForeverVersion(version) ? 1 : (specId is > 0 ? specId.Value : 0);

    public IReadOnlyList<TraitTreeCatalogEntry> GetTrees(int? classId)
        => classId is > 0 && _treesByClass.TryGetValue(classId.Value, out var trees)
            ? trees
            : [];

    public bool TryGetTreeName(int? classId, int treeIndex, out string name)
    {
        foreach (var tree in GetTrees(classId))
        {
            if (tree.Index == treeIndex)
            {
                name = tree.Name;
                return true;
            }
        }

        name = string.Empty;
        return false;
    }

    public bool TryResolveTalentName(int? classId, long spellId, out string name)
    {
        if (spellId <= 0)
        {
            name = string.Empty;
            return false;
        }

        if (classId is > 0 && _treesByClass.TryGetValue(classId.Value, out var trees))
        {
            foreach (var tree in trees)
            {
                foreach (var talent in tree.Talents)
                {
                    if (talent.SpellId == spellId)
                    {
                        name = talent.Name;
                        return true;
                    }
                }
            }
        }

        if (_namesBySpellId.TryGetValue(spellId, out var fallback))
        {
            name = fallback;
            return true;
        }

        name = string.Empty;
        return false;
    }
}
