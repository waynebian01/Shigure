namespace Core;

/// <summary>
/// 从目标窗口进程定位游戏插件目录与相关文件。
/// </summary>
internal static class WowAddonLocator
{
    private const string InterfaceDirectoryName = "Interface";
    private const string AddOnsDirectoryName = "AddOns";

    /// <summary>
    /// 从所选游戏程序定位同级 Interface\AddOns。目录尚未创建时仍返回预期路径，
    /// 不向父目录回溯，以免将相邻版本部署到同一个安装根目录。
    /// </summary>
    public static string? FindAddOnsDirectoryFromProcessPath(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;

        var executableDirectory = Path.GetDirectoryName(exePath);
        return string.IsNullOrWhiteSpace(executableDirectory)
            ? null
            : Path.Combine(executableDirectory, InterfaceDirectoryName, AddOnsDirectoryName);
    }
}
