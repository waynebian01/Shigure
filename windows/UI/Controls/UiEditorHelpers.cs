namespace Core;

/// <summary>
/// 配置、宏与模块编辑器共享的 UI 表格、底栏状态、行重排与跨线程调度辅助。
/// </summary>
internal static class UiEditorHelpers
{
    public static void RunOnUiThreadIfAlive(Control control, Action action)
    {
        if (control.IsDisposed || control.Disposing)
        {
            return;
        }

        if (control.InvokeRequired)
        {
            try
            {
                control.BeginInvoke(() =>
                {
                    if (!control.IsDisposed && !control.Disposing)
                    {
                        action();
                    }
                });
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }

            return;
        }

        action();
    }

    public static void ConfigureStandardGrid(DataGridView grid, string cacheKey, bool commitCheckBox = false)
    {
        UiTheme.StyleDataGridView(grid);
        UiTheme.CacheDataGridViewColumnWidths(grid, cacheKey);
        grid.AllowUserToAddRows = true;
        grid.AllowUserToDeleteRows = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        if (commitCheckBox)
        {
            grid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (grid.IsCurrentCellDirty && grid.CurrentCell is DataGridViewCheckBoxCell)
                {
                    grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            };
        }
    }

    public static DataGridViewButtonColumn CreateDeleteColumn()
        => new()
        {
            Name = "Delete",
            HeaderText = "",
            Text = "×",
            UseColumnTextForButtonValue = true,
            Width = 44,
            MinimumWidth = 44,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None
        };

    public static DataGridViewImageColumn CreateSpellIconColumn(int width = 54)
        => new()
        {
            Name = "Icon",
            HeaderText = "图标",
            Width = width,
            MinimumWidth = width,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            ImageLayout = DataGridViewImageCellLayout.Zoom,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = null,
                BackColor = UiTheme.SurfaceRaised
            }
        };

    public static Control BuildMoveButtons(Action<int> moveAction, Color? background = null)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = background ?? UiTheme.SurfaceRaised
        };
        var up = UiTheme.CreateButton("▲", UiTheme.Field, UiTheme.Text);
        var down = UiTheme.CreateButton("▼", UiTheme.Field, UiTheme.Text);
        UiTheme.StyleActionButton(up, 48);
        UiTheme.StyleActionButton(down, 48);
        up.Margin = new Padding(0, 4, 8, 4);
        down.Margin = new Padding(0, 4, 0, 4);
        up.Click += (_, _) => moveAction(-1);
        down.Click += (_, _) => moveAction(1);
        bar.Controls.Add(up);
        bar.Controls.Add(down);
        return bar;
    }

    public static bool TryMoveSelectedRow(DataGridView grid, int delta)
    {
        if (grid.CurrentRow is null || grid.CurrentRow.IsNewRow)
        {
            return false;
        }

        var index = grid.CurrentRow.Index;
        var target = index + delta;
        while (target >= 0 && target < grid.Rows.Count && !grid.Rows[target].IsNewRow && !grid.Rows[target].Visible)
        {
            target += delta;
        }

        if (target < 0 || target >= grid.Rows.Count || grid.Rows[target].IsNewRow)
        {
            return false;
        }

        var values = new object[grid.Columns.Count];
        var tags = new object?[grid.Columns.Count];
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            var cell = grid.Rows[index].Cells[i];
            values[i] = cell.Value ?? (cell is DataGridViewCheckBoxCell ? false : DBNull.Value);
            tags[i] = cell.Tag;
        }

        grid.Rows.RemoveAt(index);
        grid.Rows.Insert(target, values);
        for (var i = 0; i < grid.Columns.Count; i++)
        {
            grid.Rows[target].Cells[i].Tag = tags[i];
        }

        grid.ClearSelection();
        grid.Rows[target].Selected = true;
        grid.CurrentCell = grid.Rows[target].Cells[0];
        return true;
    }

    public static void SyncFooterStatusPill(
        UiStatusPill statusPill,
        bool dirty,
        string statusText,
        string notReadyLabel = "未就绪",
        bool checkLegacyText = false)
    {
        if (dirty || statusText.Contains("未保存", StringComparison.Ordinal))
        {
            statusPill.UpdateState("未保存修改", StatusPillTone.Warning);
        }
        else if (statusText.Contains("失败", StringComparison.Ordinal))
        {
            statusPill.UpdateState("同步/保存异常", StatusPillTone.Danger);
        }
        else if (statusText.Contains("已保存", StringComparison.Ordinal))
        {
            statusPill.UpdateState("已保存", StatusPillTone.Success);
        }
        else if (statusText.Contains("正在", StringComparison.Ordinal))
        {
            statusPill.UpdateState("同步中…", StatusPillTone.Info);
        }
        else if ((checkLegacyText && statusText.Contains("旧版", StringComparison.Ordinal))
                 || statusText.Contains("未找到", StringComparison.Ordinal))
        {
            statusPill.UpdateState(notReadyLabel, StatusPillTone.Warning);
        }
        else
        {
            statusPill.UpdateState("可编辑", StatusPillTone.Accent);
        }
    }

    public static bool ConfirmDiscardUnsaved(string title)
        => UiContentDialog.Show("当前修改尚未保存，确定丢弃吗？", title, MessageBoxButtons.YesNo, MessageBoxIcon.Question)
           == DialogResult.Yes;

    /// <summary>
    /// 按列名安全添加行，避免位置参数 Rows.Add(...) 因列顺序变更而错列。
    /// </summary>
    public static DataGridViewRow AddRowByColumnNames(
        DataGridView grid,
        params (string ColumnName, object? Value)[] cells)
    {
        var rowIndex = grid.Rows.Add();
        var row = grid.Rows[rowIndex];
        for (var i = 0; i < cells.Length; i++)
        {
            row.Cells[cells[i].ColumnName].Value = cells[i].Value;
        }

        return row;
    }
}
