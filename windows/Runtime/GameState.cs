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

    public IReadOnlyDictionary<long, int> TraitTrees =>
        Values.TryGetValue("$traitTrees", out var value) && value is IReadOnlyDictionary<long, int> trees
            ? trees
            : FrozenDictionary<long, int>.Empty;

    // UI 快照与运行状态完全脱离；静态不可变 FrozenDictionary 直接复用，可变嵌套集合全部深拷贝。
    internal GameState CreateSnapshot()
    {
        var copy = new Dictionary<string, object?>(Values.Count, StringComparer.Ordinal);
        foreach (var pair in Values)
        {
            copy[pair.Key] = SnapshotValue(pair.Value);
        }

        return new GameState(copy);
    }

    private static IReadOnlyDictionary<string, T> CopyStringDictionary<T>(IReadOnlyDictionary<string, T> source)
    {
        if (source is FrozenDictionary<string, T>) return source;
        var copy = new Dictionary<string, T>(source.Count, StringComparer.Ordinal);
        foreach (var pair in source)
        {
            copy[pair.Key] = pair.Value;
        }

        return new ReadOnlyDictionary<string, T>(copy);
    }

    internal static object? SnapshotValue(object? value)
    {
        switch (value)
        {
            case null:
                return null;
            case FrozenDictionary<string, string> or FrozenDictionary<string, long>
                or FrozenDictionary<string, IReadOnlyList<long>> or FrozenDictionary<string, string[]>
                or FrozenDictionary<string, IReadOnlySet<long>>:
                return value;
            case IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> members:
            {
                var copy = new Dictionary<string, IReadOnlyDictionary<string, object?>>(members.Count, StringComparer.Ordinal);
                foreach (var pair in members)
                {
                    var inner = new Dictionary<string, object?>(pair.Value.Count, StringComparer.Ordinal);
                    foreach (var field in pair.Value)
                    {
                        inner[field.Key] = SnapshotValue(field.Value);
                    }

                    copy[pair.Key] = new ReadOnlyDictionary<string, object?>(inner);
                }

                return new ReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>>(copy);
            }
            case IReadOnlyDictionary<string, object?> fields:
            {
                var copy = new Dictionary<string, object?>(fields.Count, StringComparer.Ordinal);
                foreach (var pair in fields)
                {
                    copy[pair.Key] = SnapshotValue(pair.Value);
                }

                return new ReadOnlyDictionary<string, object?>(copy);
            }
            case IReadOnlyDictionary<string, string> strings:
                return CopyStringDictionary(strings);
            case IReadOnlyDictionary<string, int> numbers:
                return CopyStringDictionary(numbers);
            case IReadOnlyDictionary<long, int> traitRanks:
            {
                var copy = new Dictionary<long, int>(traitRanks.Count);
                foreach (var pair in traitRanks)
                {
                    copy[pair.Key] = pair.Value;
                }

                return new ReadOnlyDictionary<long, int>(copy);
            }
            case IReadOnlyDictionary<string, long> ids:
                return CopyStringDictionary(ids);
            case IReadOnlyDictionary<string, string[]> aliases:
            {
                var copy = new Dictionary<string, string[]>(aliases.Count, StringComparer.Ordinal);
                foreach (var pair in aliases)
                {
                    copy[pair.Key] = pair.Value.ToArray();
                }

                return new ReadOnlyDictionary<string, string[]>(copy);
            }
            case IReadOnlyDictionary<string, IReadOnlyList<long>> auraIds:
            {
                var copy = new Dictionary<string, IReadOnlyList<long>>(auraIds.Count, StringComparer.Ordinal);
                foreach (var pair in auraIds)
                {
                    copy[pair.Key] = Array.AsReadOnly(pair.Value.ToArray());
                }

                return new ReadOnlyDictionary<string, IReadOnlyList<long>>(copy);
            }
            default:
                return value;
        }
    }

    public int GetInt(string key, int defaultValue = 0)
        => StateValueConverter.TryToInt(GetValue(key), out var parsed) ? parsed : defaultValue;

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
