using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Serialization;

namespace Shigure;

public sealed class ModuleDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = "新模块";
    public string Author { get; set; } = string.Empty;
    public string RecommendedTalent { get; set; } = string.Empty;
    // 保存时写入当时的 Shigure 版本(AppInfo.Version)。
    public string Version { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public ModuleMatch Match { get; set; } = new();
    public List<ModuleUnit> Units { get; set; } = new();
    public List<ModuleCountField> Counts { get; set; } = new();
    public List<ModuleEnemyCountField> EnemyCounts { get; set; } = new();
    public List<ModuleAverageHealthField> AverageHealthFields { get; set; } = new();
    public List<ModuleValueAdjustment> ValueAdjustments { get; set; } = new();
    public List<ModuleNumberArray> NumberArrays { get; set; } = new();
    public List<ModuleRule> Rules { get; set; } = new();
    public List<ModuleSubLogic> SubLogics { get; set; } = new();
    public ModuleDependencySnapshot? Dependencies { get; set; }

    [JsonIgnore]
    public string? FilePath { get; set; }

    internal ModuleExecutionPlan? ExecutionPlan { get; set; }

    private Lazy<IReadOnlyDictionary<string, IReadOnlySet<long>>>? _numberArrayCache;

    internal void ResetNumberArrayCache() => _numberArrayCache = null;

    private Lazy<IReadOnlyDictionary<string, IReadOnlySet<long>>> GetNumberArrayCache()
    {
        if (_numberArrayCache is not null) return _numberArrayCache;
        // 捕获快照，与可编辑的数组列表隔离；克隆共享延迟载入结果。
        var definitions = NumberArrays.Select(array => array.Clone()).ToArray();
        return _numberArrayCache = new(() => definitions
            .Where(array => !string.IsNullOrWhiteSpace(array.Name))
            .GroupBy(array => array.Name, StringComparer.Ordinal)
            .ToFrozenDictionary(group => group.Key,
                group => (IReadOnlySet<long>)group.First().Numbers.ToFrozenSet(), StringComparer.Ordinal));
    }

    internal IReadOnlyDictionary<string, IReadOnlySet<long>> GetNumberArrays() => GetNumberArrayCache().Value;

    public ModuleDefinition Clone()
    {
        return new ModuleDefinition
        {
            _numberArrayCache = GetNumberArrayCache(),
            Id = Id,
            Name = Name,
            Author = Author,
            RecommendedTalent = RecommendedTalent,
            Version = Version,
            Enabled = Enabled,
            FilePath = FilePath,
            Match = Match.Clone(),
            Units = Units.Select(unit => unit.Clone()).ToList(),
            Counts = Counts.Select(count => count.Clone()).ToList(),
            EnemyCounts = EnemyCounts.Select(count => count.Clone()).ToList(),
            AverageHealthFields = AverageHealthFields.Select(field => field.Clone()).ToList(),
            ValueAdjustments = ValueAdjustments.Select(adjustment => adjustment.Clone()).ToList(),
            NumberArrays = NumberArrays.Select(array => array.Clone()).ToList(),
            Rules = Rules.Select(rule => rule.Clone()).ToList(),
            SubLogics = SubLogics.Select(logic => logic.Clone()).ToList(),
            Dependencies = Dependencies?.Clone()
        };
    }

    public static ModuleDefinition CreateDefault(string name = "新模块")
    {
        return new ModuleDefinition
        {
            Id = ModuleStore.CreateModuleId(name),
            Name = name,
            Version = AppInfo.Version,
            Enabled = true,
            Rules = []
        };
    }
}

public enum ModuleNumberArrayKind
{
    [JsonStringEnumMemberName("spell")]
    Spell = 0,
    [JsonStringEnumMemberName("boss")]
    Boss,
    [JsonStringEnumMemberName("map")]
    Map,
    [JsonStringEnumMemberName("other")]
    Other,
    [JsonStringEnumMemberName("raid")]
    Raid
}

public sealed class ModuleNumberArray
{
    public string Name { get; set; } = string.Empty;
    public List<long> Numbers { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ModuleNumberArrayKind Kind { get; set; }

    public ModuleNumberArray Clone() => new()
    {
        Name = Name,
        Numbers = Numbers.ToList(),
        Kind = Kind
    };
}

public sealed class ModuleMatch
{
    public int? ClassId { get; set; }
    public int? SpecId { get; set; }
    public string? PartyType { get; set; }
    public int? HeroTalent { get; set; }

    [JsonIgnore]
    public int Specificity =>
        Count(ClassId) + Count(SpecId) + Count(PartyType) + Count(HeroTalent);

    public bool Matches(int? classId, int? specId, int? partyType, int? heroTalent)
    {
        return MatchesOne(ClassId, classId)
            && MatchesOne(SpecId, specId)
            && MatchesPartyType(PartyType, partyType)
            && MatchesOne(HeroTalent, heroTalent);
    }

    public ModuleMatch Clone()
    {
        return new ModuleMatch
        {
            ClassId = ClassId,
            SpecId = SpecId,
            PartyType = NormalizePartyTypeValue(PartyType),
            HeroTalent = HeroTalent
        };
    }

    public static string? NormalizePartyTypeValue(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrWhiteSpace(text)
            || text == "*"
            || string.Equals(text, "any", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(text, "单人", StringComparison.OrdinalIgnoreCase))
        {
            return "0";
        }

        if (string.Equals(text, "团队", StringComparison.OrdinalIgnoreCase))
        {
            return "1-40";
        }

        if (string.Equals(text, "队伍", StringComparison.OrdinalIgnoreCase))
        {
            return "46";
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            || int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out number))
        {
            return number is >= 1 and <= 40 ? "1-40" : number.ToString(CultureInfo.InvariantCulture);
        }

