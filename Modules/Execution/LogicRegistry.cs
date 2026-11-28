namespace Shigure;

public interface IClassLogic
{
    LogicDecision Run(GameState state, string? specName);
}

public sealed class LogicRegistry : IRuntimeLogic
{
    private readonly Dictionary<int, IClassLogic> _logicByClass;
    private readonly IClassLogic _defaultLogic;
    private readonly IKeymapResolver _keymap;
    private readonly ModuleStore _moduleStore;
    private readonly string? _selectedModuleId;
    private readonly IReadOnlyList<DefaultModuleSelection> _defaultModules;
    private readonly IRuntimeSoundInput? _soundInput;
    private readonly Dictionary<string, long> _sentKeyRules = new(StringComparer.Ordinal);
    private string? _triggerModuleId;
    private SoundRecognitionEvent? _pendingSound;
    private long _pendingSoundReadAt;
    private readonly RuleMatchTracker _ruleMatches;
    private readonly RuleHitDelayTracker _hitDelays;
    private readonly TimeProvider _timeProvider;

    public LogicRegistry(
        IKeymapResolver keymap,
        ModuleStore moduleStore,
        string? selectedModuleId,
        IEnumerable<KeyValuePair<int, IClassLogic>>? classLogics = null,
        IReadOnlyList<DefaultModuleSelection>? defaultModules = null,
        TimeProvider? timeProvider = null)
    {
        _keymap = keymap;
        _moduleStore = moduleStore;
        _selectedModuleId = string.IsNullOrWhiteSpace(selectedModuleId) ? null : selectedModuleId.Trim();
        _defaultModules = (defaultModules ?? []).Select((value, index) => (value, index))
            .OrderByDescending(item => item.value.Specificity).ThenByDescending(item => item.index).Select(item => item.value).ToArray();
        _defaultLogic = new DefaultClassLogic(keymap);
        _logicByClass = classLogics?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _ruleMatches = new RuleMatchTracker(_timeProvider);
        _hitDelays = new RuleHitDelayTracker(_timeProvider);
    }

    internal LogicRegistry(IKeymapResolver keymap, ModuleStore moduleStore, string? selectedModuleId,
        IReadOnlyList<DefaultModuleSelection>? defaultModules, IRuntimeSoundInput soundInput,
        TimeProvider? timeProvider = null)
        : this(keymap, moduleStore, selectedModuleId, defaultModules: defaultModules, timeProvider: timeProvider)
    {
        _soundInput = soundInput;
    }

    public bool HasPendingHitDelay => _hitDelays.HasPending;

    public void DecisionSent(LogicDecision decision)
    {
        if (decision.RateLimitKey is { } sentKey) _hitDelays.DecisionSent(sentKey);
        if (decision.SendOnce && decision.RateLimitKey is { } key)
            _sentKeyRules[key] = decision.SoundEventId;
        if (decision.SoundEventId > 0 && _pendingSound?.Id == decision.SoundEventId)
            _pendingSound = null;
    }

    public void ResetTriggers()
    {
        _sentKeyRules.Clear();
        _pendingSound = null;
        _ruleMatches.Clear();
        _hitDelays.Clear();
    }

    public void BeginSingleTrigger()
    {
        ResetTriggers();
        _triggerModuleId = null;
        _hitDelays.BeginSingleTrigger();
    }

