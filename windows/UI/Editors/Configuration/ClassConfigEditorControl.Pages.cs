using System.Drawing;
using System.Globalization;

namespace Core;

public sealed partial class ClassConfigEditorControl
{

    private Control BuildTalentsPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var traitsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        var traitsRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _traitsSpentBox.Text = "天赋树花费 (spent，3 格)";
        _traitsSpentBox.AutoSize = true;
        _traitsSpentBox.Margin = new Padding(0, 4, 18, 4);
        UiTheme.StyleCheckBox(_traitsSpentBox, UiTheme.Surface);
        _traitsSpentBox.CheckedChanged += (_, _) => HandleTraitsOptionChanged();

        _traitsRanksBox.Text = "全部天赋点数 (ranks，每项 3 格)";
        _traitsRanksBox.AutoSize = true;
        _traitsRanksBox.Margin = new Padding(0, 4, 0, 4);
        UiTheme.StyleCheckBox(_traitsRanksBox, UiTheme.Surface);
        _traitsRanksBox.CheckedChanged += (_, _) => HandleTraitsOptionChanged();

        traitsRow.Controls.Add(_traitsSpentBox);
        traitsRow.Controls.Add(_traitsRanksBox);
        traitsPanel.Controls.Add(traitsRow, 0, 0);
        _traitsCaptionLabel = CreateFieldCaption(string.Empty);
        traitsPanel.Controls.Add(_traitsCaptionLabel, 0, 1);
        _traitsOptionsPanel = traitsPanel;
        UpdateTraitsOptionsCopy();
        panel.Controls.Add(traitsPanel, 0, 0);

