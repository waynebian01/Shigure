namespace Shigure;

internal static class AppPaths
{
    public static string BaseDirectory => AppContext.BaseDirectory;

    // 隔离窗口走查注入临时数据目录，正式运行始终使用文档目录。
    internal static string? UserDataDirectoryOverride { get; set; }

    public static string UserDataDirectory => UserDataDirectoryOverride ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        AppInfo.AppName);
}
