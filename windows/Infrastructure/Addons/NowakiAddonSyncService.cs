using System.Security.Cryptography;

namespace Core;

/// <summary>
/// 将项目插件部署到当前版本所选游戏路径。项目目录始终是权威源。
/// </summary>
internal sealed class YonaguniAddonSyncService
{
    private readonly string _sourceRoot;
    private readonly string _addonName;
    private readonly string? _selectedExecutablePath;
    private readonly bool _deployInterfaceIcons;
    private readonly string? _interfaceIconsDirectory;
    private readonly bool _checkLegacyShingenAddon;
    private readonly string? _selectionError;

    public YonaguniAddonSyncService(
        string sourceRoot, string? selectedExecutablePath, bool deployInterfaceIcons,
        string? selectionError = null, string? interfaceIconsDirectory = null, bool checkLegacyShingenAddon = false)
    {
        _sourceRoot = Path.GetFullPath(sourceRoot);
        _addonName = Path.GetFileName(_sourceRoot);
        _selectedExecutablePath = selectedExecutablePath;
        _deployInterfaceIcons = deployInterfaceIcons;
        _interfaceIconsDirectory = interfaceIconsDirectory;
        _checkLegacyShingenAddon = checkLegacyShingenAddon;
        _selectionError = selectionError;
    }

    public string SourceRoot => _sourceRoot;

    public YonaguniAddonSyncResult SynchronizeAll()
    {
        if (!Directory.Exists(_sourceRoot))
        {
            throw new DirectoryNotFoundException($"找不到项目 {_addonName} 目录: {_sourceRoot}");
        }

        var sourcePaths = Directory.EnumerateFiles(_sourceRoot, "*", SearchOption.AllDirectories)
            .Where(path => !IsIgnoredAddonRelativePath(Path.GetRelativePath(_sourceRoot, path)))
            .ToArray();
        return SynchronizeTargets(sourcePaths, includeInterfaceIcons: true);
    }

    private static bool IsIgnoredAddonRelativePath(string relativePath)
    {
        foreach (var segment in relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (segment.Length > 0 && segment[0] == '.')
            {
                return true;
            }
        }

        return false;
    }

    private YonaguniAddonSyncResult SynchronizeTargets(
        IReadOnlyList<string> sourcePaths, bool includeInterfaceIcons = false)
    {
        var (targets, warnings) = ResolveTargetRoots();
        if (targets.Count == 0) return YonaguniAddonSyncResult.TargetNotFound(_sourceRoot, warnings);

        var results = new List<YonaguniAddonSyncTargetResult>();
        var iconsUpdated = false;
        var legacyShingenPaths = new List<string>();
        foreach (var targetRoot in targets)
        {
            var copied = new List<string>();
            var skipped = new List<string>();
            var failures = new List<YonaguniAddonSyncFailure>();
            foreach (var sourcePath in sourcePaths)
            {
                var relativePath = Path.GetRelativePath(_sourceRoot, sourcePath);
                SynchronizeCore(sourcePath, relativePath, targetRoot, copied, skipped, failures);
            }
            if (includeInterfaceIcons && _deployInterfaceIcons)
            {
                // 图标纹理按版本目录存放于 Retail/Forever 下的 Interface\Icons，部署到游戏 Interface\ICONS 而非 AddOns。
                var interfaceRoot = Path.GetDirectoryName(Path.GetDirectoryName(targetRoot))!;
                var iconSourceRoot = _interfaceIconsDirectory
                    ?? Path.Combine(Path.GetDirectoryName(_sourceRoot)!, "Interface", "ICONS");
                if (Directory.Exists(iconSourceRoot))
                {
                    var copiedBeforeIcons = copied.Count;
                    foreach (var iconSourcePath in Directory.EnumerateFiles(iconSourceRoot, "*", SearchOption.AllDirectories))
                    {
                        var relativeIconPath = Path.GetRelativePath(iconSourceRoot, iconSourcePath);
                        SynchronizeCore(iconSourcePath, Path.Combine("ICONS", relativeIconPath),
                            interfaceRoot, copied, skipped, failures, backupExisting: true);
                    }
                    iconsUpdated |= copied.Count > copiedBeforeIcons;
                }
            }
            if (_checkLegacyShingenAddon)
            {
                var addOnsRoot = Path.GetDirectoryName(targetRoot);
                if (!string.IsNullOrWhiteSpace(addOnsRoot))
                {
                    var legacyShingen = Path.Combine(addOnsRoot, "Shingen");
                    if (Directory.Exists(legacyShingen))
                    {
                        legacyShingenPaths.Add(legacyShingen);
                    }
                }
            }
            results.Add(new YonaguniAddonSyncTargetResult(targetRoot, copied, skipped, failures));
        }
        var notices = new List<string>();
        if (iconsUpdated)
        {
            notices.Add("图标纹理已更新；请完全退出并重新启动游戏，/reload 无法保证加载新纹理。");
        }
        foreach (var legacyPath in legacyShingenPaths)
        {
            notices.Add($"检测到旧版 Shingen 插件目录仍存在：{legacyPath}。为避免与合并后的 Yonaguni 同时加载导致像素条重叠，请手动删除该旧目录。");
        }
        return new YonaguniAddonSyncResult(_sourceRoot, results, null, warnings)
        {
            Notices = notices,
        };
    }

