using System.Text.Json;

namespace Core;

internal static class UiCacheStore
{
    private const string CacheFolderName = "cache";
    private const string CacheFileName = "window-state.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string CacheDirectory => Path.Combine(AppPaths.UserDataDirectory, CacheFolderName);
    private static string CacheFilePath => Path.Combine(CacheDirectory, CacheFileName);

    public static UiCacheState Load()
    {
        try
        {
            if (!File.Exists(CacheFilePath))
            {
                return new UiCacheState();
            }

            var json = File.ReadAllText(CacheFilePath);
            return JsonSerializer.Deserialize<UiCacheState>(json) ?? new UiCacheState();
        }
        catch
        {
            return new UiCacheState();
        }
    }

    public static void Save(UiCacheState state)
    {
        try
        {
            Directory.CreateDirectory(CacheDirectory);
            var json = JsonSerializer.Serialize(state, JsonOptions);
            AtomicFile.WriteAllText(CacheFilePath, json, System.Text.Encoding.UTF8);
        }
        catch
        {
            // 忽略缓存写入异常，避免影响主流程。
        }
    }

    public static bool IsBoundsVisible(Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return false;
        }

        return Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds));
    }

    public static Dictionary<string, int>? LoadColumnWidths(string cacheKey)
    {
        var state = Load();
        if (state.ColumnWidths?.TryGetValue(cacheKey, out var widths) == true)
        {
            return new Dictionary<string, int>(widths, StringComparer.Ordinal);
        }

        // 兼容旧版本只保存模块逻辑编辑列宽的字段。
        if (string.Equals(cacheKey, "module-rules", StringComparison.Ordinal)
            && state.ModuleRulesGridColumns is { Count: > 0 } legacyWidths)
        {
            return new Dictionary<string, int>(legacyWidths, StringComparer.Ordinal);
        }

        return null;
    }

    public static void SaveColumnWidth(string cacheKey, string columnKey, int width)
    {
        if (string.IsNullOrWhiteSpace(cacheKey) || string.IsNullOrWhiteSpace(columnKey) || width <= 0)
        {
            return;
        }

        var state = Load();
        state.ColumnWidths ??= new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        if (!state.ColumnWidths.TryGetValue(cacheKey, out var widths))
        {
            widths = string.Equals(cacheKey, "module-rules", StringComparison.Ordinal)
                && state.ModuleRulesGridColumns is { Count: > 0 } legacyWidths
                ? new Dictionary<string, int>(legacyWidths, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);
            state.ColumnWidths[cacheKey] = widths;
        }

        widths[columnKey] = width;
        if (string.Equals(cacheKey, "module-rules", StringComparison.Ordinal))
        {
            state.ModuleRulesGridColumns ??= new Dictionary<string, int>(StringComparer.Ordinal);
            state.ModuleRulesGridColumns[columnKey] = width;
        }

        Save(state);
    }
}

internal sealed class UiCacheState
{
    public WindowLocation? MainWindowLocation { get; set; }
    public WindowBounds? MainWindowBounds { get; set; }
    public WindowBounds? HorizontalMainWindowBounds { get; set; }
    public WindowBounds? VerticalMainWindowBounds { get; set; }
    public WindowBounds? SettingsWindowBounds { get; set; }
    public WindowSize? ConditionEditorWindowSize { get; set; }
    public WindowSize? UnitEditorWindowSize { get; set; }
    public int UnitEditorLayoutVersion { get; set; }
    public WindowSize? FormulaEditorWindowSize { get; set; }
    public WindowSize? RuleTextEditorWindowSize { get; set; }
    public WindowLocation? ConditionEditorWindowLocation { get; set; }
    public WindowLocation? UnitEditorWindowLocation { get; set; }
    public WindowLocation? FormulaEditorWindowLocation { get; set; }
    public WindowLocation? RuleTextEditorWindowLocation { get; set; }
    public string? SelectedSettingsPage { get; set; }
    public int? SettingsSidebarWidth { get; set; }
    public bool? SettingsSidebarCollapsed { get; set; }
    public string? MainWindowLayout { get; set; }
    public string? CloseButtonBehavior { get; set; }
    public int MainBarSizeVersion { get; set; }
    public string? ToggleKey { get; set; }
    public string? SelectedModuleId { get; set; }
    public string? SelectedVersion { get; set; }
    public string? SelectedAddonName { get; set; }
    public string? RetailGameExecutablePath { get; set; }
    public string? ForeverGameExecutablePath { get; set; }
    public string? CaptureMethod { get; set; }
    public int? ScanIntervalMs { get; set; }
    public int? LogicIntervalMs { get; set; }
    public List<DefaultModuleSelection>? DefaultModules { get; set; }
    public Dictionary<string, int>? ModuleRulesGridColumns { get; set; }
    public Dictionary<string, Dictionary<string, int>>? ColumnWidths { get; set; }
    /// <summary>配置页左侧职业/专精树展开宽度（逻辑像素）。</summary>
    public int? ConfigSidebarWidth { get; set; }
}

internal sealed class WindowLocation
{
    public int X { get; set; }
    public int Y { get; set; }
}

internal sealed class WindowBounds
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

public sealed class DefaultModuleSelection
{
    public int? ClassId { get; set; }
    public int? SpecId { get; set; }
    public int? HeroTalent { get; set; }
    public string? PartyType { get; set; }
    public string ModuleId { get; set; } = string.Empty;

    public int Specificity =>
        Count(ClassId) + Count(SpecId) + Count(HeroTalent) + Count(PartyType);

    public bool Matches(int? classId, int? specId, int? partyType, int? heroTalent)
    {
        return MatchesOne(ClassId, classId)
            && MatchesOne(SpecId, specId)
            && MatchesOne(HeroTalent, heroTalent)
            && new ModuleMatch { PartyType = PartyType }.Matches(null, null, partyType, null);
    }

    public bool HasSameFilter(int? classId, int? specId, string? partyType, int? heroTalent)
    {
        return ClassId == classId
            && SpecId == specId
            && HeroTalent == heroTalent
            && string.Equals(
                ModuleMatch.NormalizePartyTypeValue(PartyType),
                ModuleMatch.NormalizePartyTypeValue(partyType),
                StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesOne(int? expected, int? actual)
        => expected is null || expected == actual;

    private static int Count<T>(T? value)
        => value is null ? 0 : 1;
}

internal sealed class WindowSize
{
    public int Width { get; set; }
    public int Height { get; set; }
}