        var rangeParts = text.Split('-', 2, StringSplitOptions.TrimEntries);
        if (rangeParts.Length == 2
            && int.TryParse(rangeParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
            && int.TryParse(rangeParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var end))
        {
            return start <= end
                ? $"{start.ToString(CultureInfo.InvariantCulture)}-{end.ToString(CultureInfo.InvariantCulture)}"
                : $"{end.ToString(CultureInfo.InvariantCulture)}-{start.ToString(CultureInfo.InvariantCulture)}";
        }

        return text;
    }

    private static bool MatchesOne(int? expected, int? actual)
    {
        return expected is null || actual == expected;
    }

    private static bool MatchesPartyType(string? expected, int? actual)
    {
        var normalized = NormalizePartyTypeValue(expected);
        if (normalized is null)
        {
            return true;
        }

        if (actual is null)
        {
            return false;
        }

        var rangeParts = normalized.Split('-', 2, StringSplitOptions.TrimEntries);
        if (rangeParts.Length == 2
            && int.TryParse(rangeParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var start)
            && int.TryParse(rangeParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var end))
        {
            return actual.Value >= start && actual.Value <= end;
        }

        return int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out var exact)
            && actual.Value == exact;
    }

    private static int Count(int? value)
    {
        return value is null ? 0 : 1;
    }

    private static int Count(string? value)
    {
        return NormalizePartyTypeValue(value) is null ? 0 : 1;
    }
}

public sealed class ModuleRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public string Condition { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    // 此规则命中后，两次实际发送之间的最小间隔（毫秒）；null/0 表示不限制。
    public int? DelayMs { get; set; }
    // 此规则实际发送按键后，暂停整个逻辑循环的时长（毫秒）；null/0 表示不暂停。
    public int? LogicDelayMs { get; set; }
    // 条件命中后，每次实际执行前等待的时长（毫秒）。
    public int? HitDelayMs { get; set; }
    // 条件由命中变为不命中后，继续保持命中的时长（毫秒）；未继续逻辑时锁定已执行的规则。
    public int? MatchDelayMs { get; set; }
    // 命中后发送或等待延迟命中时是否继续判断后续规则；null/false 表示结束本轮判断。
    public bool? ContinueLogic { get; set; }
    public int? Unit { get; set; }
    public string? UnitName { get; set; }
    public string Spell { get; set; } = string.Empty;
    public string? CallTargetId { get; set; }
    public string? CallTargetName { get; set; }
    // 空字符串表示无宏条件。
    public string MacroCondition { get; set; } = string.Empty;
    public string Hotkey { get; set; } = string.Empty;
    public string Step { get; set; } = string.Empty;

    public ModuleRule Clone()
    {
        return new ModuleRule
        {
            Id = Id,
            Enabled = Enabled,
            Condition = Condition,
            Comment = Comment,
            DelayMs = DelayMs,
            LogicDelayMs = LogicDelayMs,
            HitDelayMs = HitDelayMs,
            MatchDelayMs = MatchDelayMs,
            ContinueLogic = ContinueLogic,
            Unit = Unit,
            UnitName = UnitName,
            Spell = Spell,
            CallTargetId = CallTargetId,
            CallTargetName = CallTargetName,
            MacroCondition = MacroCondition,
            Hotkey = Hotkey,
            Step = Step
        };
    }

    // 供求值日志与规则表显示复用的可读描述, 避免在 UI 里另写一份。
    public string DescribeCondition() => Condition;
}

public sealed class ModuleValueAdjustment
{
    internal const string ConditionBooleanValue = "布尔值";
    public bool Enabled { get; set; } = true;
    public string Condition { get; set; } = string.Empty;
    public string Field { get; set; } = string.Empty;
    public string Operation { get; set; } = "+";
    public string Value { get; set; } = "0";
    public bool IsCustom { get; set; }
    // 显式区分自定义数值赋值与布尔条件。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsCustomNumeric { get; set; }
    // 省略时沿用初次调整；最终调整在自定义之后、逻辑之前执行。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsPostAdjustment { get; set; }
    public ModuleTeammateTarget? TeammateTarget { get; set; }
    public string Formula { get; set; } = string.Empty;

    internal string EffectiveOperation => IsCustom ? "=" : Operation;
    internal bool IsConditionBoolean => string.IsNullOrWhiteSpace(Formula)
        && (IsCustom ? !IsCustomNumeric : string.Equals(Value?.Trim(), ConditionBooleanValue, StringComparison.Ordinal));

    // 调整值保留文本，以区分整数与布尔值。
    internal bool TryGetOperand(out object? value)
    {
        value = null;
        if (EffectiveOperation is not ("+" or "-" or "="))
        {
            return false;
        }

        if (EffectiveOperation == "=" && IsConditionBoolean)
        {
            value = false;
            return true;
        }

        if (int.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            value = number;
            return true;
        }

        if (EffectiveOperation == "=" && bool.TryParse(Value, out var boolean))
        {
            value = boolean;
            return true;
        }

        return false;
    }

    public ModuleValueAdjustment Clone()
    {
        return new ModuleValueAdjustment
        {
            Enabled = Enabled,
            Condition = Condition,
            Field = Field,
            Operation = Operation,
            Value = Value,
            IsCustom = IsCustom,
            IsCustomNumeric = IsCustomNumeric,
            IsPostAdjustment = IsPostAdjustment,
            TeammateTarget = TeammateTarget?.Clone(),
            Formula = Formula
        };
    }
}