    public LogicEvaluation Evaluate(
        int? classId,
        int? specId,
        string? specName,
        GameState state,
        bool runLogic)
    {
        using var measurement = RuntimeMetrics.Measure("rules");
        _keymap.SelectForClass(classId, specId);
        var module = FindModule(classId, specId, state);
        if (_triggerModuleId is not null && _triggerModuleId != module?.Id)
        {
            var cancelSingleTrigger = _hitDelays.IsSingleTrigger;
            ResetTriggers();
            _triggerModuleId = module?.Id;
            if (cancelSingleTrigger) return new LogicEvaluation(module?.Name, []);
        }
        if (!runLogic) ResetTriggers();
        _triggerModuleId = module?.Id;
        _soundInput?.Configure(module is null ? [] : module.ExecutionPlan!.Sounds, runLogic);
        if (_pendingSound is not null
            && _timeProvider.GetElapsedTime(_pendingSound.DetectedTimestamp ?? _pendingSoundReadAt) >= TimeSpan.FromSeconds(1))
            _pendingSound = null;
        if (_pendingSound is null && runLogic)
        {
            _pendingSound = _soundInput?.ReadEvent();
            _pendingSoundReadAt = _timeProvider.GetTimestamp();
        }
        var sound = _pendingSound;
        state.Values[ShigureConditionFields.SoundRecognition] = sound?.Name ?? string.Empty;
        state.Values["$soundEventId"] = sound?.Id ?? 0L;
        if (_soundInput?.FailureReason is { } soundFailure)
            state.Values["声音识别错误"] = soundFailure;
        else state.Values.Remove("声音识别错误");
        if (module is not null)
        {
            ModuleLogic.ResolveDynamicFields(
                module,
                state,
                _keymap.GetCurrentSpellIndices(),
                _keymap.GetCurrentItemIndices());
            var ruleMatches = new Dictionary<int, bool>();
            var ruleSoundEvents = new Dictionary<int, long>();
            // 独立检查持续命中和已有等待，前面的规则不能挡住失效取消。
            var reachable = ModuleApl.Reachable(module, state, _keymap);
            foreach (var entry in module.ExecutionPlan!.Entries)
            {
                var index = entry.Index;
                var key = entry.Key;
                var rule = entry.Rule;
                if (!rule.Enabled || !reachable.Contains(entry.LogicId) || ModuleApl.IsInvocation(rule))
                {
                    _ruleMatches.Forget(key);
                    _sentKeyRules.Remove(key);
                    _hitDelays.Forget(key);
                    continue;
                }
                if (!runLogic || rule.MatchDelayMs is not > 0
                    && !_sentKeyRules.ContainsKey(key) && !_hitDelays.Contains(key)) continue;
                if (!ModuleConditionEvaluator.TryEvaluateRule(rule, state,
                        out var matched, out _, _keymap.GetCurrentFailedSpells(),
                        _keymap.GetCurrentSpellIndices(), _keymap.GetCurrentItemIndices(),
                        _keymap.GetCurrentInsertItems(), module))
                {
                    _ruleMatches.Forget(key);
                    _sentKeyRules.Remove(key);
                    _hitDelays.Forget(key);
                    continue;
                }
                var eventId = SoundConditions.UsesSound(rule) ? sound?.Id ?? 0L : 0L;
                var tracked = _ruleMatches.Apply(key, rule.MatchDelayMs, matched, eventId);
                ruleMatches[index] = tracked.Matched;
                ruleSoundEvents[index] = tracked.SoundEventId;
                if (!tracked.Matched)
                {
                    _sentKeyRules.Remove(key);
                    _hitDelays.Forget(key);
                }
            }
            try
            {
                var decisions = runLogic
                    ? ModuleLogic.RunTracked(module, state, _keymap, _sentKeyRules, ruleMatches, ruleSoundEvents, _hitDelays, _ruleMatches)
                    : [];
                return new LogicEvaluation(module.Name, decisions, _hitDelays.HasPending);
            }
            finally
            {
                _hitDelays.EndEvaluation();
            }
        }

        if (!runLogic)
        {
            return new LogicEvaluation(null, []);
        }

        if (classId is not null && _logicByClass.TryGetValue(classId.Value, out var logic))
        {
            return new LogicEvaluation(null, [logic.Run(state, specName)]);
        }

        return new LogicEvaluation(null, [_defaultLogic.Run(state, specName)]);
    }

    public bool RequiresVolume(int? classId, int? specId, GameState state)
        => FindModule(classId, specId, state)?.ExecutionPlan?.RequiresVolume ?? false;

    private ModuleDefinition? FindModule(int? classId, int? specId, GameState state)
    {
        var partyType = state.GetInt("队伍类型");
        var heroTalent = state.GetInt("英雄天赋");
        string? defaultModuleId = null;
        foreach (var selection in _defaultModules)
            if (selection.Matches(classId, specId, partyType, heroTalent) && !string.IsNullOrWhiteSpace(selection.ModuleId))
            { defaultModuleId = selection.ModuleId; break; }

        return _moduleStore.FindRuntimeModule(
            _selectedModuleId ?? defaultModuleId,
            classId,
            specId,
            partyType,
            heroTalent);
    }
}

public sealed class DefaultClassLogic : IClassLogic
{
    private readonly IKeymapResolver _keymap;

    public DefaultClassLogic(IKeymapResolver keymap)
    {
        _keymap = keymap;
    }

    public LogicDecision Run(GameState state, string? specName)
    {
        var oneKeyAssist = state.GetInt("一键辅助");
        if (oneKeyAssist == 10)
        {
            var hotkey = _keymap.GetHotkey(0, "一键辅助");
            if (!string.IsNullOrWhiteSpace(hotkey))
            {
                return new LogicDecision(hotkey, "施放 一键辅助", EmptyInfo);
            }
        }

        return new LogicDecision(null, "C# 职业逻辑尚未迁移", EmptyInfo);
    }

    private static readonly IReadOnlyDictionary<string, object?> EmptyInfo = new Dictionary<string, object?>();
}
