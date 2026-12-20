using System.Text.Json;
using System.Text.Json.Nodes;

namespace Core;

/// <summary>
/// 共享的 keymap/*.json 解析器，确保 KeymapService 与 KeymapCatalog 的有效条目及旧版单位兼容规则完全一致。
/// </summary>
internal static class KeymapFileParser
{
    internal readonly record struct KeymapRecord(int Unit, string Spell, string MacroCondition, string Hotkey);

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static IEnumerable<KeymapRecord> ReadValidRecords(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: DocumentOptions) as JsonObject;
        if (root is null)
        {
            yield break;
        }

        var unitMappingVersion = JsonHelpers.GetInt(
            JsonHelpers.Get(root, ReservedUnit.MappingVersionPropertyName)) ?? 3;

        foreach (var (_, node) in root)
        {
            if (node is not JsonObject entry)
            {
                continue;
            }

            var spell = JsonHelpers.GetString(JsonHelpers.Get(entry, "spell"))
                ?? JsonHelpers.GetString(JsonHelpers.Get(entry, "技能"));
            var hotkey = JsonHelpers.GetString(JsonHelpers.Get(entry, "hotkey"))
                ?? JsonHelpers.GetString(JsonHelpers.Get(entry, "热键"));

            if (string.IsNullOrWhiteSpace(spell) || string.IsNullOrWhiteSpace(hotkey))
            {
                continue;
            }

            var rawUnit = JsonHelpers.GetInt(JsonHelpers.Get(entry, "unit")) ?? 0;
            var normalizedMacro = KeymapCompatibility.NormalizeKeymapUnit(
                rawUnit,
                JsonHelpers.GetString(JsonHelpers.Get(entry, "宏条件")),
                unitMappingVersion);
            yield return new KeymapRecord(normalizedMacro.Unit, spell, normalizedMacro.Condition, hotkey);
        }
    }
}