        _talentsSearchBox.PlaceholderText = "搜索法术 ID 或名称";
        _talentsSearchBox.TextChanged += (_, _) => ApplyTalentsFilter();
        var talentsSearchField = new UiRoundedTextField(_talentsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 4)
        };
        panel.Controls.Add(talentsSearchField, 0, 1);
        panel.Controls.Add(CreateFieldCaption("每个天赋占用一个像素，已学习为 1，未学习为 0。"), 0, 2);

        ConfigureGrid(_talentsGrid, "class-config-talents");
        _talentsGrid.Columns.Add(CreateSpellIconColumn(43));
        _talentsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 180, fill: true));
        _talentsGrid.Columns.Add(CreateSpellTextColumn("SpellId", "法术 ID", 120));
        _talentsGrid.Columns.Add(CreateDeleteColumn());
        _talentsGrid.CellContentClick += HandleDeleteClick;
        _talentsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _talentsGrid.Rows.Count)
                UpdateSpellGridIcon(_talentsGrid.Rows[e.RowIndex]);
        };
        _talentsGrid.UserAddedRow += (_, _) => MarkDirty();
        _talentsGrid.DataError += (_, e) => e.ThrowException = false;
        panel.Controls.Add(_talentsGrid, 0, 3);
        panel.Controls.Add(BuildMoveButtons(_talentsGrid, UiTheme.Surface), 0, 4);
        return panel;
    }

    private void UpdateTraitsOptionsCopy()
    {
        if (IsForever)
        {
            _traitsSpentBox.Text = "天赋树花费 (spent，3 格)";
            _traitsRanksBox.Text = "全部天赋点数 (ranks，每项 3 格)";
            if (_traitsCaptionLabel is not null)
            {
                _traitsCaptionLabel.Text = "无限服 traits：启用后先占 1 格输出总天赋数用于定位像素；spent 占 3 格，ranks 按总天赋数×3 格输出（法术 ID 2 格 + 花费 1 格）。";
            }
        }
        else
        {
            _traitsSpentBox.Text = "天赋树花费 (spent，通用+专精 2 格)";
            _traitsRanksBox.Text = "全部天赋点数 (ranks，通用+专精每项 3 格)";
            if (_traitsCaptionLabel is not null)
            {
                _traitsCaptionLabel.Text = "正式服 traits（通用天赋 + 专精天赋，不含英雄天赋）：启用后先占 1 格输出总天赋数；spent 占 2 格（通用/专精花费）；ranks 额外占 1 格通用天赋数并按总天赋数×3 格输出（法术 ID 2 格 + 加点 1 格）。";
            }
        }
    }

    private TraitsConfig? ReadTraitsConfig()
    {
        var config = new TraitsConfig(_traitsSpentBox.Checked, _traitsRanksBox.Checked);
        return config.HasAny ? config : null;
    }

    private void HandleTraitsOptionChanged()
    {
        if (_suppressUi || _currentSpec is null) return;
        _currentSpec.Traits = ReadTraitsConfig();
        MarkDirty();
    }

    private Control BuildOverridesPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateFieldCaption("未替换或未命中时返回 0，命中目标返回对应列号 1–5；空位保留序号，名称和原始 ID 均不能重复。"), 0, 0);
        ConfigureGrid(_overridesGrid, "class-config-overrides");
        _overridesGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 180, fill: true));
        _overridesGrid.Columns.Add(CreateSpellTextColumn("OriginalId", "原始ID(0)", 120));
        for (var slot = 1; slot <= OverrideSpellLayout.TargetCount; slot++)
            _overridesGrid.Columns.Add(CreateSpellTextColumn($"Target{slot}", $"目标ID({slot})", 120));
        _overridesGrid.Columns.Add(CreateDeleteColumn());
        _overridesGrid.CellContentClick += HandleDeleteClick;
        _overridesGrid.CellValueChanged += (_, _) => MarkDirty();
        _overridesGrid.UserAddedRow += (_, _) => MarkDirty();
        _overridesGrid.DataError += (_, e) => e.ThrowException = false;
        _overridesGrid.Dock = DockStyle.Fill;
        panel.Controls.Add(_overridesGrid, 0, 1);
        return panel;
    }

    private Control BuildCurrentQueuePage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateFieldCaption("技能列队：输入技能 ID 或名称，列队中为 1。"), 0, 0);
        ConfigureGrid(_currentGrid, "class-config-current");
        _currentGrid.Columns.Add(CreateSpellTextColumn("Identifier", "技能 ID 或名称", 150, fill: true));
        _currentGrid.Columns.Add(CreateDeleteColumn());
        _currentGrid.CellContentClick += HandleDeleteClick;
        _currentGrid.CellValueChanged += (_, _) => MarkDirty();
        _currentGrid.UserAddedRow += (_, _) => MarkDirty();
        _currentGrid.DataError += (_, e) => e.ThrowException = false;
        _currentGrid.Dock = DockStyle.Fill;
        panel.Controls.Add(_currentGrid, 0, 1);
        return panel;
    }

    private Control BuildUsableSpellsPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.Controls.Add(CreateFieldCaption("技能可用：输入技能 ID 或名称，可用为 1；勾选 insufficientPower 时，能量不足也视为 1。"), 0, 0);
        ConfigureGrid(_usableGrid, "class-config-usable");
        _usableGrid.Columns.Add(CreateSpellTextColumn("Identifier", "技能 ID 或名称", 150, fill: true));
        _usableGrid.Columns.Add(CreateSpellCheckColumn("InsufficientPower", "insufficientPower", 150));
        _usableGrid.Columns.Add(CreateDeleteColumn());
        _usableGrid.CellContentClick += HandleDeleteClick;
        _usableGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_usableGrid.IsCurrentCellDirty && _usableGrid.CurrentCell is DataGridViewCheckBoxCell)
            {
                _usableGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _usableGrid.CellValueChanged += (_, _) => MarkDirty();
        _usableGrid.UserAddedRow += (_, _) => MarkDirty();
        _usableGrid.DataError += (_, e) => e.ThrowException = false;
        _usableGrid.Dock = DockStyle.Fill;
        panel.Controls.Add(_usableGrid, 0, 1);
        return panel;
    }

    private Control BuildStatesPage()
    {
        var panel = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised,
            FillColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        ConfigureGrid(_statesGrid, "class-config-states");
        _statesGrid.AllowUserToAddRows = false;
        _statesGrid.EditMode = DataGridViewEditMode.EditOnEnter;
        _statesGrid.Columns.Add(CreateSpellCheckColumn("Enabled", "启用", 64));
        _statesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Name",
            HeaderText = "状态名",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _statesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "LuaKey",
            HeaderText = "Lua 键",
            ReadOnly = true,
            Width = 200
        });
        _statesGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_statesGrid.IsCurrentCellDirty)
            {
                _statesGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _statesGrid.CellValueChanged += (_, _) => MarkDirty();
        _statesGrid.DataError += (_, e) => e.ThrowException = false;
        _statesGrid.Disposed += (_, _) => CloseStateComboDropDown();

        var hint = new Label
        {
            Dock = DockStyle.Fill,
            Text = "锚点/职业/专精为固定字段；勾选状态将作为英文布尔表写入 Lua。",
            ForeColor = UiTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 10, 0)
        };

        panel.Controls.Add(_statesGrid, 0, 0);
        panel.Controls.Add(hint, 0, 1);
        return panel;
    }



    private Control BuildAurasPage()
    {
        var panel = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.SurfaceRaised,
            FillColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        ConfigureGrid(_aurasGrid, "class-config-auras");
        _aurasGrid.Columns.Add(CreateSpellIconColumn());
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 160 });
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 110 });
        _aurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _aurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _aurasGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "IsPlayer",
            HeaderText = "玩家施放",
            Width = 90
        });
        _aurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _aurasGrid.Columns.Add(CreateDeleteColumn());
        _aurasGrid.CellContentClick += HandleDeleteClick;
        _aurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _aurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _aurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_aurasGrid.Rows[e.RowIndex]);
            }
        };
        _aurasGrid.UserAddedRow += (_, _) => MarkDirty();
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        _playerDebuffPanel = BuildPlayerDebuffPanel();
        _playerDebuffPanel.Visible = false;
        content.Controls.Add(_aurasGrid);
        content.Controls.Add(_playerDebuffPanel);
        panel.Controls.Add(content, 0, 0);
        _auraMoveButtons = BuildMoveButtons(_aurasGrid, UiTheme.Surface);
        panel.Controls.Add(_auraMoveButtons, 0, 1);
        return panel;
    }

    private Control BuildPlayerDebuffPanel()
    {
        var panel = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(8),
            Margin = Padding.Empty
        };
        for (var i = 0; i < _playerDebuffBoxes.Length; i++)
        {
            var slotLabel = PlayerDebuffLayout.SlotLabel(i + 1);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.Surface };
            row.Controls.Add(new Label
            {
                Text = slotLabel,
                AutoSize = true,
                ForeColor = UiTheme.Text,
                Margin = new Padding(4, 8, 12, 8)
            });
            CheckBox AddCheckBox(string label)
            {
                var box = new CheckBox
                {
                    Text = label,
                    AccessibleName = $"{slotLabel} {label}",
                    Margin = new Padding(4, 8, 12, 8)
                };
                UiTheme.StyleCheckBox(box, UiTheme.Surface);
                box.CheckedChanged += (_, _) => MarkDirty();
                row.Controls.Add(box);
                return box;
            }

            _playerDebuffBoxes[i] = (AddCheckBox(PlayerDebuffLayout.RemainingLabel),
                AddCheckBox(PlayerDebuffLayout.TotalLabel), AddCheckBox("是否玩家施放"));
            panel.Controls.Add(row);
        }
        panel.Controls.Add(new Label
        {
            Text = "启用剩余时间或最大时间时，自动附带输出该槽位图标顶部（两格 RGB24）。",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Margin = new Padding(4, 8, 4, 4)
        });
        return panel;
    }

    private Control BuildSpellCooldownsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var spellSearchCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 8, 12, 8)
        };
        spellSearchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        spellSearchCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        spellSearchCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        spellSearchCard.Controls.Add(new Label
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

        _spellsSearchBox.PlaceholderText = "spellId 或名称";
        _spellsSearchBox.TextChanged += (_, _) => ApplySpellsFilter();
        spellSearchCard.Controls.Add(new UiRoundedTextField(_spellsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        page.Controls.Add(spellSearchCard, 0, 0);

        var spellCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        spellCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        spellCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        spellCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var spellHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        spellHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        spellHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var spellTitle = CreateCardTitle("技能冷却");
        spellTitle.AutoSize = true;
        spellTitle.Dock = DockStyle.None;
        spellTitle.Anchor = AnchorStyles.Left;
        spellHeader.Controls.Add(spellTitle, 0, 0);
        var textureOrderHint = CreateFieldCaption(
            "显示充能时连续占 3 格：冷却 → 充能冷却 → 充能数。");
        textureOrderHint.TextAlign = ContentAlignment.MiddleRight;
        spellHeader.Controls.Add(textureOrderHint, 1, 0);
        spellCard.Controls.Add(spellHeader, 0, 0);

        ConfigureGrid(_spellsGrid, "class-config-spells");
        // 冷却技能表：图标 ×0.8，法术 ID/计数开关/强制已学/法术书中 ×0.9；名称仍为唯一 Fill。
        _spellsGrid.Columns.Add(CreateSpellIconColumn(43));
        _spellsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 160, fill: true));
        _spellsGrid.Columns.Add(CreateSpellTextColumn("SpellId", "法术 ID", 108));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("Charge", "显示充能", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("CastCount", "显示施法次数", 110));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("ShowDuration", "显示总冷却", 110));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("ForcedKnown", "强制已学", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("InSpellBook", "法术书中", 99));
        _spellsGrid.Columns.Add(CreateSpellCheckColumn("UseSpellName", "使用名称", 99));
        _spellsGrid.Columns.Add(CreateDeleteColumn());
        _spellsGrid.CellContentClick += HandleDeleteClick;
        _spellsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _spellsGrid.Rows.Count)
            {
                UpdateSpellGridIcon(_spellsGrid.Rows[e.RowIndex]);
            }
        };
        _spellsGrid.UserAddedRow += (_, _) => MarkDirty();
        _spellsGrid.DataError += (_, e) => e.ThrowException = false;
        spellCard.Controls.Add(_spellsGrid, 0, 1);
        page.Controls.Add(spellCard, 0, 1);
        page.Controls.Add(BuildMoveButtons(_spellsGrid, UiTheme.Surface), 0, 2);
        return page;
    }

    private Control BuildItemCooldownsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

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

        _itemsSearchBox.PlaceholderText = "itemId 或名称";
        _itemsSearchBox.TextChanged += (_, _) => ApplyItemsFilter();
        searchCard.Controls.Add(new UiRoundedTextField(_itemsSearchBox)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2)
        }, 1, 0);
        page.Controls.Add(searchCard, 0, 0);

        var itemCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        itemCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        itemCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        itemCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var itemHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(12, 0, 12, 0)
        };
        itemHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        itemHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var itemTitle = CreateCardTitle("物品冷却");
        itemTitle.AutoSize = true;
        itemTitle.Dock = DockStyle.None;
        itemTitle.Anchor = AnchorStyles.Left;
        itemHeader.Controls.Add(itemTitle, 0, 0);
        var itemHint = CreateFieldCaption("名称可改为业务别名；图标始终按 itemId 匹配。");
        itemHint.TextAlign = ContentAlignment.MiddleRight;
        itemHeader.Controls.Add(itemHint, 1, 0);
        itemCard.Controls.Add(itemHeader, 0, 0);

        ConfigureGrid(_itemsGrid, "class-config-items");
        _itemsGrid.CellContentClick += HandleDeleteClick;
        _itemsGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            if (e.RowIndex >= 0 && e.RowIndex < _itemsGrid.Rows.Count)
            {
                UpdateItemGridIcon(_itemsGrid.Rows[e.RowIndex]);
            }
        };
        _itemsGrid.UserAddedRow += (_, _) => MarkDirty();
        _itemsGrid.DataError += (_, e) => e.ThrowException = false;
        _itemsGrid.Columns.Add(CreateSpellIconColumn());
        _itemsGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ItemId",
            HeaderText = "itemId",
            Width = 125,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _itemsGrid.Columns.Add(CreateSpellTextColumn("Name", "名称", 160, fill: true));
        _itemsGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _itemsGrid.Columns.Add(CreateSpellCheckColumn("IsEquipped", "是否装备中", 110));
        _itemsGrid.Columns.Add(CreateDeleteColumn());
        itemCard.Controls.Add(_itemsGrid, 0, 1);
        page.Controls.Add(itemCard, 0, 1);
        return page;
    }

    private Control BuildEquippedItemsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 12, 0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = CreateCardTitle(EquippedItemLayout.Category);
        title.AutoSize = true;
        title.Dock = DockStyle.None;
        title.Anchor = AnchorStyles.Left;
        header.Controls.Add(title, 0, 0);

        _equippedItemsPixelSummary.Dock = DockStyle.Fill;
        _equippedItemsPixelSummary.ForeColor = UiTheme.Muted;
        _equippedItemsPixelSummary.BackColor = Color.Transparent;
        _equippedItemsPixelSummary.TextAlign = ContentAlignment.MiddleLeft;
        _equippedItemsPixelSummary.Padding = new Padding(12, 0, 12, 0);
        header.Controls.Add(_equippedItemsPixelSummary, 1, 0);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(0, 8, 0, 8)
        };
        var selectAllButton = UiTheme.CreateButton("全选", UiTheme.ButtonKind.Secondary);
        var clearAllButton = UiTheme.CreateButton("全部取消", UiTheme.ButtonKind.Secondary);
        selectAllButton.Margin = new Padding(0, 0, 8, 0);
        clearAllButton.Margin = Padding.Empty;
        selectAllButton.Click += (_, _) => SetAllEquippedItems(true);
        clearAllButton.Click += (_, _) => SetAllEquippedItems(false);
        actions.Controls.Add(selectAllButton);
        actions.Controls.Add(clearAllButton);
        header.Controls.Add(actions, 2, 0);
        card.Controls.Add(header, 0, 0);

        ConfigureGrid(_equippedItemsGrid, "class-config-equipped-items");
        _equippedItemsGrid.AllowUserToAddRows = false;
        _equippedItemsGrid.AllowUserToDeleteRows = false;
        _equippedItemsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_equippedItemsGrid.IsCurrentCellDirty)
            {
                _equippedItemsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _equippedItemsGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || e.RowIndex < 0 || e.RowIndex >= _equippedItemsGrid.Rows.Count)
            {
                return;
            }

            UpdateEquippedItemsPixelSummary();
            MarkDirty();
        };
        _equippedItemsGrid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            if (_equippedItemsGrid.Columns[e.ColumnIndex].Name != "EnchantInfo")
            {
                return;
            }

            var slot = e.RowIndex + 1;
            if (EquippedItemLayout.SupportsEnchantInfo(slot))
            {
                return;
            }

            e.PaintBackground(e.CellBounds, true);
            TextRenderer.DrawText(
                e.Graphics!,
                "—",
                _equippedItemsGrid.Font,
                e.CellBounds,
                UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            e.Handled = true;
        };
        _equippedItemsGrid.DataError += (_, e) => e.ThrowException = false;

        var slotColumn = new DataGridViewTextBoxColumn
        {
            Name = "Slot",
            HeaderText = "槽位",
            Width = 64,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        slotColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _equippedItemsGrid.Columns.Add(slotColumn);

        var nameColumn = CreateSpellTextColumn("SlotName", "部位", 120, fill: true);
        nameColumn.ReadOnly = true;
        _equippedItemsGrid.Columns.Add(nameColumn);
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemId", "物品ID (2格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("Cooldown", "冷却 (1格)", 92));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemType", "类型 (1格)", 92));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("ItemSubType", "子类型 (1格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("SetId", "套装ID (2格)", 104));
        _equippedItemsGrid.Columns.Add(CreateSpellCheckColumn("EnchantInfo", "临时附魔 (2格)", 114));

        card.Controls.Add(_equippedItemsGrid, 0, 1);
        page.Controls.Add(card, 0, 0);

        var hint = CreateFieldCaption(
            "物品ID / 套装ID / 临时附魔(秒) 各占 2 格 RGB24 像素；冷却占 1 格（不可使用或空槽为 255）；类型 / 子类型按 ItemType classID / subclassID 各占 1 格（空槽为 255）；临时附魔仅主手(16)/副手(17)可用。");
        hint.Dock = DockStyle.Fill;
        hint.Padding = new Padding(4, 8, 4, 2);
        page.Controls.Add(hint, 0, 1);

        return page;
    }

    private void FillEquippedItemsGrid()
    {
        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            _equippedItemsGrid.Rows.Clear();
            var slots = _currentSpec?.EquippedItems;
            for (var slot = 1; slot <= EquippedItemLayout.SlotCount; slot++)
            {
                var config = slots is not null && slots.TryGetValue(slot, out var existing)
                    ? EquippedItemLayout.Normalize(slot, existing)
                    : default;
                var rowIndex = _equippedItemsGrid.Rows.Add(
                    slot.ToString(CultureInfo.InvariantCulture),
                    EquippedItemLayout.SlotName(slot),
                    config.ItemId,
                    config.Cooldown,
                    config.ItemType,
                    config.ItemSubType,
                    config.SetId,
                    config.EnchantInfo);
                var row = _equippedItemsGrid.Rows[rowIndex];
                row.Tag = slot;
                if (!EquippedItemLayout.SupportsEnchantInfo(slot))
                {
                    row.Cells["EnchantInfo"].ReadOnly = true;
                    row.Cells["EnchantInfo"].Value = false;
                }
            }

            _equippedItemsGrid.Enabled = _currentSpec is not null;
            UpdateEquippedItemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }
    }

    private void SetAllEquippedItems(bool enabled)
    {
        if (_currentSpec is null)
        {
            return;
        }

        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            foreach (DataGridViewRow row in _equippedItemsGrid.Rows)
            {
                var slot = row.Tag is int s ? s : row.Index + 1;
                row.Cells["ItemId"].Value = enabled;
                row.Cells["Cooldown"].Value = enabled;
                row.Cells["ItemType"].Value = enabled;
                row.Cells["ItemSubType"].Value = enabled;
                row.Cells["SetId"].Value = enabled;
                row.Cells["EnchantInfo"].Value = enabled && EquippedItemLayout.SupportsEnchantInfo(slot);
            }
            UpdateEquippedItemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }

        MarkDirty();
    }

    private Dictionary<int, EquippedItemSlot> ReadEquippedItemsFromGrid()
    {
        var result = new Dictionary<int, EquippedItemSlot>();
        foreach (DataGridViewRow row in _equippedItemsGrid.Rows)
        {
            var slot = row.Tag is int s ? s : row.Index + 1;
            if (!EquippedItemLayout.IsValidSlot(slot))
            {
                continue;
            }

            var config = EquippedItemLayout.Normalize(slot, new EquippedItemSlot(
                ItemId: row.Cells["ItemId"].Value is true,
                Cooldown: row.Cells["Cooldown"].Value is true,
                ItemType: row.Cells["ItemType"].Value is true,
                ItemSubType: row.Cells["ItemSubType"].Value is true,
                SetId: row.Cells["SetId"].Value is true,
                EnchantInfo: row.Cells["EnchantInfo"].Value is true));
            if (!EquippedItemLayout.IsEmpty(config))
            {
                result[slot] = config;
            }
        }

        return result;
    }

    private int CountEnabledEquippedItemRows()
        => ReadEquippedItemsFromGrid().Count;

    private void UpdateEquippedItemsPixelSummary()
    {
        var slots = ReadEquippedItemsFromGrid();
        var pixels = EquippedItemLayout.TotalPixelCount(slots);
        _equippedItemsPixelSummary.Text = slots.Count == 0
            ? "未启用任何装备槽位"
            : $"已启用 {slots.Count} 个槽位 · 共占用 {pixels} 格像素";
    }

    private void WriteBackEquippedItems()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.EquippedItems = ReadEquippedItemsFromGrid();
    }

    private Control BuildTotemsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 12, 0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = CreateCardTitle(TotemLayout.Category);
        title.AutoSize = true;
        title.Dock = DockStyle.None;
        title.Anchor = AnchorStyles.Left;
        header.Controls.Add(title, 0, 0);

        _totemsPixelSummary.Dock = DockStyle.Fill;
        _totemsPixelSummary.ForeColor = UiTheme.Muted;
        _totemsPixelSummary.BackColor = Color.Transparent;
        _totemsPixelSummary.TextAlign = ContentAlignment.MiddleLeft;
        _totemsPixelSummary.Padding = new Padding(12, 0, 12, 0);
        header.Controls.Add(_totemsPixelSummary, 1, 0);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(0, 8, 0, 8)
        };
        var selectAllButton = UiTheme.CreateButton("全选", UiTheme.ButtonKind.Secondary);
        var clearAllButton = UiTheme.CreateButton("全部取消", UiTheme.ButtonKind.Secondary);
        selectAllButton.Margin = new Padding(0, 0, 8, 0);
        clearAllButton.Margin = Padding.Empty;
        selectAllButton.Click += (_, _) => SetAllTotems(true);
        clearAllButton.Click += (_, _) => SetAllTotems(false);
        actions.Controls.Add(selectAllButton);
        actions.Controls.Add(clearAllButton);
        header.Controls.Add(actions, 2, 0);
        card.Controls.Add(header, 0, 0);

        ConfigureGrid(_totemsGrid, "class-config-totems");
        _totemsGrid.AllowUserToAddRows = false;
        _totemsGrid.AllowUserToDeleteRows = false;
        _totemsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_totemsGrid.IsCurrentCellDirty)
            {
                _totemsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _totemsGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || e.RowIndex < 0 || e.RowIndex >= _totemsGrid.Rows.Count)
            {
                return;
            }

            UpdateTotemsPixelSummary();
            MarkDirty();
        };
        _totemsGrid.DataError += (_, e) => e.ThrowException = false;

        var slotColumn = new DataGridViewTextBoxColumn
        {
            Name = "Slot",
            HeaderText = "槽位",
            Width = 64,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        slotColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _totemsGrid.Columns.Add(slotColumn);

        var nameColumn = CreateSpellTextColumn("SlotName", "图腾槽", 120, fill: true);
        nameColumn.ReadOnly = true;
        _totemsGrid.Columns.Add(nameColumn);
        _totemsGrid.Columns.Add(CreateSpellCheckColumn("HaveTotem", "存在 (1格)", 110));
        _totemsGrid.Columns.Add(CreateSpellCheckColumn("SpellId", "法术ID (2格)", 120));
        _totemsGrid.Columns.Add(CreateSpellCheckColumn("Duration", "剩余时间 (1格)", 130));

        card.Controls.Add(_totemsGrid, 0, 1);
        page.Controls.Add(card, 0, 0);

        var hint = CreateFieldCaption(
            "每个图腾槽位（1–6）：存在占 1 格（0/1），法术ID 占 2 格 RGB24 像素，剩余时间占 1 格（秒，正式服通过 GetTotemDuration 曲线编码）。");
        hint.Dock = DockStyle.Fill;
        hint.Padding = new Padding(4, 8, 4, 2);
        page.Controls.Add(hint, 0, 1);

        return page;
    }

    private void FillTotemsGrid()
    {
        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            _totemsGrid.Rows.Clear();
            var slots = _currentSpec?.Totems;
            for (var slot = 1; slot <= TotemLayout.SlotCount; slot++)
            {
                var config = slots is not null && slots.TryGetValue(slot, out var existing)
                    ? existing
                    : default;
                var row = UiEditorHelpers.AddRowByColumnNames(_totemsGrid,
                    ("Slot", slot.ToString(CultureInfo.InvariantCulture)),
                    ("SlotName", TotemLayout.SlotLabel(slot)),
                    ("HaveTotem", config.HaveTotem),
                    ("SpellId", config.SpellId),
                    ("Duration", config.Duration));
                row.Tag = slot;
            }

            _totemsGrid.Enabled = _currentSpec is not null;
            UpdateTotemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }
    }

    private void SetAllTotems(bool enabled)
    {
        if (_currentSpec is null)
        {
            return;
        }

        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            foreach (DataGridViewRow row in _totemsGrid.Rows)
            {
                row.Cells["HaveTotem"].Value = enabled;
                row.Cells["SpellId"].Value = enabled;
                row.Cells["Duration"].Value = enabled;
            }
            UpdateTotemsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }

        MarkDirty();
    }

    private Dictionary<int, TotemSlot> ReadTotemsFromGrid()
    {
        var result = new Dictionary<int, TotemSlot>();
        foreach (DataGridViewRow row in _totemsGrid.Rows)
        {
            var slot = row.Tag is int s ? s : row.Index + 1;
            if (!TotemLayout.IsValidSlot(slot))
            {
                continue;
            }

            var config = new TotemSlot(
                HaveTotem: row.Cells["HaveTotem"].Value is true,
                SpellId: row.Cells["SpellId"].Value is true,
                Duration: row.Cells["Duration"].Value is true);
            if (!TotemLayout.IsEmpty(config))
            {
                result[slot] = config;
            }
        }

        return result;
    }

    private int CountEnabledTotemRows()
        => ReadTotemsFromGrid().Count;

    private void UpdateTotemsPixelSummary()
    {
        var slots = ReadTotemsFromGrid();
        var pixels = TotemLayout.TotalPixelCount(slots);
        _totemsPixelSummary.Text = slots.Count == 0
            ? "未启用任何图腾槽位"
            : $"已启用 {slots.Count} 个槽位 · 共占用 {pixels} 格像素";
    }

    private void WriteBackTotems()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.Totems = ReadTotemsFromGrid();
    }

    private Control BuildStatsPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(12, 0, 12, 0)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var title = CreateCardTitle(PlayerStatLayout.Category);
        title.AutoSize = true;
        title.Dock = DockStyle.None;
        title.Anchor = AnchorStyles.Left;
        header.Controls.Add(title, 0, 0);

        _statsPixelSummary.Dock = DockStyle.Fill;
        _statsPixelSummary.ForeColor = UiTheme.Muted;
        _statsPixelSummary.BackColor = Color.Transparent;
        _statsPixelSummary.TextAlign = ContentAlignment.MiddleLeft;
        _statsPixelSummary.Padding = new Padding(12, 0, 12, 0);
        header.Controls.Add(_statsPixelSummary, 1, 0);

        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = new Padding(0, 8, 0, 8)
        };
        var selectAllButton = UiTheme.CreateButton("全选", UiTheme.ButtonKind.Secondary);
        var clearAllButton = UiTheme.CreateButton("全部取消", UiTheme.ButtonKind.Secondary);
        selectAllButton.Margin = new Padding(0, 0, 8, 0);
        clearAllButton.Margin = Padding.Empty;
        selectAllButton.Click += (_, _) => SetAllStats(true);
        clearAllButton.Click += (_, _) => SetAllStats(false);
        actions.Controls.Add(selectAllButton);
        actions.Controls.Add(clearAllButton);
        header.Controls.Add(actions, 2, 0);
        card.Controls.Add(header, 0, 0);

        ConfigureGrid(_statsGrid, "class-config-stats");
        _statsGrid.AllowUserToAddRows = false;
        _statsGrid.AllowUserToDeleteRows = false;
        _statsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_statsGrid.IsCurrentCellDirty)
            {
                _statsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _statsGrid.CellValueChanged += (_, e) =>
        {
            if (_suppressUi || e.RowIndex < 0 || e.RowIndex >= _statsGrid.Rows.Count)
            {
                return;
            }

            UpdateStatsPixelSummary();
            MarkDirty();
        };
        _statsGrid.DataError += (_, e) => e.ThrowException = false;

        _statsGrid.Columns.Add(CreateSpellCheckColumn("Enabled", "启用", 72));
        var nameColumn = CreateSpellTextColumn("Label", "属性", 160, fill: true);
        nameColumn.ReadOnly = true;
        _statsGrid.Columns.Add(nameColumn);
        var keyColumn = CreateSpellTextColumn("StatKey", "字段名", 160);
        keyColumn.ReadOnly = true;
        _statsGrid.Columns.Add(keyColumn);
        var formatColumn = CreateSpellTextColumn("Format", "编码", 140);
        formatColumn.ReadOnly = true;
        _statsGrid.Columns.Add(formatColumn);

        card.Controls.Add(_statsGrid, 0, 1);
        page.Controls.Add(card, 0, 0);

        var hint = CreateFieldCaption(
            "每项属性占 2 格 RGB24 像素；百分比与攻击速度保留 2 位小数（按百分之一编码）。正式服与无限服自动按版本显示各自支持的属性。");
        hint.Dock = DockStyle.Fill;
        hint.Padding = new Padding(4, 8, 4, 2);
        page.Controls.Add(hint, 0, 1);

        return page;
    }

    private void FillStatsGrid()
    {
        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            _statsGrid.Rows.Clear();
            var enabledSet = _currentSpec?.Stats;
            foreach (var def in PlayerStatLayout.GetSupportedStats(IsForever))
            {
                var enabled = enabledSet is not null && enabledSet.Contains(def.Key);
                var formatText = def.ValueType == TimeValueEncoding.Centiseconds
                    ? (def.IsPercent ? "小数% (2格)" : "小数秒 (2格)")
                    : "整数 (2格)";
                var row = UiEditorHelpers.AddRowByColumnNames(_statsGrid,
                    ("Enabled", enabled),
                    ("Label", def.Label),
                    ("StatKey", def.Key),
                    ("Format", formatText));
                row.Tag = def.Key;
            }

            _statsGrid.Enabled = _currentSpec is not null;
            UpdateStatsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }
    }

    private void SetAllStats(bool enabled)
    {
        if (_currentSpec is null)
        {
            return;
        }

        var previousSuppress = _suppressUi;
        _suppressUi = true;
        try
        {
            foreach (DataGridViewRow row in _statsGrid.Rows)
            {
                row.Cells["Enabled"].Value = enabled;
            }
            UpdateStatsPixelSummary();
        }
        finally
        {
            _suppressUi = previousSuppress;
        }

        MarkDirty();
    }

    private HashSet<string> ReadStatsFromGrid()
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (DataGridViewRow row in _statsGrid.Rows)
        {
            if (row.Tag is string key && PlayerStatLayout.IsValidKey(key) && row.Cells["Enabled"].Value is true)
            {
                result.Add(key);
            }
        }
        return result;
    }

    private int CountEnabledStatRows()
        => ReadStatsFromGrid().Count;

    private void UpdateStatsPixelSummary()
    {
        var enabled = ReadStatsFromGrid();
        var pixels = PlayerStatLayout.TotalPixelCount(enabled, IsForever);
        _statsPixelSummary.Text = enabled.Count == 0
            ? "未启用任何属性"
            : $"已启用 {enabled.Count} 项属性 · 共占用 {pixels} 格像素";
    }

    private void WriteBackStats()
    {
        if (_currentSpec is null)
        {
            return;
        }

        _currentSpec.Stats = ReadStatsFromGrid();
    }



    private Control BuildTimelinePage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _timelineEnabledBox.Text = "启用";
        _timelineEnabledBox.AutoSize = true;
        _timelineEnabledBox.ForeColor = UiTheme.Text;
        _timelineEnabledBox.CheckedChanged += (_, _) =>
        {
            if (_suppressUi || IsForever || _currentSpec is null) return;
            _currentSpec.Timeline = _timelineEnabledBox.Checked;
            MarkDirty();
        };
        var card = CreateGroupCard("TIMELINE", _timelineEnabledBox);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        panel.Controls.Add(card, 0, 0);
        _timelineHint.Dock = DockStyle.Fill;
        _timelineHint.ForeColor = UiTheme.Muted;
        _timelineHint.TextAlign = ContentAlignment.TopLeft;
        _timelineHint.Padding = new Padding(8);
        panel.Controls.Add(_timelineHint, 0, 1);
        return panel;
    }

    private void FillTimelineEditors()
    {
        _timelineEnabledBox.Enabled = !IsForever && _currentSpec is not null;
        _timelineEnabledBox.Checked = !IsForever && _currentSpec?.Timeline == true;
        _timelineHint.Text = IsForever
            ? "时间轴仅支持正式服。"
            : "按剩余时间从短到长显示 5 个事件：技能 ID、剩余时间。\n剩余时间精确到 0.1 秒，最大显示 25.5 秒；不足 5 个事件时补零。\n启用后占用 15 格像素，关闭后释放。";
    }

    private Control BuildGroupPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var fields = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(4, 6, 4, 6),
            Margin = new Padding(0)
        };
        _groupEnabledBox.Text = "启用";
        _groupEnabledBox.ForeColor = UiTheme.Text;
        _groupEnabledBox.AutoSize = true;
        _groupEnabledBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateGroupEditorsEnabled();
            }
        };
        foreach (var box in new[] { _groupHasHealthBox, _groupHasRoleBox, _groupHasClassBox, _groupHasAssistableBox }.Concat(_groupDispelBoxes.Values))
        {
            box.Text = "启用";
            UiTheme.StyleCheckBox(box, UiTheme.SurfaceRaised);
            box.CheckedChanged += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
        }
        _groupHasHealthBox.Text = "必选";
        _groupHasRoleBox.Text = "必选";
        _groupHasAssistableBox.Text = "必选";
        _groupPixelSummary.AutoSize = false;
        _groupPixelSummary.Dock = DockStyle.Fill;
        _groupPixelSummary.ForeColor = UiTheme.Text;
        _groupPixelSummary.BackColor = UiTheme.Surface;
        _groupPixelSummary.TextAlign = ContentAlignment.MiddleRight;
        _groupPixelSummary.Margin = Padding.Empty;
        _groupPixelSummary.Padding = new Padding(0, 0, 8, 0);
        const string groupAssistableHint = "队友可协助状态（UnitCanAssist）；队友不在视野（inSight = false）时也为 false。";
        _toolTip.SetToolTip(_groupHasAssistableBox, groupAssistableHint);
        var assistableCard = CreateGroupCard("可协助", _groupHasAssistableBox);
        _toolTip.SetToolTip(assistableCard, groupAssistableHint);
        var groupCards = new List<Control>
        {
            CreateGroupCard("GROUP", _groupEnabledBox),
            CreateGroupCard("生命值(4项)", _groupHasHealthBox),
            CreateGroupCard("职责", _groupHasRoleBox),
            assistableCard
        };
        // 五种驱散各自占一张卡片，没有共用的“启用驱散”开关。
        foreach (var entry in GroupDispelCatalog.Entries)
            groupCards.Add(CreateGroupCard(entry.Name, _groupDispelBoxes[entry.ConfigName], 120));
        groupCards.Add(CreateGroupCard("职业", _groupHasClassBox));
        foreach (var card in groupCards)
        {
            fields.Controls.Add(card);
        }

        var groupHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        groupHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        groupHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, GroupCardWidth + 8));
        groupHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        groupHeader.Controls.Add(fields, 0, 0);
        groupHeader.Controls.Add(_groupPixelSummary, 1, 0);
        panel.Controls.Add(groupHeader, 0, 0);

        var debuffCard = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 1,
            Padding = new Padding(12, 6, 12, 6),
            Margin = new Padding(8, 0, 8, 6)
        };
        var debuffRows = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.SurfaceRaised,
            Margin = Padding.Empty
        };
        for (var i = 0; i < _groupDebuffBoxes.Length; i++)
        {
            var slotLabel = GroupStateLayout.DebuffSlotLabel(i + 1);
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                BackColor = UiTheme.SurfaceRaised,
                Margin = new Padding(0, 1, 0, 1)
            };
            row.Controls.Add(new Label
            {
                Text = $"队友{slotLabel}",
                AutoSize = true,
                ForeColor = UiTheme.Text,
                BackColor = UiTheme.SurfaceRaised,
                Margin = new Padding(0, 4, 12, 2)
            });

            CheckBox AddDebuffCheckBox(string label)
            {
                var box = new CheckBox
                {
                    Text = label,
                    AccessibleName = $"队友{slotLabel} {label}",
                    Margin = new Padding(4, 2, 12, 2)
                };
                UiTheme.StyleCheckBox(box, UiTheme.SurfaceRaised);
                box.CheckedChanged += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
                row.Controls.Add(box);
                return box;
            }

            _groupDebuffBoxes[i] = (
                AddDebuffCheckBox(PlayerDebuffLayout.RemainingLabel),
                AddDebuffCheckBox(PlayerDebuffLayout.TotalLabel),
                AddDebuffCheckBox(PlayerDebuffLayout.IconLabel),
                AddDebuffCheckBox("是否玩家施放"));
            debuffRows.Controls.Add(row);
        }
        debuffCard.Controls.Add(debuffRows, 0, 0);
        _toolTip.SetToolTip(debuffCard, "按原生默认顺序显示队友前 3 个减益；剩余时间/最大时间每项占 40 格，图标顶部（RGB24）占 80 格，是否玩家施放不占格。");
        panel.Controls.Add(debuffCard, 0, 1);

        ConfigureGrid(_groupAurasGrid, "class-config-group-auras");
        _groupAurasGrid.Columns.Add(CreateSpellIconColumn());
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 160 });
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 110 });
        _groupAurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _groupAurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _groupAurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _groupAurasGrid.Columns.Add(CreateDeleteColumn());
        _groupAurasGrid.CellContentClick += HandleDeleteClick;
        _groupAurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            UpdateGroupPixelSummary();
            if (e.RowIndex >= 0 && e.RowIndex < _groupAurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _groupAurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_groupAurasGrid.Rows[e.RowIndex]);
            }
        };
        _groupAurasGrid.UserAddedRow += (_, _) => { MarkDirty(); UpdateGroupPixelSummary(); };
        _groupAurasGrid.RowsRemoved += (_, _) => UpdateGroupPixelSummary();
        panel.Controls.Add(_groupAurasGrid, 0, 2);
        panel.Controls.Add(BuildMoveButtons(_groupAurasGrid, UiTheme.Surface), 0, 3);
        return panel;
    }

    private Control BuildNameplatesPage()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.Surface
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var fields = new UiThemedFlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Padding = new Padding(4, 6, 4, 6),
            Margin = new Padding(0)
        };

        _nameplateEnabledBox.Text = "强制开启";
        _nameplateEnabledBox.ForeColor = UiTheme.Text;
        _nameplateEnabledBox.AutoSize = true;
        _nameplateEnabledBox.Checked = true;
        _nameplateEnabledBox.Enabled = false;
        const string nameplateMasterHint = "姓名板固定占用第 2 行（Row 1），主开关强制开启。";
        _toolTip.SetToolTip(_nameplateEnabledBox, nameplateMasterHint);
        _nameplatePixelSummary.AutoSize = true;
        _nameplatePixelSummary.Dock = DockStyle.Fill;
        _nameplatePixelSummary.ForeColor = UiTheme.Text;
        _nameplatePixelSummary.BackColor = UiTheme.Surface;
        _nameplatePixelSummary.TextAlign = ContentAlignment.MiddleRight;
        _nameplatePixelSummary.Margin = Padding.Empty;
        _nameplatePixelSummary.Padding = new Padding(0, 0, 8, 0);

        _nameplateImprovedGarroteBox.Text = "启用";
        _nameplateImprovedGarroteBox.AutoSize = true;
        _nameplateImprovedGarroteBox.ForeColor = UiTheme.Text;
        _nameplateImprovedGarroteBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string garroteHint = "0 无锁喉 / 1 强化 / 2 普通\n仅追踪自己施放的锁喉";
        _toolTip.SetToolTip(_nameplateImprovedGarroteBox, garroteHint);
        var nameplateMasterCard = CreateGroupCard("NAMEPLATES", _nameplateEnabledBox);
        _toolTip.SetToolTip(nameplateMasterCard, nameplateMasterHint);
        fields.Controls.Add(nameplateMasterCard);
        _nameplateImprovedGarroteCard = CreateGroupCard("强化锁喉", _nameplateImprovedGarroteBox);
        _toolTip.SetToolTip(_nameplateImprovedGarroteCard, garroteHint);
        fields.Controls.Add(_nameplateImprovedGarroteCard);
        _nameplateThreatBox.Text = "启用";
        _nameplateThreatBox.AutoSize = true;
        _nameplateThreatBox.ForeColor = UiTheme.Text;
        _nameplateThreatBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string threatHint = "UnitThreatSituation(玩家, 姓名板单位)\n0 未坦克 / 1 仇恨高但未坦克 / 2 坦克但仇恨不稳 / 3 稳定坦克\n无仇恨记录按 0 处理；启用后增加 40 格像素。";
        _toolTip.SetToolTip(_nameplateThreatBox, threatHint);
        var threatCard = CreateGroupCard("仇恨值", _nameplateThreatBox);
        _toolTip.SetToolTip(threatCard, threatHint);
        fields.Controls.Add(threatCard);
        _nameplateCastSpellBox.Text = "启用";
        _nameplateCastSpellBox.AutoSize = true;
        _nameplateCastSpellBox.ForeColor = UiTheme.Text;
        _nameplateCastSpellBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string castSpellHint = "为每个敌对姓名板槽位显示原始施法或引导 spellID；启用后增加 80 格像素。";
        _toolTip.SetToolTip(_nameplateCastSpellBox, castSpellHint);
        var castSpellCard = CreateGroupCard("施法技能", _nameplateCastSpellBox);
        _toolTip.SetToolTip(castSpellCard, castSpellHint);
        fields.Controls.Add(castSpellCard);
        _nameplateCastCountdownBox.Text = "启用";
        _nameplateCastCountdownBox.AutoSize = true;
        _nameplateCastCountdownBox.ForeColor = UiTheme.Text;
        _nameplateCastCountdownBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string castCountdownHint = "普通施法或引导的剩余时间；无施法时为 0。\n单位为秒，支持一位小数，最大 25.5 秒；启用后增加 40 格像素。";
        _toolTip.SetToolTip(_nameplateCastCountdownBox, castCountdownHint);
        var castCountdownCard = CreateGroupCard(NameplateStateLayout.CastCountdownField, _nameplateCastCountdownBox);
        _toolTip.SetToolTip(castCountdownCard, castCountdownHint);
        fields.Controls.Add(castCountdownCard);
        _nameplateTargetBox.Text = "启用";
        _nameplateTargetBox.AutoSize = true;
        _nameplateTargetBox.ForeColor = UiTheme.Text;
        _nameplateTargetBox.CheckedChanged += (_, _) =>
        {
            if (!_suppressUi)
            {
                MarkDirty();
                UpdateNameplatePixelSummary();
            }
        };
        const string targetHint = "返回每个敌对姓名板槽位的目标单位编号。\n0 无目标 / 1-40 raid1-40 / 41 玩家 / 42-45 party1-4 / 46-50 boss1-5 / 51-55 arena1-5 / 56 其他单位；启用后增加 40 格像素。";
        _toolTip.SetToolTip(_nameplateTargetBox, targetHint);
        var targetCard = CreateGroupCard(NameplateStateLayout.TargetField, _nameplateTargetBox);
        _toolTip.SetToolTip(targetCard, targetHint);
        fields.Controls.Add(targetCard);

        // 与队伍页共用固定尺寸卡片；统计文字独立占据右侧，不随可见卡片数量拉伸。
        var nameplateHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        nameplateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nameplateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nameplateHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        nameplateHeader.Controls.Add(fields, 0, 0);
        nameplateHeader.Controls.Add(_nameplatePixelSummary, 1, 0);
        panel.Controls.Add(nameplateHeader, 0, 0);

        ConfigureGrid(_nameplateAurasGrid, "class-config-nameplates");
        _nameplateAurasGrid.Columns.Add(CreateSpellIconColumn());
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", Width = 220 });
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SpellId", HeaderText = "spellId", Width = 120 });
        _nameplateAurasGrid.Columns.Add(CreateSpellCheckColumn("MaxApps", "显示层数", 90));
        _nameplateAurasGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "SpellIds",
            HeaderText = "spellIds（逗号分隔）",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
        _nameplateAurasGrid.Columns.Add(CreateSpellCheckColumn("HighPrecision", "高精度", 90));
        _nameplateAurasGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "IsPlayer",
            HeaderText = "玩家施放",
            Width = 90
        });
        _nameplateAurasGrid.Columns.Add(CreateDeleteColumn());
        _nameplateAurasGrid.CellContentClick += HandleDeleteClick;
        _nameplateAurasGrid.CellValueChanged += (_, e) =>
        {
            MarkDirty();
            UpdateNameplatePixelSummary();
            if (e.RowIndex >= 0 && e.RowIndex < _nameplateAurasGrid.Rows.Count
                && e.ColumnIndex >= 0
                && _nameplateAurasGrid.Columns[e.ColumnIndex].Name is "Name" or "SpellId" or "SpellIds")
            {
                UpdateAuraGridIcon(_nameplateAurasGrid.Rows[e.RowIndex]);
            }
        };
        _nameplateAurasGrid.UserAddedRow += (_, _) => { MarkDirty(); UpdateNameplatePixelSummary(); };
        _nameplateAurasGrid.RowsRemoved += (_, _) => UpdateNameplatePixelSummary();
        panel.Controls.Add(_nameplateAurasGrid, 0, 1);
        panel.Controls.Add(BuildMoveButtons(_nameplateAurasGrid, UiTheme.Surface), 0, 2);
        return panel;
    }

    private void FillNameplateEditors()
    {
        _nameplateAurasGrid.Rows.Clear();
        _nameplateThreatBox.Checked = _currentSpec?.Nameplates?.Threat == true;
        _nameplateCastSpellBox.Checked = _currentSpec?.Nameplates?.CastSpell == true;
        _nameplateCastCountdownBox.Checked = _currentSpec?.Nameplates?.CastCountdown == true;
        _nameplateTargetBox.Checked = _currentSpec?.Nameplates?.Target == true;
        _nameplateImprovedGarroteCard.Visible = SupportsNameplateImprovedGarrote;
        _nameplateImprovedGarroteBox.Checked = SupportsNameplateImprovedGarrote
            && _currentSpec?.Nameplates?.ImprovedGarrote != false;
        _nameplateEnabledBox.Checked = true;
        _nameplateEnabledBox.Enabled = false;
        if (_currentSpec?.Nameplates is { } nameplates)
        {
            foreach (var aura in nameplates.Auras)
            {
                var icon = GetAuraIcon(aura.SpellId, aura.SpellIds, aura.Name);
                var rowIndex = _nameplateAurasGrid.Rows.Add(
                    icon!,
                    aura.Name,
                    aura.SpellId?.ToString(CultureInfo.InvariantCulture) ?? "",
                    aura.MaxApps is > 0,
                    string.Join(", ", aura.SpellIds),
                    aura.HighPrecision,
                    aura.IsPlayer,
                    "×");
                _nameplateAurasGrid.Rows[rowIndex].Cells["MaxApps"].Tag = aura.MaxApps;
            }
        }

        UpdateNameplateEditorsEnabled();
    }

    private void UpdateNameplateEditorsEnabled()
    {
        _nameplateEnabledBox.Checked = true;
        _nameplateEnabledBox.Enabled = false;
        _nameplateAurasGrid.Enabled = true;
        _nameplateAurasGrid.ReadOnly = false;
        _nameplateImprovedGarroteBox.Enabled = SupportsNameplateImprovedGarrote;
        _nameplateThreatBox.Enabled = true;
        _nameplateCastSpellBox.Enabled = true;
        _nameplateCastCountdownBox.Enabled = true;
        _nameplateTargetBox.Enabled = true;
        UpdateNameplatePixelSummary();
    }

    private void UpdateNameplatePixelSummary()
    {
        var fields = NameplateStateLayout.FixedFieldCount;
        foreach (DataGridViewRow row in _nameplateAurasGrid.Rows)
        {
            if (!row.IsNewRow
                && ((long.TryParse(row.Cells["SpellId"].Value?.ToString(), out var id) && id > 0)
                    || ParseIdList(row.Cells["SpellIds"].Value?.ToString() ?? string.Empty).Any()))
            {
                fields++;
                if (row.Cells["MaxApps"].Value is true)
                {
                    fields++;
                }
            }
        }

        if (SupportsNameplateImprovedGarrote && _nameplateImprovedGarroteBox.Checked) fields++;
        if (_nameplateThreatBox.Checked) fields++;
        if (_nameplateCastSpellBox.Checked) fields += 2;
        if (_nameplateCastCountdownBox.Checked) fields++;
        if (_nameplateTargetBox.Checked) fields++;
        var total = NameplateStateLayout.TotalPixelCount(fields);
        _nameplatePixelSummary.Text =
            $"独立姓名板行（第 2 行 / Row 1 · 强制开启）\n映射 {NameplateStateLayout.MappingFieldCount} + {NameplateStateLayout.SlotCount} × {fields} = {total} / {MainPixelLayout.MaxCapacity} 格\n固定 {NameplateStateLayout.FixedFieldCount} 格/槽：生命值/距离/战斗";
    }


    private const int GroupCardWidth = UiTheme.GroupCardFixedWidth;

    private bool SupportsNameplateImprovedGarrote
        => NameplateStateLayout.SupportsImprovedGarrote(IsForever, _currentClassId, _currentSpecId);

    private Control CreateGroupCard(string title, Control content, int width = GroupCardWidth)
    {
        var card = new UiCardPanel
        {
            AutoSize = false,
            Size = new Size(width, 88),
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(4, 0, 4, 0)
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 8F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, 0, 0);

        if (content is CheckBox checkBox)
        {
            UiTheme.StyleCheckBox(checkBox, card.FillColor);
            checkBox.Anchor = AnchorStyles.Left;
            checkBox.Margin = Padding.Empty;
        }
        else if (content is UiToggleSwitch toggle)
        {
            toggle.Anchor = AnchorStyles.Left;
            toggle.Margin = Padding.Empty;
            toggle.SizeToFit();
        }
        else if (content is NumericUpDown numeric)
        {
            numeric.Dock = DockStyle.None;
            numeric.Anchor = AnchorStyles.Left;
            numeric.Margin = Padding.Empty;
        }
        else
        {
            content.Dock = DockStyle.Fill;
            content.Margin = Padding.Empty;
        }

        card.Controls.Add(content, 0, 1);
        return card;
    }

    private Control BuildMoveButtons(DataGridView grid, Color? background = null)
        => UiEditorHelpers.BuildMoveButtons(delta => MoveSelectedRow(grid, delta), background);

    private static void ConfigureGrid(DataGridView grid, string cacheKey)
        => UiEditorHelpers.ConfigureStandardGrid(grid, cacheKey, commitCheckBox: true);

    private static DataGridViewButtonColumn CreateDeleteColumn()
        => UiEditorHelpers.CreateDeleteColumn();

    private static DataGridViewButtonColumn CreateAddToCooldownColumn()
        => new()
        {
            Name = "AddToCooldown",
            HeaderText = "",
            Text = "添加至冷却",
            UseColumnTextForButtonValue = true,
            Width = 134,
            MinimumWidth = 134,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

    private static DataGridViewTextBoxColumn CreateSpellTextColumn(
        string name,
        string headerText,
        int width,
        bool fill = false)
        => new()
        {
            Name = name,
            HeaderText = headerText,
            AutoSizeMode = fill
                ? DataGridViewAutoSizeColumnMode.Fill
                : DataGridViewAutoSizeColumnMode.None,
            Width = width,
            MinimumWidth = width,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };

    private static DataGridViewImageColumn CreateSpellIconColumn(int width = 54)
        => UiEditorHelpers.CreateSpellIconColumn(width);

    private static DataGridViewCheckBoxColumn CreateSpellCheckColumn(
        string name,
        string headerText,
        int width,
        bool fill = false)
        => new()
        {
            Name = name,
            HeaderText = headerText,
            AutoSizeMode = fill
                ? DataGridViewAutoSizeColumnMode.Fill
                : DataGridViewAutoSizeColumnMode.None,
            Width = width,
            MinimumWidth = width,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            TrueValue = true,
            FalseValue = false,
            IndeterminateValue = false,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                NullValue = false
            }
        };

    private static Label CreateFieldCaption(string text)
        => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0),
            AutoEllipsis = true
        };

}