    public YonaguniAddonSyncResult SynchronizeFile(string sourcePath)
    {
        var fullSourcePath = Path.GetFullPath(sourcePath);
        var relativePath = Path.GetRelativePath(_sourceRoot, fullSourcePath);
        if (Path.IsPathRooted(relativePath)
            || relativePath.Equals("..", StringComparison.Ordinal)
            || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"待同步文件不在项目 {_addonName} 目录内: {fullSourcePath}");
        }

        if (!File.Exists(fullSourcePath))
        {
            throw new FileNotFoundException("找不到待同步的项目插件文件。", fullSourcePath);
        }

        return SynchronizeTargets([fullSourcePath]);
    }

    private (IReadOnlyList<string> Targets, IReadOnlyList<string> Warnings) ResolveTargetRoots()
    {
        if (_selectionError is not null) return ([], [_selectionError]);
        if (!GameExecutablePath.TryValidate(_selectedExecutablePath, out var selectedPath, out var error))
            return ([], [$"游戏插件同步已跳过：{error}"]);

        var addOnsDirectory = WowAddonLocator.FindAddOnsDirectoryFromProcessPath(selectedPath);
        return string.IsNullOrWhiteSpace(addOnsDirectory)
            ? ([], ["无法从所选游戏程序定位插件目录。"])
            : ([Path.Combine(addOnsDirectory, _addonName)], []);
    }

    private static void SynchronizeCore(
        string sourcePath,
        string relativePath,
        string targetRoot,
        ICollection<string> copied,
        ICollection<string> skipped,
        ICollection<YonaguniAddonSyncFailure> failures,
        bool backupExisting = false)
    {
        var reportedPath = backupExisting ? Path.Combine("Interface", relativePath) : relativePath;
        try
        {
            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("项目源文件缺失，未修改游戏文件。", sourcePath);
            }
            var targetPath = Path.Combine(targetRoot, relativePath);
            if (File.Exists(targetPath) && FilesHaveSameHash(sourcePath, targetPath))
            {
                skipped.Add(reportedPath);
                return;
            }

            var targetDirectory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            if (backupExisting)
            {
                // 第一次覆盖时保留原纹理；后续更新不得覆盖最初备份。
                var backupPath = targetPath + ".Shigure-original";
                if (File.Exists(targetPath) && !File.Exists(backupPath))
                {
                    File.Copy(targetPath, backupPath, overwrite: false);
                }
                var temporaryPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(sourcePath, temporaryPath, overwrite: false);
                    File.Move(temporaryPath, targetPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            }
            else
            {
                File.Copy(sourcePath, targetPath, overwrite: true);
            }
            copied.Add(reportedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            failures.Add(new YonaguniAddonSyncFailure(reportedPath, ex.Message));
        }
    }

    private static bool FilesHaveSameHash(string firstPath, string secondPath)
    {
        if (new FileInfo(firstPath).Length != new FileInfo(secondPath).Length) return false;
        using var first = File.OpenRead(firstPath);
        using var second = File.OpenRead(secondPath);
        var firstHash = SHA256.HashData(first);
        var secondHash = SHA256.HashData(second);
        return firstHash.AsSpan().SequenceEqual(secondHash);
    }
}

internal sealed record YonaguniAddonSyncFailure(string RelativePath, string Message);

internal sealed record YonaguniAddonSyncTargetResult(
    string TargetRoot,
    IReadOnlyList<string> CopiedFiles,
    IReadOnlyList<string> SkippedFiles,
    IReadOnlyList<YonaguniAddonSyncFailure> Failures);

internal sealed record YonaguniAddonSyncResult(
    string SourceRoot,
    IReadOnlyList<YonaguniAddonSyncTargetResult> Targets,
    string? SkippedReason,
    IReadOnlyList<string> Warnings)
{
    public IReadOnlyList<string> Notices { get; init; } = [];
    public bool TargetFound => Targets.Count > 0;
    public string? TargetRoot => TargetFound
        ? string.Join("；", Targets.Select(target => target.TargetRoot)) : null;
    public IReadOnlyList<string> CopiedFiles => Targets.SelectMany(target => target.CopiedFiles).ToArray();
    public IReadOnlyList<string> SkippedFiles => Targets.SelectMany(target => target.SkippedFiles).ToArray();
    public IReadOnlyList<YonaguniAddonSyncFailure> Failures => Targets.SelectMany(target =>
        target.Failures.Select(failure => new YonaguniAddonSyncFailure(
            $"{target.TargetRoot}: {failure.RelativePath}", failure.Message))).ToArray();

    public static YonaguniAddonSyncResult TargetNotFound(
        string sourceRoot, IReadOnlyList<string> warnings) => new(
        sourceRoot,
        [],
        "未找到可用的游戏插件目录，已跳过游戏插件同步。",
        warnings);
}
