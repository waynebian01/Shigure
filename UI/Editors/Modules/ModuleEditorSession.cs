namespace Shigure;

// 编辑草稿与已保存基线独立于控件布局；不持有运行时发布的模块。
internal sealed class ModuleEditorSession
{
    internal ModuleDefinition? Module { get; set; }
    internal string? Baseline { get; set; }
    internal bool HasChanges(string fingerprint) => Module is not null
        && !string.Equals(Baseline, fingerprint, StringComparison.Ordinal);
}
