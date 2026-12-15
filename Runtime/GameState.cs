using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace Core;

public sealed class GameState
{
    public GameState(Dictionary<string, object?> values)
    {
        Values = values;
    }

    public Dictionary<string, object?> Values { get; }

    public IReadOnlyDictionary<string, object?> Spells =>
        Values.TryGetValue("spells", out var value) && value is IReadOnlyDictionary<string, object?> spells
            ? spells
            : FrozenDictionary<string, object?>.Empty;

    public IReadOnlyDictionary<string, object?> Auras =>
        Values.TryGetValue("auras", out var value) && value is IReadOnlyDictionary<string, object?> auras
            ? auras
            : FrozenDictionary<string, object?>.Empty;

    public IReadOnlyDictionary<string, string> SpellDisplayTypes =>
        Values.TryGetValue("$spellDisplayTypes", out var value) && value is IReadOnlyDictionary<string, string> displayTypes
            ? displayTypes
            : FrozenDictionary<string, string>.Empty;

    public IReadOnlyDictionary<string, IReadOnlyList<long>> AuraDisplayIds =>
        Values.TryGetValue("$auraDisplayIds", out var value) && value is IReadOnlyDictionary<string, IReadOnlyList<long>> displayIds
            ? displayIds
            : FrozenDictionary<string, IReadOnlyList<long>>.Empty;

    public IReadOnlyDictionary<string, long> ItemIds =>
        Values.TryGetValue("$itemIds", out var value) && value is IReadOnlyDictionary<string, long> itemIds
            ? itemIds
            : FrozenDictionary<string, long>.Empty;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Group =>
        Values.TryGetValue("group", out var value) && value is IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> group
            ? group
            : FrozenDictionary<string, IReadOnlyDictionary<string, object?>>.Empty;

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> Nameplates =>
        Values.TryGetValue("nameplates", out var value) && value is IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> nameplates
            ? nameplates
            : FrozenDictionary<string, IReadOnlyDictionary<string, object?>>.Empty;

    public IReadOnlyDictionary<long, int> TraitRanks =>
        Values.TryGetValue("$traitRanks", out var value) && value is IReadOnlyDictionary<long, int> ranks
            ? ranks
            : FrozenDictionary<long, int>.Empty;

    // UI 快照与运行状态完全脱离；嵌套集合不再被后续逻辑修改。
    internal GameState CreateSnapshot() => new(Values.ToDictionary(pair => pair.Key, pair => SnapshotValue(pair.Value), StringComparer.Ordinal));
    private static IReadOnlyDictionary<string, T> ReadOnlyCopy<T>(IEnumerable<KeyValuePair<string, T>> values)
        => new ReadOnlyDictionary<string, T>(values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
    internal static object? SnapshotValue(object? value) => value switch
    {
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> members =>
            ReadOnlyCopy(members.Select(pair => new KeyValuePair<string, IReadOnlyDictionary<string, object?>>(pair.Key,
                ReadOnlyCopy(pair.Value.Select(field => new KeyValuePair<string, object?>(field.Key, SnapshotValue(field.Value))))))),
        IReadOnlyDictionary<string, object?> fields => ReadOnlyCopy(fields.Select(pair =>
            new KeyValuePair<string, object?>(pair.Key, SnapshotValue(pair.Value)))),
        IReadOnlyDictionary<string, string> strings => ReadOnlyCopy(strings),
        IReadOnlyDictionary<string, int> numbers => ReadOnlyCopy(numbers),
        IReadOnlyDictionary<long, int> traitRanks => new ReadOnlyDictionary<long, int>(traitRanks.ToDictionary(pair => pair.Key, pair => pair.Value)),
        IReadOnlyDictionary<string, long> ids => ReadOnlyCopy(ids),
        IReadOnlyDictionary<string, string[]> aliases => ReadOnlyCopy(aliases.Select(pair =>
            new KeyValuePair<string, string[]>(pair.Key, pair.Value.ToArray()))),
        IReadOnlyDictionary<string, IReadOnlyList<long>> ids => ReadOnlyCopy(ids.Select(pair =>
            new KeyValuePair<string, IReadOnlyList<long>>(pair.Key, Array.AsReadOnly(pair.Value.ToArray())))),
        _ => value
    };

    public int GetInt(string key, int defaultValue = 0)
    {
        var value = GetValue(key);
        if (value is null)
        {
            return defaultValue;
        }

        return value switch
        {
            int i => i,
            long l => (int)l,
            bool b => b ? 1 : 0,
            string s when int.TryParse(s, out var parsed) => parsed,
            _ => defaultValue
        };
    }

    public bool GetBool(string key, bool defaultValue = false)
    {
        var value = GetValue(key);
        if (value is null)
        {
            return defaultValue;
        }

        return value switch
        {
            bool b => b,
            int i => i != 0,
            long l => l != 0,
            string s when int.TryParse(s, out var parsed) => parsed != 0,
            _ => defaultValue
        };
    }

    public object? GetValue(string key)
    {
        var normalized = key.Trim();
        if (normalized.StartsWith("state.", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["state.".Length..];
        }

        if (normalized.StartsWith("spells.", StringComparison.OrdinalIgnoreCase))
        {
            return Spells.TryGetValue(normalized["spells.".Length..], out var value) ? value : null;
        }

        if (normalized.StartsWith("auras.", StringComparison.OrdinalIgnoreCase))
        {
            return Auras.TryGetValue(normalized["auras.".Length..], out var value) ? value : null;
        }

        if (normalized.StartsWith("nameplates.", StringComparison.OrdinalIgnoreCase))
        {
            var parts = normalized["nameplates.".Length..].Split('.', 2);
            if (parts.Length == 2 && Nameplates.TryGetValue(parts[0], out var plate))
            {
                return plate.TryGetValue(parts[1], out var value) ? value : null;
            }
        }

        if (Values.TryGetValue(normalized, out var directValue))
            return directValue;

        // 旧模块的“难度”条件继续读取首领战难度，不影响新增的副本难度。
        return Values.TryGetValue(ClassStateCatalog.NormalizeName(normalized), out var legacyValue) ? legacyValue : null;
    }
}
