namespace Shigure;

public sealed partial class ModuleEditorControl
{
    // 保存会重载模块数据；仅在仍是同一模块时恢复编辑视图。
    private sealed record EditorViewState(string AplId,
        List<(ScrollableControl Control, Point Position)> Scrolls,
        List<(DataGridView Grid, int Row, int Horizontal)> Grids,
        List<(ListView List, int Top)> Lists);

    private EditorViewState CaptureEditorView()
    {
        var scrolls = new List<(ScrollableControl, Point)>();
        var grids = new List<(DataGridView, int, int)>();
        var lists = new List<(ListView, int)>();
        Visit(this);
        return new EditorViewState(_activeAplId, scrolls, grids, lists);

        void Visit(Control control)
        {
            if (control is DataGridView grid)
                grids.Add((grid, grid.FirstDisplayedScrollingRowIndex, grid.HorizontalScrollingOffset));
            else if (control is ListView list && list.IsHandleCreated && list.View == View.Details && list.TopItem is { } top)
                lists.Add((list, top.Index));
            else if (control is ScrollableControl scroll && scroll.AutoScroll)
                scrolls.Add((scroll, scroll.AutoScrollPosition));
            foreach (Control child in control.Controls) Visit(child);
        }
    }

    private void RestoreEditorView(EditorViewState state)
    {
        if (state.AplId.Length == 0 || _subLogics.Any(logic => logic.Id == state.AplId))
            SelectApl(state.AplId);
        foreach (var (grid, row, horizontal) in state.Grids)
        {
            if (grid.IsDisposed) continue;
            if (row >= 0 && row < grid.Rows.Count && grid.Rows[row].Visible)
                grid.FirstDisplayedScrollingRowIndex = row;
            grid.HorizontalScrollingOffset = horizontal;
        }
        foreach (var (list, top) in state.Lists)
            if (!list.IsDisposed && top >= 0 && top < list.Items.Count)
                list.TopItem = list.Items[top];
        foreach (var (control, position) in state.Scrolls)
            if (!control.IsDisposed) control.AutoScrollPosition = new Point(-position.X, -position.Y);
    }
}
