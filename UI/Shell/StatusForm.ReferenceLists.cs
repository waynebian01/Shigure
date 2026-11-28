namespace Shigure;

public sealed partial class StatusForm
{
    // 目录页没有逐帧状态更新；只保存托管行，让原生列表按可见范围取数。
    // 避免首次创建句柄、DPI 布局和筛选时逐条插入上千个原生条目。
    private Action<ListViewItem[]> CreateReferenceListUpdater(ListView list)
    {
        ListViewItem[] rows = [];
        list.VirtualMode = true;
        list.RetrieveVirtualItem += (_, e) => e.Item = rows[e.ItemIndex];
        list.SearchForVirtualItem += (_, e) =>
        {
            if (rows.Length == 0 || string.IsNullOrEmpty(e.Text)) return;
            var direction = e.Direction == SearchDirectionHint.Up ? -1 : 1;
            var start = Math.Clamp(e.StartIndex, 0, rows.Length - 1);
            for (var offset = 0; offset < rows.Length; offset++)
            {
                var index = (start + direction * offset + rows.Length) % rows.Length;
                if (rows[index].Text.StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase))
                {
                    e.Index = index;
                    break;
                }
            }
        };
        list.Disposed += (_, _) => _listCounts.Remove(list);
        return replacement =>
        {
            list.BeginUpdate();
            try
            {
                list.SelectedIndices.Clear();
                list.VirtualListSize = 0;
                rows = replacement;
                list.VirtualListSize = rows.Length;
            }
            finally { list.EndUpdate(); }
            if (_listCounts.TryGetValue(list, out var label)) label.Text = $"{rows.Length} 项";
            UiTheme.FitListViewColumns(list);
            list.Invalidate();
        };
    }
}
