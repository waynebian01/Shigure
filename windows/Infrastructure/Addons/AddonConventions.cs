using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Core;

/// <summary>
/// 集中管理统一插件 Yonaguni 的版本命名约定、文件前缀、Lua 字符串转义与通用 JSON 输出配置。
/// </summary>
internal static class AddonConventions
{
    public const string AddonName = "Yonaguni";
    public const string RetailVersion = "Retail";
    public const string ForeverVersion = "Forever";
    public const string RetailFilePrefix = "retail_";
    public const string ForeverFilePrefix = "forever_";

    public static readonly JsonSerializerOptions RelaxedJsonWriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static bool IsForeverVersion(string? version)
        => string.Equals(version, ForeverVersion, StringComparison.OrdinalIgnoreCase);

    public static string GetFilePrefix(bool isForever)
        => isForever ? ForeverFilePrefix : RetailFilePrefix;

    public static string GetClassLuaFileName(int classId, bool isForever)
        => $"{GetFilePrefix(isForever)}{ClassNames.GetConfigFileName(classId)}.lua";

    public static string GetClassMacrosFileName(bool isForever)
        => $"{GetFilePrefix(isForever)}classmacros.lua";

    public static bool TryDetectForeverFromFileName(string? filePath, out bool isForever)
    {
        var name = string.IsNullOrWhiteSpace(filePath) ? string.Empty : Path.GetFileName(filePath);
        if (name.StartsWith(ForeverFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            isForever = true;
            return true;
        }

        if (name.StartsWith(RetailFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            isForever = false;
            return true;
        }

        isForever = false;
        return false;
    }

    public static string StripVersionFilePrefix(string fileNameWithoutExtension)
    {
        if (fileNameWithoutExtension.StartsWith(ForeverFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return fileNameWithoutExtension[ForeverFilePrefix.Length..];
        }

        if (fileNameWithoutExtension.StartsWith(RetailFilePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return fileNameWithoutExtension[RetailFilePrefix.Length..];
        }

        return fileNameWithoutExtension;
    }

    public static bool IsForeverRuntimeDirectory(string? runtimeDirectory)
        => !string.IsNullOrWhiteSpace(runtimeDirectory)
           && IsForeverVersion(Path.GetFileName(
               runtimeDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

    public static bool IsForeverConfigDirectory(string? configPath)
        => !string.IsNullOrWhiteSpace(configPath)
           && IsForeverRuntimeDirectory(Path.GetDirectoryName(
               configPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

    public static string EscapeLuaString(string value, char quote = '"')
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                case '"' when quote == '"':
                    sb.Append("\\\"");
                    break;
                case '\'' when quote == '\'':
                    sb.Append("\\'");
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }

        return sb.ToString();
    }
}
