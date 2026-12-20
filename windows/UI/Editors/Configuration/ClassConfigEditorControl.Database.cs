using System.Drawing;
using System.Globalization;

namespace Core;

public sealed partial class ClassConfigEditorControl
{

    private Control BuildItemsPage()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 5, 0),
            Padding = new Padding(0)
        };
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        searchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _itemsListSearchBox.PlaceholderText = "itemId、索引或名称";
        _itemsListSearchBox.TextChanged += (_, _) => ApplyItemsListFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_itemsListSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        leftColumn.Controls.Add(searchCard, 0, 0);

        var currentListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        currentListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var currentListHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var currentListTitle = CreateCardTitle("物品列表");
        currentListTitle.AutoSize = true;
        currentListTitle.Dock = DockStyle.None;
        currentListTitle.Anchor = AnchorStyles.Left;
        currentListHeader.Controls.Add(currentListTitle, 0, 0);
        var hint = CreateFieldCaption("来自当前职业 Lua 的 itemsList。");
        hint.TextAlign = ContentAlignment.MiddleRight;
        currentListHeader.Controls.Add(hint, 1, 0);
        currentListCard.Controls.Add(currentListHeader, 0, 0);

        ConfigureGrid(_itemsListGrid, "class-config-items-list");
        _itemsListGrid.AllowUserToAddRows = false;
        _itemsListGrid.CellContentClick += HandleItemsListCellContentClick;
        _itemsListGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _itemsListGrid.Rows.Count)
            {
                UpdateItemGridIcon(_itemsListGrid.Rows[e.RowIndex]);
            }
        };
        _itemsListGrid.DataError += (_, e) => e.ThrowException = false;
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "索引",
            Width = 72,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(CreateSpellIconColumn());
        _itemsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsListGrid.Columns.Add(CreateAddToCooldownColumn());
        _itemsListGrid.Columns.Add(CreateDeleteColumn());
        currentListCard.Controls.Add(_itemsListGrid, 0, 1);
        leftColumn.Controls.Add(currentListCard, 0, 1);
        split.Controls.Add(leftColumn, 0, 0);

        var rightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(5, 0, 0, 0),
            Padding = new Padding(0)
        };
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        filterCard.Controls.Add(CreateCardTitle("筛选", 8), 0, 0);
        _itemDatabaseFilterBox.PlaceholderText = "itemId 或名称";
        _itemDatabaseFilterBox.TextChanged += (_, _) => ScheduleItemDatabaseFilter();
        filterCard.Controls.Add(new UiRoundedTextField(_itemDatabaseFilterBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        rightColumn.Controls.Add(filterCard, 0, 0);

        var databaseListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        databaseListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var databaseHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.Controls.Add(CreateCardTitle("物品数据库"), 0, 0);
        _itemDatabaseStatusLabel.Dock = DockStyle.Fill;
        _itemDatabaseStatusLabel.ForeColor = UiTheme.Muted;
        _itemDatabaseStatusLabel.BackColor = Color.Transparent;
        _itemDatabaseStatusLabel.TextAlign = ContentAlignment.MiddleRight;
        _itemDatabaseStatusLabel.Margin = new Padding(0);
        databaseHeader.Controls.Add(_itemDatabaseStatusLabel, 1, 0);
        databaseListCard.Controls.Add(databaseHeader, 0, 0);

        ConfigureGrid(_itemDatabaseGrid, "class-config-item-database");
        _itemDatabaseGrid.AllowUserToAddRows = false;
        _itemDatabaseGrid.ReadOnly = true;
        _itemDatabaseGrid.VirtualMode = true;
        _itemDatabaseGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
        _itemDatabaseGrid.RowCount = 0;
        _itemDatabaseGrid.CellValueNeeded += OnItemDatabaseCellValueNeeded;
        _itemDatabaseGrid.CellContentClick += OnItemDatabaseCellContentClick;
        _itemDatabaseGrid.Scroll += OnItemDatabaseScroll;
        _itemDatabaseGrid.Columns.Add(CreateSpellIconColumn());
        _itemDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Add",
            HeaderText = "添加至列表",
            Text = "添加至列表",
            UseColumnTextForButtonValue = true,
            Width = 134,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemDatabaseGrid.HandleCreated += (_, _) => RefreshItemDatabase();
        databaseListCard.Controls.Add(_itemDatabaseGrid, 0, 1);
        rightColumn.Controls.Add(databaseListCard, 0, 1);

        _itemDatabaseFilterTimer.Tick += async (_, _) =>
        {
            _itemDatabaseFilterTimer.Stop();
            await ApplyItemDatabaseFilterAsync();
        };

        split.Controls.Add(rightColumn, 1, 0);
        UiTheme.ConfigureResponsiveSplit(split);
        return split;
    }



    private Control BuildSpellsListPage()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var leftColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 5, 0),
            Padding = new Padding(0)
        };
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        searchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        searchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        searchCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "搜索",
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(8, 0, 0, 0)
        }, 0, 0);

        _spellsListSearchBox.PlaceholderText = "法术 ID、索引或名称";
        _spellsListSearchBox.TextChanged += (_, _) => ApplySpellsListFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_spellsListSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        leftColumn.Controls.Add(searchCard, 0, 0);

        var currentListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        currentListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        currentListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var currentListHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        currentListHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var currentListTitle = CreateCardTitle("技能列表");
        currentListTitle.AutoSize = true;
        currentListTitle.Dock = DockStyle.None;
        currentListTitle.Anchor = AnchorStyles.Left;
        currentListHeader.Controls.Add(currentListTitle, 0, 0);
        _spellsListHint.ForeColor = UiTheme.Muted;
        _spellsListHint.AutoSize = true;
        _spellsListHint.Anchor = AnchorStyles.Right;
        _spellsListHint.TextAlign = ContentAlignment.MiddleRight;
        currentListHeader.Controls.Add(_spellsListHint, 1, 0);
        currentListCard.Controls.Add(currentListHeader, 0, 0);

        ConfigureGrid(_spellsListGrid, "class-config-spells-list");
        _spellsListGrid.AllowUserToAddRows = false;
        _spellsListGrid.CellContentClick += HandleSpellsListCellContentClick;
        _spellsListGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || _synchronizingSpellGroup) return;
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _spellsListGrid.Rows.Count)
            {
                SynchronizeSpellGroup(e.RowIndex, e.ColumnIndex);
                UpdateSpellGridIcon(_spellsListGrid.Rows[e.RowIndex]);
            }
        };
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellId",
            HeaderText = "法术 ID",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "索引",
            Width = 76,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(CreateSpellIconColumn());
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellsListGrid.Columns.Add(CreateAddToCooldownColumn());
        _spellsListGrid.Columns.Add(CreateDeleteColumn());
        _spellsListGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Rank",
            HeaderText = "等级",
            ReadOnly = true,
            Width = 64,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DisplayIndex = 4
        });
        currentListCard.Controls.Add(_spellsListGrid, 0, 1);
        leftColumn.Controls.Add(currentListCard, 0, 1);
        split.Controls.Add(leftColumn, 0, 0);

        var rightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(5, 0, 0, 0),
            Padding = new Padding(0)
        };
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        filterCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        filterCard.Controls.Add(CreateCardTitle("筛选", 8), 0, 0);
        _spellDatabaseFilterBox.PlaceholderText = "spellId 或名称";
        _spellDatabaseFilterBox.TextChanged += (_, _) => ScheduleSpellDatabaseFilter();
        filterCard.Controls.Add(new UiRoundedTextField(_spellDatabaseFilterBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        rightColumn.Controls.Add(filterCard, 0, 0);

        var databaseListCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        databaseListCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        databaseListCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var databaseHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        databaseHeader.Controls.Add(CreateCardTitle("技能列表"), 0, 0);
        _spellDatabaseStatusLabel.Dock = DockStyle.Fill;
        _spellDatabaseStatusLabel.ForeColor = UiTheme.Muted;
        _spellDatabaseStatusLabel.BackColor = Color.Transparent;
        _spellDatabaseStatusLabel.TextAlign = ContentAlignment.MiddleRight;
        _spellDatabaseStatusLabel.Margin = new Padding(0);
        databaseHeader.Controls.Add(_spellDatabaseStatusLabel, 1, 0);
        databaseListCard.Controls.Add(databaseHeader, 0, 0);

        ConfigureGrid(_spellDatabaseGrid, "class-config-spell-database");
        _spellDatabaseGrid.AllowUserToAddRows = false;
        _spellDatabaseGrid.ReadOnly = true;
        _spellDatabaseGrid.VirtualMode = true;
        _spellDatabaseGrid.EditMode = DataGridViewEditMode.EditProgrammatically;
        _spellDatabaseGrid.RowCount = 0;
        _spellDatabaseGrid.CellValueNeeded += OnSpellDatabaseCellValueNeeded;
        _spellDatabaseGrid.CellContentClick += OnSpellDatabaseCellContentClick;
        _spellDatabaseGrid.Scroll += OnSpellDatabaseScroll;
        _spellDatabaseGrid.Columns.Add(CreateSpellIconColumn());
        _spellDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellId",
            HeaderText = "spellId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "名称",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Add",
            HeaderText = "添加至列表",
            Text = "添加至列表",
            UseColumnTextForButtonValue = true,
            Width = 134,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _spellDatabaseGrid.HandleCreated += (_, _) => RefreshSpellDatabase();
        databaseListCard.Controls.Add(_spellDatabaseGrid, 0, 1);
        rightColumn.Controls.Add(databaseListCard, 0, 1);

        _spellDatabaseFilterTimer.Tick += async (_, _) =>
        {
            _spellDatabaseFilterTimer.Stop();
            await ApplySpellDatabaseFilterAsync();
        };

        split.Controls.Add(rightColumn, 1, 0);
        UiTheme.ConfigureResponsiveSplit(split);
        return split;
    }

    private Label CreateCardTitle(string text, int leftPadding = 0)
        => new()
        {
            Dock = DockStyle.Fill,
            Text = text,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Bold, GraphicsUnit.Point),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            Padding = new Padding(leftPadding, 0, 0, 0)
        };



    private void ScheduleItemDatabaseFilter()
    {
        _itemDatabaseFilterTimer.Stop();
        _itemDatabaseFilterVersion++;
        CancelItemDatabaseFilter();
        if (!_itemDatabaseGrid.IsHandleCreated || IsDisposed || Disposing)
        {
            return;
        }

        if (!Catalog.IsItemDatabaseAvailable)
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.Empty, $"{Catalog.Version} 物品数据不可用，请更新数据包");
            return;
        }

        _itemDatabaseStatusLabel.Text = "正在筛选…";
        _itemDatabaseFilterTimer.Start();
    }

    private void RefreshItemDatabase()
    {
        if (IsDisposed || Disposing || !_itemDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        _itemDatabaseFilterTimer.Stop();
        _itemDatabaseFilterVersion++;
        CancelItemDatabaseFilter();
        var packageAvailable = Catalog.IsItemDatabaseAvailable;
        _itemDatabaseFilterBox.Enabled = packageAvailable;
        if (!packageAvailable)
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.Empty, $"{Catalog.Version} 物品数据不可用，请更新数据包");
            return;
        }

        if (string.IsNullOrWhiteSpace(_itemDatabaseFilterBox.Text))
        {
            var snapshot = Catalog.GetItemSuggestionsSnapshot();
            ApplyItemDatabaseResults(ItemDatabaseResultSet.FromAll(snapshot));
            return;
        }

        _itemDatabaseStatusLabel.Text = "正在筛选…";
        _ = ApplyItemDatabaseFilterAsync();
    }

    private async Task ApplyItemDatabaseFilterAsync()
    {
        if (IsDisposed || Disposing || !_itemDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        var version = _itemDatabaseFilterVersion;
        var query = _itemDatabaseFilterBox.Text.Trim();
        var snapshot = Catalog.GetItemSuggestionsSnapshot();
        var registeredNames = Catalog.GetRegisteredItemNamesSnapshot();
        if (string.IsNullOrEmpty(query))
        {
            ApplyItemDatabaseResults(ItemDatabaseResultSet.FromAll(snapshot));
            return;
        }

        var cancellation = new CancellationTokenSource();
        _itemDatabaseFilterCancellation = cancellation;
        try
        {
            var results = await Task.Run(
                () => FilterItemDatabase(snapshot, registeredNames, query, cancellation.Token),
                cancellation.Token);
            if (cancellation.IsCancellationRequested
                || version != _itemDatabaseFilterVersion
                || IsDisposed
                || Disposing)
            {
                return;
            }

            ApplyItemDatabaseResults(results);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_itemDatabaseFilterCancellation, cancellation))
            {
                _itemDatabaseFilterCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private static ItemDatabaseResultSet FilterItemDatabase(
        IReadOnlyList<ItemSuggestion> source,
        IReadOnlyDictionary<long, string> registeredNames,
        string query,
        CancellationToken cancellationToken)
    {
        var numeric = query.All(character => character is >= '0' and <= '9');
        if (numeric)
        {
            return FilterItemDatabaseByIdPrefix(source, query);
        }

        var indices = new List<int>();
        for (var index = 0; index < source.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suggestion = source[index];
            var name = string.IsNullOrWhiteSpace(suggestion.Name)
                ? registeredNames.GetValueOrDefault(suggestion.ItemId) ?? string.Empty
                : suggestion.Name;
            if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                indices.Add(index);
            }
        }

        return ItemDatabaseResultSet.FromIndices(source, indices.ToArray());
    }

    private static ItemDatabaseResultSet FilterItemDatabaseByIdPrefix(
        IReadOnlyList<ItemSuggestion> source,
        string query)
    {
        if (source.Count == 0
            || query.Length > 19
            || query[0] == '0'
            || !long.TryParse(query, NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            || prefix <= 0)
        {
            return ItemDatabaseResultSet.Empty;
        }

        var ranges = new List<ItemDatabaseRange>(19);
        long scale = 1;
        while (prefix <= long.MaxValue / scale)
        {
            var startItemId = prefix * scale;
            var intervalLength = scale - 1;
            var endItemId = intervalLength > long.MaxValue - startItemId
                ? long.MaxValue
                : startItemId + intervalLength;
            var startIndex = LowerBoundItemSuggestion(source, startItemId);
            var endIndex = UpperBoundItemSuggestion(source, endItemId);
            if (endIndex > startIndex)
            {
                ranges.Add(new ItemDatabaseRange(startIndex, endIndex - startIndex));
            }

            if (scale > long.MaxValue / 10)
            {
                break;
            }

            scale *= 10;
        }

        return ItemDatabaseResultSet.FromRanges(source, ranges.ToArray());
    }

    private static int LowerBoundItemSuggestion(IReadOnlyList<ItemSuggestion> source, long itemId)
    {
        var low = 0;
        var high = source.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (source[middle].ItemId < itemId)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static int UpperBoundItemSuggestion(IReadOnlyList<ItemSuggestion> source, long itemId)
    {
        var low = 0;
        var high = source.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (source[middle].ItemId <= itemId)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private void ApplyItemDatabaseResults(ItemDatabaseResultSet results, string? status = null)
    {
        _itemDatabaseGrid.ClearSelection();
        _itemDatabaseGrid.CurrentCell = null;
        _itemDatabaseResults = results;
        _itemDatabaseVisibleCount = Math.Min(ItemDatabasePageSize, results.Count);
        _itemDatabaseGrid.RowCount = _itemDatabaseVisibleCount;
        _itemDatabaseStatusLabel.Text = status ?? FormatItemDatabaseStatus();
        _itemDatabaseGrid.Invalidate();
    }

    private string FormatItemDatabaseStatus()
        => _itemDatabaseResults.Count == 0
            ? "匹配 0 个物品"
            : $"已显示 {_itemDatabaseVisibleCount:N0} / 共 {_itemDatabaseResults.Count:N0} 个物品";

    private void OnItemDatabaseScroll(object? sender, ScrollEventArgs e)
    {
        if (e.ScrollOrientation != ScrollOrientation.VerticalScroll
            || _expandingItemDatabaseRows
            || _itemDatabaseVisibleCount >= _itemDatabaseResults.Count
            || _itemDatabaseGrid.FirstDisplayedScrollingRowIndex < 0)
        {
            return;
        }

        var lastDisplayedRow = _itemDatabaseGrid.FirstDisplayedScrollingRowIndex
                               + _itemDatabaseGrid.DisplayedRowCount(includePartialRow: true);
        if (lastDisplayedRow < _itemDatabaseVisibleCount - 2)
        {
            return;
        }

        _expandingItemDatabaseRows = true;
        try
        {
            _itemDatabaseVisibleCount = Math.Min(
                _itemDatabaseVisibleCount + ItemDatabasePageSize,
                _itemDatabaseResults.Count);
            _itemDatabaseGrid.RowCount = _itemDatabaseVisibleCount;
            _itemDatabaseStatusLabel.Text = FormatItemDatabaseStatus();
        }
        finally
        {
            _expandingItemDatabaseRows = false;
        }
    }

    private void CancelItemDatabaseFilter()
    {
        var cancellation = _itemDatabaseFilterCancellation;
        _itemDatabaseFilterCancellation = null;
        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
    }

    private void OnItemDatabaseCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _itemDatabaseVisibleCount || e.ColumnIndex < 0)
        {
            return;
        }

        var suggestion = _itemDatabaseResults[e.RowIndex];
        var displayName = Catalog.ResolveItemSuggestionName(suggestion.ItemId, suggestion.Name)
                          ?? string.Empty;
        e.Value = _itemDatabaseGrid.Columns[e.ColumnIndex].Name switch
        {
            "Icon" => Catalog.GetItem(suggestion.ItemId),
            "ItemId" => suggestion.ItemId.ToString(CultureInfo.InvariantCulture),
            "Name" => displayName,
            "Add" => "添加至列表",
            _ => null
        };
    }

    private void OnItemDatabaseCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0
            || e.RowIndex >= _itemDatabaseVisibleCount
            || e.ColumnIndex < 0
            || _itemDatabaseGrid.Columns[e.ColumnIndex].Name != "Add")
        {
            return;
        }

        var suggestion = _itemDatabaseResults[e.RowIndex];
        var name = Catalog.ResolveItemSuggestionName(suggestion.ItemId, suggestion.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            UiContentDialog.Show(
                $"当前物品数据库缺少 itemId {suggestion.ItemId} 的名称，请更新技能/物品数据包后再添加。",
                "物品列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        AddItemsListFromDatabase(new ItemSuggestion(suggestion.ItemId, name));
    }

    private void AddItemsListFromDatabase(ItemSuggestion suggestion)
    {
        if (_currentDocument is null)
        {
            UiContentDialog.Show("请先选择一个职业文件。", "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            UiContentDialog.Show("旧版稀疏索引格式暂不支持添加物品。", "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _itemsListGrid.EndEdit();
        if (!TryValidateItemsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "物品列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackItemsList();
        if (_currentDocument.ItemsList.Any(item => item.ItemId == suggestion.ItemId))
        {
            UiContentDialog.Show(
                $"已有此物品：{suggestion.Name}（{suggestion.ItemId}）",
                "物品列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var usedIndices = _currentDocument.ItemsList
            .Select(item => item.Index)
            .Where(index => index >= 1)
            .ToHashSet();
        var nextIndex = 1;
        while (usedIndices.Contains(nextIndex))
        {
            nextIndex++;
        }

        var entry = new ClassBlocksStore.ItemsListEntry
        {
            ItemId = suggestion.ItemId,
            Index = nextIndex,
            Name = suggestion.Name
        };
        _currentDocument.ItemsList.Add(entry);
        Catalog.RegisterItem(suggestion.ItemId, suggestion.Name);

        var rowIndex = _itemsListGrid.Rows.Add(
            suggestion.ItemId.ToString(CultureInfo.InvariantCulture),
            nextIndex.ToString(CultureInfo.InvariantCulture),
            Catalog.GetItem(suggestion.ItemId)!,
            suggestion.Name);
        var row = _itemsListGrid.Rows[rowIndex];
        row.Tag = entry;
        _itemsListSearchBox.Clear();
        ApplyItemsListFilter();
        row.Selected = true;
        _itemsListGrid.CurrentCell = row.Cells["ItemId"];
        _itemsListGrid.FirstDisplayedScrollingRowIndex = rowIndex;
        MarkDirty();
    }



    private void ScheduleSpellDatabaseFilter()
    {
        _spellDatabaseFilterTimer.Stop();
        _spellDatabaseFilterVersion++;
        CancelSpellDatabaseFilter();
        if (!_spellDatabaseGrid.IsHandleCreated || IsDisposed || Disposing)
        {
            return;
        }

        if (!Catalog.IsPackageAvailable)
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.Empty, $"{Catalog.Version} 技能数据不可用，请更新数据包");
            return;
        }

        _spellDatabaseStatusLabel.Text = "正在筛选…";
        _spellDatabaseFilterTimer.Start();
    }

    private void RefreshSpellDatabase()
    {
        if (IsDisposed || Disposing || !_spellDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        _spellDatabaseFilterTimer.Stop();
        _spellDatabaseFilterVersion++;
        CancelSpellDatabaseFilter();
        var packageAvailable = Catalog.IsPackageAvailable;
        _spellDatabaseFilterBox.Enabled = packageAvailable;
        if (!packageAvailable)
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.Empty, $"{Catalog.Version} 技能数据不可用，请更新数据包");
            return;
        }

        if (string.IsNullOrWhiteSpace(_spellDatabaseFilterBox.Text))
        {
            var snapshot = Catalog.GetSuggestionsSnapshot();
            ApplySpellDatabaseResults(SpellDatabaseResultSet.FromAll(snapshot));
            return;
        }

        _spellDatabaseStatusLabel.Text = "正在筛选…";
        _ = ApplySpellDatabaseFilterAsync();
    }

    private async Task ApplySpellDatabaseFilterAsync()
    {
        if (IsDisposed || Disposing || !_spellDatabaseGrid.IsHandleCreated)
        {
            return;
        }

        var version = _spellDatabaseFilterVersion;
        var query = _spellDatabaseFilterBox.Text.Trim();
        var snapshot = Catalog.GetSuggestionsSnapshot();
        var registeredNames = Catalog.GetRegisteredSpellNamesSnapshot();
        if (string.IsNullOrEmpty(query))
        {
            ApplySpellDatabaseResults(SpellDatabaseResultSet.FromAll(snapshot));
            return;
        }

        var cancellation = new CancellationTokenSource();
        _spellDatabaseFilterCancellation = cancellation;
        try
        {
            var results = await Task.Run(
                () => SpellDatabaseQuery.Filter(snapshot, registeredNames, query, cancellation.Token),
                cancellation.Token);
            if (cancellation.IsCancellationRequested
                || version != _spellDatabaseFilterVersion
                || IsDisposed
                || Disposing)
            {
                return;
            }

            ApplySpellDatabaseResults(results);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_spellDatabaseFilterCancellation, cancellation))
            {
                _spellDatabaseFilterCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private void ApplySpellDatabaseResults(SpellDatabaseResultSet results, string? status = null)
    {
        _spellDatabaseGrid.ClearSelection();
        _spellDatabaseGrid.CurrentCell = null;
        _spellDatabaseResults = results;
        _spellDatabaseVisibleCount = Math.Min(SpellDatabasePageSize, results.Count);
        _spellDatabaseGrid.RowCount = _spellDatabaseVisibleCount;
        _spellDatabaseStatusLabel.Text = status ?? FormatSpellDatabaseStatus();
        _spellDatabaseGrid.Invalidate();
    }

    private string FormatSpellDatabaseStatus()
        => _spellDatabaseResults.Count == 0
            ? "匹配 0 个技能"
            : $"已显示 {_spellDatabaseVisibleCount:N0} / 共 {_spellDatabaseResults.Count:N0} 个技能";

    private void OnSpellDatabaseScroll(object? sender, ScrollEventArgs e)
    {
        if (e.ScrollOrientation != ScrollOrientation.VerticalScroll
            || _expandingSpellDatabaseRows
            || _spellDatabaseVisibleCount >= _spellDatabaseResults.Count
            || _spellDatabaseGrid.FirstDisplayedScrollingRowIndex < 0)
        {
            return;
        }

        var lastDisplayedRow = _spellDatabaseGrid.FirstDisplayedScrollingRowIndex
                               + _spellDatabaseGrid.DisplayedRowCount(includePartialRow: true);
        if (lastDisplayedRow < _spellDatabaseVisibleCount - 2)
        {
            return;
        }

        _expandingSpellDatabaseRows = true;
        try
        {
            _spellDatabaseVisibleCount = Math.Min(
                _spellDatabaseVisibleCount + SpellDatabasePageSize,
                _spellDatabaseResults.Count);
            _spellDatabaseGrid.RowCount = _spellDatabaseVisibleCount;
            _spellDatabaseStatusLabel.Text = FormatSpellDatabaseStatus();
        }
        finally
        {
            _expandingSpellDatabaseRows = false;
        }
    }

    private void CancelSpellDatabaseFilter()
    {
        var cancellation = _spellDatabaseFilterCancellation;
        _spellDatabaseFilterCancellation = null;
        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
    }

    private void OnSpellDatabaseCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _spellDatabaseVisibleCount || e.ColumnIndex < 0)
        {
            return;
        }

        var suggestion = _spellDatabaseResults[e.RowIndex];
        var displayName = Catalog.ResolveSuggestionName(suggestion.SpellId, suggestion.Name) ?? string.Empty;
        e.Value = _spellDatabaseGrid.Columns[e.ColumnIndex].Name switch
        {
            "Icon" => Catalog.Get(suggestion.SpellId),
            "SpellId" => suggestion.SpellId.ToString(CultureInfo.InvariantCulture),
            "Name" => displayName,
            "Add" => "添加至列表",
            _ => null
        };
    }

    private void OnSpellDatabaseCellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0
            || e.RowIndex >= _spellDatabaseVisibleCount
            || e.ColumnIndex < 0
            || _spellDatabaseGrid.Columns[e.ColumnIndex].Name != "Add")
        {
            return;
        }

        var suggestion = _spellDatabaseResults[e.RowIndex];
        var name = Catalog.ResolveSuggestionName(suggestion.SpellId, suggestion.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            UiContentDialog.Show(
                $"当前技能数据库缺少 spellId {suggestion.SpellId} 的名称，请更新技能数据包后再添加。",
                "技能列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        AddSpellFromDatabase(new SpellSuggestion(suggestion.SpellId, name));
    }



    private void AddSpellFromDatabase(SpellSuggestion suggestion)
    {
        if (_currentDocument is null)
        {
            UiContentDialog.Show("请先选择一个职业文件。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_currentDocument.IsModernFormat)
        {
            UiContentDialog.Show("旧版稀疏索引格式暂不支持添加技能。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _spellsListGrid.EndEdit();
        if (!TryValidateSpellsList(out var validationError))
        {
            UiContentDialog.Show(validationError, "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        WriteBackSpellsList();
        if (_currentDocument.SpellsList.Any(entry => entry.SpellId == suggestion.SpellId))
        {
            UiContentDialog.Show(
                $"已有此技能：{suggestion.Name}（{suggestion.SpellId}）",
                "技能列表",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var usedIndices = _currentDocument.SpellsList
            .Select(entry => entry.Index)
            .Where(index => index >= 1 && index <= MaxEditableSpellIndex)
            .ToHashSet();
        var sameNameIndices = IsForever
            ? _currentDocument.SpellsList.Where(entry => entry.Name == suggestion.Name)
                .Select(entry => entry.Index).Distinct().ToArray() : [];
        var nextIndex = sameNameIndices.Length == 1 ? sameNameIndices[0]
            : Enumerable.Range(1, MaxEditableSpellIndex).FirstOrDefault(index => !usedIndices.Contains(index));
        if (nextIndex == 0)
        {
            UiContentDialog.Show($"索引 1–{MaxEditableSpellIndex} 已全部使用，无法继续添加技能。", "技能列表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var entry = new ClassBlocksStore.SpellsListEntry
        {
            SpellId = suggestion.SpellId,
            Index = nextIndex,
            Name = suggestion.Name
        };
        _currentDocument.SpellsList.Add(entry);
        Catalog.Register(suggestion.SpellId, suggestion.Name);

        FillSpellsListGrid();
        var row = _spellsListGrid.Rows.Cast<DataGridViewRow>().Single(item => ReferenceEquals(item.Tag, entry));
        _spellsListSearchBox.Clear();
        ApplySpellsListFilter();
        row.Selected = true;
        _spellsListGrid.CurrentCell = row.Cells["SpellId"];
        _spellsListGrid.FirstDisplayedScrollingRowIndex = row.Index;

        MarkDirty();
    }

    private void OnSpellIconCatalogChanged()
        => UiEditorHelpers.RunOnUiThreadIfAlive(this, RefreshAllSpellAndItemIcons);

    private void RefreshAllSpellAndItemIcons()
    {
        RefreshSpellDatabase();
        RefreshItemDatabase();
        foreach (var grid in new[] { _spellsGrid, _spellsListGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    UpdateSpellGridIcon(row);
                }
            }

            grid.Invalidate();
        }

        foreach (var grid in new[] { _itemsGrid, _itemsListGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (!row.IsNewRow)
                {
                    UpdateItemGridIcon(row);
                }
            }

            grid.Invalidate();
        }

        _itemDatabaseGrid.Invalidate();

        foreach (var grid in new[] { _aurasGrid, _groupAurasGrid })
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                UpdateAuraGridIcon(row);
            }

            grid.Invalidate();
        }
    }

}

