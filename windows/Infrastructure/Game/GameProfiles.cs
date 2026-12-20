using System.Text.Json;

namespace Core;

internal sealed record GameProfile(string AddonName, string Version, string BaseDirectory)
{
    public bool IsForever => AddonConventions.IsForeverVersion(Version);
    public bool IsRetail => !IsForever;
    public string RuntimeDirectory => Path.Combine(BaseDirectory, Version);
    public string AddonRoot => Path.Combine(BaseDirectory, AddonName);
    public string ClassDirectory => Path.Combine(AddonRoot, "class");
    public string ClassMacrosPath => Path.Combine(AddonRoot, "core", AddonConventions.GetClassMacrosFileName(IsForever));
    public string InterfaceIconsDirectory => Path.Combine(RuntimeDirectory, "Interface", "Icons");
    public string DisplayName => IsForever ? "无限服" : "正式服";
    public string ModuleDirectory => IsRetail
        ? ModuleStore.ResolveModuleDirectory()
        : ResolveForeverModuleDirectory();

    public string GetClassLuaPath(int classId)
        => Path.Combine(ClassDirectory, AddonConventions.GetClassLuaFileName(classId, IsForever));

    private static string ResolveForeverModuleDirectory()
    {
        var preferred = Path.Combine(AppPaths.UserDataDirectory, "module-Forever");
        var legacy = Path.Combine(AppPaths.UserDataDirectory, "module-Shingen");
        return !Directory.Exists(preferred) && Directory.Exists(legacy) ? legacy : preferred;
    }
}

internal sealed class GameProfiles
{
    private sealed record ProfileEntry(string Addon, string? Version);
    private sealed record ProfileFile(ProfileEntry[] Profiles);

    private readonly Dictionary<string, GameProfile> _byVersion;
    private readonly GameProfile _default;

    private GameProfiles(Dictionary<string, GameProfile> byVersion, GameProfile defaultProfile)
    {
        _byVersion = byVersion;
        _default = defaultProfile;
    }

    public GameProfile Default => _default;
    public IReadOnlyList<GameProfile> All => _byVersion.Values.ToArray();

    public GameProfile? FindByVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        if (_byVersion.TryGetValue(version.Trim(), out var profile))
        {
            return profile;
        }

        // 兼容旧缓存中以插件名记录的手动选择（Shingen -> Forever，Yonaguni -> Retail）。
        if (version.Trim().Equals("Shingen", StringComparison.OrdinalIgnoreCase))
        {
            return _byVersion.GetValueOrDefault(AddonConventions.ForeverVersion);
        }

        if (version.Trim().Equals(AddonConventions.AddonName, StringComparison.OrdinalIgnoreCase))
        {
            return _byVersion.GetValueOrDefault(AddonConventions.RetailVersion);
        }

        return null;
    }

    public static GameProfiles Load(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, "game_profiles.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("找不到游戏配置 game_profiles.json。", path);
        }

        var file = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        });
        return Create(baseDirectory, file?.Profiles ?? []);
    }

    private static GameProfiles Create(string baseDirectory, IEnumerable<ProfileEntry> entries)
    {
        var byVersion = new Dictionary<string, GameProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var addon = entry.Addon?.Trim() ?? string.Empty;
            var version = entry.Version?.Trim();
            version ??= addon.Equals("Shingen", StringComparison.OrdinalIgnoreCase)
                ? AddonConventions.ForeverVersion
                : AddonConventions.RetailVersion;
            if (version.Equals(AddonConventions.RetailVersion, StringComparison.OrdinalIgnoreCase))
            {
                version = AddonConventions.RetailVersion;
            }
            else if (version.Equals(AddonConventions.ForeverVersion, StringComparison.OrdinalIgnoreCase))
            {
                version = AddonConventions.ForeverVersion;
            }
            if (addon.Length == 0
                || addon.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || addon is "." or ".."
                || version is not (AddonConventions.RetailVersion or AddonConventions.ForeverVersion))
            {
                throw new InvalidDataException("game_profiles.json 包含无效的版本或插件名称。");
            }
            var profile = new GameProfile(addon, version, baseDirectory);
            if (byVersion.TryGetValue(version, out var existing))
            {
                // 旧配置允许同一版本按多个进程重复列出；合并完全相同的版本映射。
                if (string.Equals(existing.AddonName, addon, StringComparison.OrdinalIgnoreCase)) continue;
                throw new InvalidDataException("game_profiles.json 的同一版本不能映射到不同插件。");
            }
            byVersion.Add(version, profile);
        }
        if (byVersion.Count == 0)
        {
            throw new InvalidDataException("game_profiles.json 未配置游戏版本。");
        }
        var defaultProfile = byVersion.GetValueOrDefault(AddonConventions.RetailVersion) ?? byVersion.Values.First();
        return new GameProfiles(byVersion, defaultProfile);
    }
}

internal sealed class ActiveGameProfile(GameProfile profile, string? executablePath = null)
{
    public GameProfile Current { get; set; } = profile;
    public string? ExecutablePath { get; set; } = executablePath;
}
