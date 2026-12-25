using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace Core;

public sealed partial class StatusForm
{
    private static Panel CreatePageHost()
    {
        return new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
    }

    private TableLayoutPanel BuildSection(
        string title,
        Control content,
        string subtitle,
        ListView? countListView = null,
        bool scaleHeader = false)
    {
        var section = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0)
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 28) : 28));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 22) : 22));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, scaleHeader ? UiTheme.Scale(this, 72) : 52));
        heading.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text,
            Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        }, 0, 0);
        countListView ??= content as ListView;
        if (countListView is { } listView)
        {
            var countLabel = new Label
            {
                Text = "0 项",
                Dock = DockStyle.Fill,
                ForeColor = UiTheme.Accent,
                BackColor = UiTheme.AccentSoft,
                Font = UiTheme.CreateMonoFont(8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(4, 2, 0, 2)
            };
            UiTheme.ApplyControlRoundedRegion(countLabel, UiTheme.ControlCornerRadius);
            _listCounts[listView] = countLabel;
            heading.Controls.Add(countLabel, 1, 0);
        }
        section.Controls.Add(heading, 0, 0);
        section.Controls.Add(new Label
        {
            Text = subtitle,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        }, 0, 1);

        content.Dock = DockStyle.Fill;
        content.Margin = new Padding(0, 8, 0, 0);
        section.Controls.Add(content, 0, 2);
        return section;
    }

    private static void SyncCenteredContentLayout(
        Panel scrollHost,
        Control content,
        int contentWidth,
        int? contentHeight = null)
    {
        var viewWidth = Math.Max(1, scrollHost.ClientSize.Width);
        var targetWidth = Math.Min(contentWidth, viewWidth);
        if (content.Width != targetWidth)
        {
            content.Width = targetWidth;
        }

        if (contentHeight is { } height && content.Height != height)
        {
            content.Height = height;
        }

        var left = viewWidth > targetWidth
            ? (viewWidth - targetWidth) / 2
            : 0;
        if (content.Left != left)
        {
            content.Left = left;
        }

        if (content.Top != 0)
        {
            content.Top = 0;
        }

        if (scrollHost.AutoScrollMinSize != Size.Empty)
        {
            scrollHost.AutoScrollMinSize = Size.Empty;
        }
    }

    private Control BuildFullWidthSectionPage(
        string title,
        Control content,
        string subtitle,
        ListView? countListView = null,
        bool scaleHeader = false)
    {
        return BuildSection(title, content, subtitle, countListView, scaleHeader);
    }

    private Control BuildFixedWidthSectionPage(
        string title,
        Control content,
        string subtitle,
        ListView? countListView = null,
        int? contentWidth = null,
        bool scaleHeader = false)
    {
        var pageWidth = contentWidth ?? SettingsContentWidth;
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };

        var section = BuildSection(title, content, subtitle, countListView, scaleHeader);
        section.Dock = DockStyle.None;
        section.Location = Point.Empty;
        section.Width = pageWidth;

        void SyncScrollLayout()
        {
            var viewHeight = scrollHost.ClientSize.Height;
            var height = Math.Max(200, viewHeight);
            SyncCenteredContentLayout(scrollHost, section, pageWidth, height);
        }

        scrollHost.Controls.Add(section);
        scrollHost.Resize += (_, _) => SyncScrollLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncScrollLayout);
        SyncScrollLayout();
        return scrollHost;
    }

    private Control BuildStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var categories = ClassStateCatalog.TopCategories
            .Where(c => !IsLiveUnitCategory(c))
            .Select(ClassStateCatalog.GetCategoryDisplayName)
            .Concat(new[] { "模块", NameplateStateLayout.MappingClassification })
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var filterEntries = new (string Filter, string Title, float Weight)[1 + categories.Length];
        filterEntries[0] = (string.Empty, "全部", 2.4F);
        for (var i = 0; i < categories.Length; i++)
        {
            var title = categories[i];
            filterEntries[i + 1] = (title, title, title.Length >= 4 ? 4.0F : title.Length >= 3 ? 3.2F : 2.4F);
        }

        var totalWeight = filterEntries.Sum(entry => entry.Weight);
        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectStateFilter(string filter)
        {
            _selectedStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (Visible && _selectedPage == SettingsPage.Status && _lastSnapshot is { } snapshot)
            {
                UpdateStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, entry.Weight * 100F / totalWeight));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(2, 0, 2, 0) };
            tab.Click += (_, _) => SelectStateFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }

        SelectStateFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_stateList, 0, 1);
        return BuildFixedWidthSectionPage("状态", content, "基础字段与当前模块", _stateList);
    }

    private Control BuildUnitsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, float Weight)[1 + LiveUnitCategories.Length];
        filterEntries[0] = (string.Empty, "全部", 2.4F);
        for (var i = 0; i < LiveUnitCategories.Length; i++)
        {
            var category = LiveUnitCategories[i];
            var title = ClassStateCatalog.GetCategoryDisplayName(category);
            filterEntries[i + 1] = (category, title, title.Length >= 3 ? 3.0F : 2.4F);
        }

        var totalWeight = filterEntries.Sum(entry => entry.Weight);
        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectUnitFilter(string filter)
        {
            _selectedUnitStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateUnitStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, entry.Weight * 100F / totalWeight));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(2, 0, 2, 0) };
            tab.Click += (_, _) => SelectUnitFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }

        SelectUnitFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_unitStateList, 0, 1);
        return BuildFixedWidthSectionPage("单位", content, "目标、焦点、鼠标、宠物与首领 1–5 实时状态", _unitStateList);
    }

    private Control BuildSkillsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, int Width)[]
        {
            (string.Empty, "全部", 88),
            (LiveSkillQueueCategory, LiveSkillQueueCategory, 112),
            (OverrideSpellLayout.Category, OverrideSpellLayout.Category, 96)
        };

        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length + 1,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectSkillFilter(string filter)
        {
            _selectedSkillStateFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateSkillStateList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, entry.Width));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(0, 0, 6, 0) };
            tab.Click += (_, _) => SelectSkillFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        SelectSkillFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_skillStateList, 0, 1);
        return BuildFixedWidthSectionPage("技能", content, "列队技能与替换技实时状态", _skillStateList);
    }

    private Control BuildTalentsStatePage()
    {
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var filterEntries = new (string Filter, string Title, int Width)[]
        {
            (string.Empty, "全部", 88),
            ("已点", "已点", 88),
            ("天赋树", "天赋树", 96)
        };

        var filterBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            ColumnCount = filterEntries.Length + 1,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        filterBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var tabs = new UiPillTab[filterEntries.Length];
        void SelectTalentFilter(string filter)
        {
            _selectedTalentFilter = filter;
            for (var i = 0; i < tabs.Length; i++)
            {
                tabs[i].Selected = string.Equals(filterEntries[i].Filter, filter, StringComparison.Ordinal);
            }

            if (_lastSnapshot is { } snapshot)
            {
                UpdateTalentList(snapshot);
            }
        }

        for (var i = 0; i < filterEntries.Length; i++)
        {
            var entry = filterEntries[i];
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, entry.Width));
            var tab = new UiPillTab(entry.Title) { Margin = new Padding(0, 0, 6, 0) };
            tab.Click += (_, _) => SelectTalentFilter(entry.Filter);
            tabs[i] = tab;
            filterBar.Controls.Add(tab, i, 0);
        }
        filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        SelectTalentFilter(string.Empty);
        content.Controls.Add(filterBar, 0, 0);
        content.Controls.Add(_talentList, 0, 1);
        return BuildFixedWidthSectionPage("天赋", content, "天赋树花费与各天赋点数", _talentList);
    }

    private Control BuildLogPage()
    {
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };

        var card = new UiCardPanel
        {
            Dock = DockStyle.None,
            Location = Point.Empty,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0),
            Width = SettingsContentWidth
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        var copyButton = UiTheme.CreateButton("复制全部", UiTheme.ButtonKind.Secondary);
        UiTheme.StyleActionButton(copyButton, 108);
        copyButton.Margin = new Padding(0, 0, 8, 6);
        copyButton.Click += (_, _) =>
        {
            FlushLogDisplay();
            if (!string.IsNullOrEmpty(_logTextBox.Text))
            {
                Clipboard.SetText(_logTextBox.Text);
                ShowToast("已复制全部日志到剪贴板", UiToastKind.Success);
            }
            else
            {
                ShowToast("当前没有可复制的日志", UiToastKind.Info);
            }
        };
        var clearButton = UiTheme.CreateButton("清空显示", UiTheme.ButtonKind.Danger);
        UiTheme.StyleActionButton(clearButton, 108);
        clearButton.Margin = new Padding(0, 0, 18, 6);
        clearButton.Click += (_, _) =>
        {
            _logLines.Clear();
            _pendingLogLines.Clear();
            _logChars = 0;
            _logTextBoxNeedsFullSync = false;
            _logTextBox.Clear();
            ShowToast("已清空日志显示", UiToastKind.Info);
        };
        var autoScroll = new UiToggleSwitch
        {
            Text = "自动滚动",
            Checked = true,
            Margin = new Padding(0, 2, 0, 0)
        };
        autoScroll.SizeToFit();
        autoScroll.CheckedChanged += (_, _) => _autoScrollLog = autoScroll.Checked;
        toolbar.Controls.Add(copyButton);
        toolbar.Controls.Add(clearButton);
        toolbar.Controls.Add(autoScroll);
        card.Controls.Add(toolbar, 0, 0);
        _logTextBox.Dock = DockStyle.Fill;
        _logTextBox.Margin = new Padding(0);
        card.Controls.Add(_logTextBox, 0, 1);

        void SyncScrollLayout()
        {
            var viewHeight = scrollHost.ClientSize.Height;
            var height = Math.Max(200, viewHeight);
            SyncCenteredContentLayout(scrollHost, card, SettingsContentWidth, height);
        }

        scrollHost.Controls.Add(card);
        scrollHost.Resize += (_, _) => SyncScrollLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncScrollLayout);
        SyncScrollLayout();
        return scrollHost;
    }


    /// <summary>
    /// 首领页首次点开时再构建（避免启动/进设置就创建大量控件）。
    /// </summary>
    private Control CreateLazyBossNumbersPage()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
        string? builtVersion = null;
        host.VisibleChanged += (_, _) =>
        {
            var version = _resolveProfile().Version;
            if (!host.Visible || builtVersion == version || host.IsDisposed)
            {
                return;
            }

            builtVersion = version;
            host.SuspendLayout();
            try
            {
                foreach (Control previous in host.Controls.Cast<Control>().ToArray())
                {
                    // 先释放虚拟行，再销毁父控件句柄，避免版本切换时逐项清理。
                    foreach (var list in previous.Controls.Find("boss-numbers-list", true).OfType<ListView>())
                        if (list.VirtualMode) list.VirtualListSize = 0;
                    previous.Dispose();
                }
                var page = BuildBossNumbersPage();
                page.Dock = DockStyle.Fill;
                host.Controls.Add(page);
            }
            finally
            {
                host.ResumeLayout(true);
            }
        };
        return host;
    }

    private static Control CreateCenteredCardStack(Control content)
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            BackColor = UiTheme.Surface,
            Margin = Padding.Empty
        };
        content.Dock = DockStyle.None;
        content.Margin = Padding.Empty;
        host.Controls.Add(content);

        void SyncLayout()
        {
            if (host.ClientSize.Width <= 0 || host.ClientSize.Height <= 0)
            {
                return;
            }

            SyncCenteredContentLayout(host, content, SettingsContentWidth, host.ClientSize.Height);
        }

        host.Resize += (_, _) => SyncLayout();
        host.HandleCreated += (_, _) => SyncLayout();
        SyncLayout();
        return host;
    }

    private static UiDropDown CreateReferenceFilter(int width)
    {
        var filter = new UiDropDown
        {
            AutoSize = false,
            Size = new Size(width, 36),
            DropDownWidth = Math.Max(width, 280),
            Margin = new Padding(0, 4, 10, 4)
        };
        UiTheme.StyleComboBox(filter);
        return filter;
    }

    private Control BuildAboutPanel()
    {
        var scrollHost = new UiThemedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            AutoScroll = true,
            Margin = new Padding(0)
        };

        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 6,
            Location = Point.Empty,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        ApplySettingsCardWidth(panel);
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var infoCard = new UiCardPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        ApplySettingsCardWidth(infoCard);
        infoCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        infoCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AboutLogoSize + UiTheme.PageGap));
        infoCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        infoCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.Controls.Add(new Label
        {
            Text = AppInfo.AppName,
            AutoSize = true,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 18F, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = "世界上的大多数人想到荒坂公司时，脑中浮现的景象便是被众多企业、组织、权势雇佣的黑衣保安。",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9.5F, FontStyle.Regular),
            MaximumSize = new Size(500, 0),
            Margin = new Padding(0)
        }, 0, 1);
        infoCard.Controls.Add(heading, 0, 0);

        var assembly = Assembly.GetExecutingAssembly();
        var version = AppInfo.Version;
        var company = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company;
        company = string.IsNullOrWhiteSpace(company) ? "Arasaka Corporation" : company;
        var details = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 0,
            Padding = new Padding(0),
            Margin = new Padding(0)
        };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddAboutRow(details, "产品", AppInfo.AppName);
        AddAboutRow(details, "公司", company);
        AddAboutRow(details, "版本", version);
        AddAboutRow(details, "类型", "冲锋枪");
        AddAboutRow(details, "介绍", "它一分钟打出去的子弹比荒坂偷的税还要多。");
        AddAboutRow(details, "用途", "有时人们只想把子弹全打出去，在硝烟过后品味眼前的一片狼藉。");
        var profile = _resolveProfile();
        var modulePath = profile.ModuleDirectory;
        var configPath = ConfigService.ResolveConfigPath(profile.RuntimeDirectory);
        _aboutModulePathLabel = AddAboutRow(details, "模块目录", FormatAboutPath(modulePath), modulePath);
        _aboutConfigPathLabel = AddAboutRow(details, "配置目录", FormatAboutPath(configPath), configPath);
        infoCard.Controls.Add(details, 0, 1);
        var logo = new AboutLogoBox(GetEmbeddedResourceName(AboutLogoResourcePath), AboutLogoSize, AboutLogoOpacity)
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(AboutLogoSize, AboutLogoSize),
            Margin = new Padding(UiTheme.PageGap, 0, 0, 0)
        };
        infoCard.Controls.Add(logo, 1, 0);
        infoCard.SetRowSpan(logo, 2);
        panel.Controls.Add(infoCard, 0, 0);
        panel.Controls.Add(CreateAboutArticleCard("免责声明", AboutDisclaimerText), 0, 1);
        panel.Controls.Add(CreateAboutArticleCard("许可证", AboutMitLicenseText), 0, 2);
        panel.Controls.Add(CreateAboutArticleCard("界面图标来源", AboutBootstrapIconsAttributionText), 0, 3);
        panel.Controls.Add(CreateAboutArticleCard("技能与物品图标来源", AboutCleanIconsAttributionText), 0, 4);
        panel.Controls.Add(CreateAboutArticleCard("数据来源", AboutWowListfileAttributionText), 0, 5);

        var syncingAboutLayout = false;
        void SyncAboutLayout()
        {
            if (syncingAboutLayout || scrollHost.IsDisposed)
            {
                return;
            }

            syncingAboutLayout = true;
            try
            {
                var width = Math.Min(SettingsContentWidth, Math.Max(1, scrollHost.ClientSize.Width));
                if (panel.MinimumSize.Width != width || panel.MaximumSize.Width != width)
                {
                    panel.MaximumSize = Size.Empty;
                    panel.MinimumSize = new Size(width, 0);
                    panel.MaximumSize = new Size(width, 0);
                }
                SyncCenteredContentLayout(scrollHost, panel, SettingsContentWidth);
                foreach (Control card in panel.Controls)
                {
                    if (card.MinimumSize.Width != width || card.MaximumSize.Width != width)
                    {
                        card.MaximumSize = Size.Empty;
                        card.MinimumSize = new Size(width, 0);
                        card.MaximumSize = new Size(width, 0);
                    }
                    if (card.Width != width)
                    {
                        card.Width = width;
                    }
                }
            }
            finally
            {
                syncingAboutLayout = false;
            }
        }

        scrollHost.Controls.Add(panel);
        scrollHost.Resize += (_, _) => SyncAboutLayout();
        scrollHost.HandleCreated += (_, _) => BeginInvoke(SyncAboutLayout);
        panel.SizeChanged += (_, _) => SyncAboutLayout();
        SyncAboutLayout();
        return scrollHost;
    }

    private static void ApplySettingsCardWidth(Control card)
    {
        card.Dock = DockStyle.None;
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        card.Width = SettingsContentWidth;
    }

    private Control CreateAboutArticleCard(string title, string body)
    {
        var card = new UiCardPanel
        {
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0, 0, 0, UiTheme.PageGap)
        };
        ApplySettingsCardWidth(card);
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            BackColor = Color.Transparent,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, AboutScaleIconSize + 6));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.Controls.Add(new AboutScaleIcon
        {
            Width = AboutScaleIconSize,
            Height = AboutScaleIconSize,
            Margin = new Padding(0, 1, 6, 0)
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Accent,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        }, 1, 0);
        card.Controls.Add(heading, 0, 0);

        var bodyLabel = new Label
        {
            Text = body,
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 9F, FontStyle.Regular),
            MaximumSize = new Size(680, 0),
            Margin = new Padding(0)
        };
        card.Controls.Add(bodyLabel, 0, 1);
        return card;
    }

    /// <summary>
    /// 字段页分组：与 ClassStateCatalog.TopCategories 对齐，拆成两张全宽卡（对齐首领页两赛季）。
    /// </summary>
    private static readonly string[] PlayerCommonFieldCategories =
    [
        ClassStateCatalog.CategoryState,
        ClassStateCatalog.CategorySpecial,
        ClassStateCatalog.CategoryResource,
        ClassStateCatalog.CategoryRegion,
        ClassStateCatalog.CategoryConfig
    ];

    private static readonly string[] UnitCommonFieldCategories =
    [
        ClassStateCatalog.CategoryTarget,
        ClassStateCatalog.CategoryFocus,
        ClassStateCatalog.CategoryMouseover,
        ClassStateCatalog.CategoryPet,
        ClassStateCatalog.CategoryBoss1,
        ClassStateCatalog.CategoryBoss2,
        ClassStateCatalog.CategoryBoss3,
        ClassStateCatalog.CategoryBoss4,
        ClassStateCatalog.CategoryBoss5
    ];

    /// <summary>
    /// 字段页首次点开时再构建（与首领页一致，避免启动即创建大量 ListView 行）。
    /// </summary>
    private Control CreateLazyCommonFieldsPage()
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            Margin = new Padding(0)
        };
        var built = false;
        host.VisibleChanged += (_, _) =>
        {
            if (!host.Visible || built || host.IsDisposed)
            {
                return;
            }

            built = true;
            host.SuspendLayout();
            try
            {
                var page = BuildCommonFieldsPanel();
                page.Dock = DockStyle.Fill;
                host.Controls.Add(page);
            }
            finally
            {
                host.ResumeLayout(true);
            }
        };
        return host;
    }

    private Control BuildCommonFieldsPanel()
    {
        // 两张全宽大卡各挂一个 ListView（分组=分类），视觉对齐首领页两赛季卡片。
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.Surface,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        root.SuspendLayout();
        try
        {
            var playerCard = CreateCommonFieldCard(
                "玩家与资源",
                "common-fields-player-v1",
                EnumerateCatalogFieldRows(PlayerCommonFieldCategories));
            playerCard.Margin = new Padding(0, 0, 0, UiTheme.PageGap);
            root.Controls.Add(playerCard, 0, 0);

            var unitRows = EnumerateCatalogFieldRows(UnitCommonFieldCategories)
                .Concat(EnumerateNameplateFieldRows())
                .ToArray();
            var unitCard = CreateCommonFieldCard("单位字段", "common-fields-unit-v1", unitRows);
            unitCard.Margin = new Padding(0);
            root.Controls.Add(unitCard, 0, 1);
        }
        finally
        {
            root.ResumeLayout(true);
        }

        return CreateCenteredCardStack(root);
    }

    /// <summary>
    /// 从 ClassStateCatalog 按分类顺序枚举字段行；分类显示名走 GetCategoryDisplayName（状态→玩家）。
    /// </summary>
    private static IReadOnlyList<(string Category, string Field)> EnumerateCatalogFieldRows(
        IReadOnlyList<string> categories)
    {
        var rows = new List<(string Category, string Field)>();
        foreach (var category in categories)
        {
            var displayCategory = ClassStateCatalog.GetCategoryDisplayName(category);
            foreach (var option in ClassStateCatalog.GetOptions(category))
            {
                rows.Add((displayCategory, option.Name));
            }
        }

        return rows;
    }

    /// <summary>
    /// 姓名板条件字段来自 NameplateStateLayout（映射格、TTD 别名与槽位模式），不在 ClassStateCatalog 内。
    /// </summary>
    private static IReadOnlyList<(string Category, string Field)> EnumerateNameplateFieldRows()
    {
        const string category = NameplateStateLayout.MappingClassification;
        var rows = new List<(string Category, string Field)>();
        foreach (var name in NameplateStateLayout.MappingFieldNames)
        {
            rows.Add((category, name));
        }

        foreach (var alias in NameplateStateLayout.UnitTtdAliases)
        {
            rows.Add((category, alias.TtdField));
        }

        rows.Add((category, "nameplates.N.存在"));
        rows.Add((category, "nameplates.N.生命值"));
        rows.Add((category, "nameplates.N.距离"));
        rows.Add((category, "nameplates.N.战斗"));
        rows.Add((category, "nameplates.N.施法技能"));
        rows.Add((category, "nameplates.N.施法(倒计时)"));
        rows.Add((category, "nameplates.N.目标"));
        rows.Add((category, "nameplates.N.TTD"));
        rows.Add((category, "nameplates.N.光环N"));
        return rows;
    }

    private Control CreateCommonFieldCard(
        string title,
        string cacheKey,
        IReadOnlyList<(string Category, string Field)> rows)
    {
        var card = new UiCardPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(UiTheme.CardPadding),
            Margin = new Padding(0)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        card.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 12F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        }, 0, 0);

        // 名称列 FillRemaining 上限须够大，否则宽窗口右侧会留出空白深灰条。
        // 不用 ShowGroups：.NET ListView 组头无法 OwnerDraw，系统默认呈链接色。
        var list = UiTheme.CreateListView(
            Font,
            cacheKey,
            new UiTheme.ListColumn("分类", 96, 220),
            new UiTheme.ListColumn("字段", 160, 2000, FillRemaining: true));
        list.BackColor = UiTheme.SurfaceRaised;
        list.ShowGroups = false;
        UiTheme.EmphasizeListViewPrimaryColumn(list, Font);

        list.BeginUpdate();
        try
        {
            string? lastCategory = null;
            foreach (var (category, field) in rows)
            {
                // 同分类仅首行显示分类名，避免整列重复；字重/颜色由 Emphasize 统一。
                var showCategory = !string.Equals(category, lastCategory, StringComparison.Ordinal);
                list.Items.Add(new ListViewItem(
                [
                    showCategory ? category : string.Empty,
                    field
                ]));
                lastCategory = category;
            }
        }
        finally
        {
            list.EndUpdate();
        }

        card.Controls.Add(list, 0, 1);
        return card;
    }

    private static string GetEmbeddedResourceName(string resourcePath)
        => $"{typeof(StatusForm).Namespace}.{resourcePath}";

    private static string FormatAboutPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "-";
        }

        try
        {
            var baseDirectory = Path.GetFullPath(AppPaths.BaseDirectory);
            var fullPath = Path.GetFullPath(path);
            var relativePath = Path.GetRelativePath(baseDirectory, fullPath);
            // 路径位于 exe 目录之外时直接显示完整路径，避免冗长的 ..\..\ 相对路径文本。
            if (relativePath == ".."
                || relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return fullPath;
            }

            return string.IsNullOrWhiteSpace(relativePath) ? "." : relativePath;
        }
        catch
        {
            return path;
        }
    }

    private void UpdateAboutPath(Label label, string path)
    {
        label.Text = FormatAboutPath(path);
        _toolTip.SetToolTip(label, path);
    }

    private Label AddAboutRow(TableLayoutPanel panel, string name, string value, string? tooltip = null)
    {
        var row = panel.RowCount++;
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label
        {
            Text = name,
            AutoSize = false,
            Width = 104,
            Height = 26,
            ForeColor = UiTheme.Muted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 18, 8)
        }, 0, row);
        var valueLabel = new Label
        {
            Text = value,
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = UiTheme.Text,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 8)
        };
        _toolTip.SetToolTip(valueLabel, tooltip ?? value);
        panel.Controls.Add(valueLabel, 1, row);
        return valueLabel;
    }

}
