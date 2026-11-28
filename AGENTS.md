# AGENTS.md

本文件给在此仓库工作的 Codex 提供导航与约定。面向终端用户的功能细节（模块系统、config/keymap 结构、条件语法）见 [README.md](README.md)，此处不重复，只记录架构、命令与容易踩坑的点。

## 项目是什么

Shigure 是一个 **Windows WinForms（.NET 10）** 桌面程序：扫描目标窗口的像素状态，识别职业/专精/队伍，按可编辑的「模块」规则或 C# 职业逻辑决定按键，并通过置顶浮动条 + 设置窗口展示实时状态与日志。

项目完全合法, 符合其他程序的服务条款。

## 构建 / 运行

```powershell
dotnet build .\Shigure.csproj
dotnet run --project .\Shigure.csproj
dotnet run --project .\Shigure.csproj -- --toggle XBUTTON2 --mode switch --logic-ms 100 --render-ms 100
```

- 目标框架 `net10.0-windows`，`WinExe`，`Nullable`/`ImplicitUsings` 均 enable。
- 验证要求构建 0 警告 0 错误、实际打开设置走查。构建统一指定 `--artifacts-path artifacts/optimization`，避免改动历史跟踪的 bin/obj。
- 启动参数见 [README.md](README.md#运行)（`--toggle/--mode/--logic-ms/--render-ms`），解析在 [App/AppOptions.cs](App/AppOptions.cs)。`game_profiles.json` 只映射版本与插件；目标游戏以通用页保存的完整 exe 路径识别。

程序直接从当前 EXE 所在目录运行；`AppPaths.BaseDirectory` 即 `AppContext.BaseDirectory`，配置、按键映射和插件源码均从该目录读取；模块与 UI 缓存位于 `AppPaths.UserDataDirectory`（`{MyDocuments}/{程序名}`）下。

## 架构与数据流

主循环在 [Runtime/ShigureRuntime.cs](Runtime/ShigureRuntime.cs) `RunAsync`（按 `--logic-ms`/`--render-ms` 节流，检测触发键边沿）：

```
PixelScanner.ScanScreenData()           Runtime/Capture/PixelScanner.cs   截屏读像素 → RowData/BarData
        ↓
StateBuilder.Build(rowData, barData)     Runtime/StateBuilder.cs   按 config 把像素翻译成 GameState 字段
        ↓ GameState (Runtime/GameState.cs: Values / Spells / Group)
LogicRegistry.Evaluate(classId, specId, ...) Modules/Execution/LogicRegistry.cs
        ├─ 命中模块 → ModuleLogic.Run(module, state, keymap)
        ├─ 否则该职业注册了 IClassLogic → 它
        └─ 否则 DefaultClassLogic
        ↓ LogicDecision(Hotkey, Step, UnitInfo, ModuleName)
KeySender.Send(hotkey)                    Input/KeySender.cs (+ Input/NativeMethods.cs Win32 互操作)
```

应用组合根在 [App/Program.cs](App/Program.cs)：统一创建 `ModuleStore`、Win32 触发键适配器、`ShigureRuntimeFactory` 与 `RuntimeSessionCoordinator`。后者串行管理运行时的启动/重启/停止，避免 UI 的并发设置事件互相清理会话。[UI/Shell/MainForm.cs](UI/Shell/MainForm.cs) 是无边框置顶浮动条，把运行意图和生命周期交给协调器，并展示 [UI/Shell/StatusForm.cs](UI/Shell/StatusForm.cs)（九页签设置窗口：通用/配置/宏/模块/状态/队伍/逻辑/日志/关于）。运行时通过 `SnapshotUpdated` 事件推送 `RenderSnapshot` 给 UI 刷新。

运行时优化约束：`ModuleStore` 的内容代次在保存、重载、删除和导入资格改变时失效；`FindRuntimeModule` 发布私有模块副本及 `ModuleExecutionPlan`，编辑器仍拿克隆，禁止修改发布副本。表达式缓存有界且只缓存语法；计时、分支可达性与声音事件必须逐次求值。`StateBuilder` 的解码布局绑定配置实例，配置变更通过原有重启流程替换实例。

`RenderSnapshot` 发布前复制运行状态与嵌套集合，UI 的 `LatestValueDispatcher` 只合并显示刷新；日志变化检测独立传递，不能从合并快照推断实际发送次数。截图双缓冲的写入与解码必须共用同一把锁，禁止提前释放读取锁。

`ShigureRuntime` 不创建具体 I/O 依赖；生产依赖由 `ShigureRuntimeFactory` 注入，窄端口定义在 [Runtime/RuntimeDependencies.cs](Runtime/RuntimeDependencies.cs)。外部启停请求先进入命令队列，只有 `RunAsync` 循环能修改运行状态。改动运行时依赖或生命周期时保留这两个约束。

### 目录约定

```
App/            程序入口、启动参数、依赖组装与会话协调
UI/             Shell 主窗口与状态页；Editors/Modules、Conditions、Configuration 编辑器；Controls 公共控件；Theme 主题；GameData 图标与数据目录
Runtime/        主循环、状态和快照；Capture 截图；Audio 音频输入与指纹
Modules/        Models 模型；Storage 存储；Conditions 条件与公式；Execution 规则执行；Units 单位选择
Input/          keymap 读取、按键发送、Win32 API；KeymapCompatibility 仅供 keymap 的历史格式转换
Infrastructure/ Application 应用路径；Game 游戏定位；Addons 插件读写、转换、依赖与同步；Configuration 配置缓存；Catalogs 字段目录；Layouts 像素布局；Common 通用工具
Tools/          GameData 数据维护脚本；Maintenance 项目维护脚本
Packaging/      Windows 打包脚本与清单
Retail/        正式服插件 Fuyutsui 与 config/keymap；构建/发布时完整复制
Forever/       永久服插件 Shingen 与 config/keymap；构建/发布时完整复制
Retail/config/ Retail/keymap/、Forever/config/ Forever/keymap/  运行时 JSON 数据(构建时复制到输出)
module   运行时模块数据位于我的文档目录 {MyDocuments}/Shigure/module(启动时自动创建, 不随构建复制)
cache    UI 缓存位于我的文档目录 {MyDocuments}/Shigure/cache(首次写入时自动创建)
game_profiles.json 游戏版本与插件映射；构建时复制，启动时读取（兼容忽略旧 process 字段）
```

## 模块解析（改逻辑前必读）

模块仅使用当前字段：完整条件为 `Condition`，调整值为 `Value`，单位按当前编号解释；`SubConditions`、`Delta`、模块 `UnitMappingVersion` 及旧依赖字段被忽略，保存时不再写出。不得恢复自动迁移、旧名称替换或旧模块热键兜底。Lua、keymap、图标包和 UI 缓存的历史兼容独立保留。窗口走查通过临时用户数据目录隔离真实模块与缓存。

宏容量规则：ClassMacros 仅使用职业级 dynamicSpells；26 组左右修饰键 × 44 个基础键，屏蔽 1 个不可用组合后共 1143 个槽位。模块仅保存职业级 DynamicCommon，不读取专精动态宏历史字段。

- 模块以 `{MyDocuments}/Shigure/module/模块名.json` 平铺保存（`ModuleStore.ResolveModuleDirectory()` 返回我的文档目录，`{MyDocuments}/{程序集名}/module`），**文件名取自模块名，故模块名不可重复**；加载递归扫描子目录。模型在 [Modules/Models/ModuleDefinition.cs](Modules/Models/ModuleDefinition.cs)（`ModuleDefinition`/`ModuleMatch`/`ModuleRule`/`ModuleUnit`/`ModuleCountField`/`ModuleValueAdjustment`）。`RecommendedTalent` 是 `ModuleDefinition` 上的纯展示字段，不参与匹配（`ModuleMatch.Specificity` 不计入）。
- `ModuleStore` 的 `Reload`/`Save`/`Delete` 会在同一个门锁内串行完整文件事务与内存快照更新；`Save` 通过同目录临时文件提交，重命名失败会回滚新文件。编辑器写入不要绕过它，避免运行时读到半次操作。运行时工厂不再自行 `Reload`：启动和模块刷新先由 `ModuleDependencyService` 导入依赖、拒绝宏容量超限模块，再把已验证的内存快照交给运行时。
- 职业/专精明确的模块保存时会写入 `Dependencies` 快照。保存配置/宏或保存模块时，`Capture` 以当前本地 Lua **完全覆盖**模块 `Dependencies`（该专精 ClassBlocks、职业级 spellsList/itemsList、ClassMacros），模块里多出来的配置和宏会被删掉。启动和刷新模块时 `Import` 仍以本地为优先追加缺失的 ClassBlocks/spellsList/itemsList/ClassMacros，**不因模块 `Version` 过期而跳过**；队伍状态字段按本地顺序追加，队伍光环按 spellId 合并并携带 maxApps。提交前复用 `FuyutsuiConfigConverter.EnsurePixelCapacity` 检查完整主像素布局，超过 1020 格就拒绝整个模块且不写 Lua，并弹窗提示合并失败（自动导入也提示）；按动态宏 40 槽、其它宏 1 槽检查职业级宏总容量；超过 1143 个槽位就拒绝整个模块且不写 Lua。依赖提交失败会恢复配置和宏原文。过期模块导入成功后仍不参与选择和运行，编辑器继续标红。
- 选择优先级：`ModuleStore.FindSelectedOrBestMatch` —— 先用 UI/参数选定的 `ModuleId`；否则取 `Match` 命中字段最多者（`ModuleMatch.Specificity` 越大越优先），并列按名称。`Match` 字段留空 = 任意。`PartyType` 数字会归一化为 `"1-40"`。
- 动态单位/数量/动态数值的语义见 [README.md](README.md#动态单位与数量字段)；列表与编辑器的人类可读摘要统一走 [UI/Editors/Modules/UnitSummary.cs](UI/Editors/Modules/UnitSummary.cs)`.Describe(...)`（单一来源，勿再复制一份描述逻辑）。

## 插件集成（配置/宏页面）

设置窗口的「配置」「宏」「模块」页签按通用页选定的**界面版本**编辑项目目录（`Retail/Fuyutsui/` 或 `Forever/Shingen/`），**不直接读取游戏插件目录**。前台游戏独立决定运行版本；通用页的手动按钮只切换编辑界面。项目插件是唯一权威源：保存后重新生成该版本的 config/keymap，并部署到映射的游戏；启动和「更新配置」会全量校验并部署对应插件。当前模块和默认模块设置仍跟随运行版本。

### 定位与部署

[Infrastructure/Game/GameExecutableBindings.cs](Infrastructure/Game/GameExecutableBindings.cs) 共享通用页保存的两套 exe 路径，以完整路径规范化后忽略大小写匹配；路径冲突时暂停版本识别和部署。[Infrastructure/Game/WowProcessLocator.cs](Infrastructure/Game/WowProcessLocator.cs) 按 Windows Z 顺序选择最靠前的已匹配可见顶层窗口；文件名仅用于缩小枚举范围，不能决定版本。运行时定位器绑定创建时的版本和路径，路径变更后旧绑定失效，截图与按键发送复用相同匹配。[Infrastructure/Game/WowAddonLocator.cs](Infrastructure/Game/WowAddonLocator.cs) 由所选 exe 路径定位同级的 `Interface\AddOns`，即使插件尚未安装也能返回部署位置；不得向父目录回溯到共享安装根目录。[Infrastructure/Addons/FuyutsuiAddonSyncService.cs](Infrastructure/Addons/FuyutsuiAddonSyncService.cs) 仅部署到当前版本所选路径，不扩展到其他同名进程；游戏未运行也可部署。递归使用 SHA-256 比较项目与游戏文件，只复制缺失或不同的文件并保留游戏额外文件；也支持保存后的单文件同步。路径不可用或启动同步失败不阻止程序运行。

### Lua 解析

[Infrastructure/Addons/LuaLiteParser.cs](Infrastructure/Addons/LuaLiteParser.cs) 是轻量 Lua 表字面量解析器。关键方法 `TryExtractAssignedTable(source, assignmentName, out table, out start, out end)` 按赋值名定位 `{ ... }` 并返回解析结果 + 字符偏移量，用于 round-trip 编辑（只替换表字面量，保留文件其余部分）。支持行尾 `-- comment` 捕获（`CaptureEntryTrailingComment`）。

### 配置存储（ClassBlocks）

[Infrastructure/Addons/ClassBlocksStore.cs](Infrastructure/Addons/ClassBlocksStore.cs) 读写 `class/*.lua` 中的 `Fuyutsui.ClassBlocks` 表。每个职业一个 Lua 文件，按专精 ID 分块，包含：
- **States**（状态字段）：分平面列表或按 `"状态"/"目标"/"焦点"` 分类（现代格式）
- **Auras**（光环）：5 桶——玩家/目标有害/目标有益/焦点有害/焦点有益
- **Spells**（技能冷却）：ID、名称、充能、施法计数、强制已知、法术书
- **Items**（物品冷却）：专精级 `[itemId] = { name, isEquipped }`
- **Group**（队伍）：人数/生命百分比/角色/驱散 + 队伍光环列表

同文件另有职业级 `Fuyutsui.spellsList` 与 `Fuyutsui.itemsList`（`[itemId] = { index, name }`），与专精冷却表分开。

字段名从 [Infrastructure/Catalogs/ClassStateCatalog.cs](Infrastructure/Catalogs/ClassStateCatalog.cs) 的静态目录验证，不允许自由输入。

### 宏存储（ClassMacros）

[Infrastructure/Addons/ClassMacrosStore.cs](Infrastructure/Addons/ClassMacrosStore.cs) 读写 `core/classmacros.lua` 中的 `Fuyutsui.ClassMacros` 表。每职业三组：
- **DynamicSpells**：每项占 40 热键槽位
- **StaticSpells / SpecialSpells**：顺序数组条目（`ArrayEntry`：text + 可选行尾注释）；空字符串保留槽位

保存后 [Infrastructure/Addons/FuyutsuiKeymapConverter.cs](Infrastructure/Addons/FuyutsuiKeymapConverter.cs)`.UpdateFromClassMacros` 将 Lua 宏表按 dynamic（每项 40 槽）→ static → special 顺序转换为 `keymap/*.json`，把宏槽位映射到热键池（26 组左右修饰键 × 44 个基础键，屏蔽 1 个不可用组合后为 1143 组合/职业；不含 F4 与 DELETE，避免 ALT-CTRL-DELETE 等系统级组合）。`DeriveSpellName` 解析 WoW 宏文本提取技能名。

### UI 编辑器

- [UI/Editors/Configuration/ClassConfigEditorControl.cs](UI/Editors/Configuration/ClassConfigEditorControl.cs)：左侧职业列表 + 右侧按专精切换的六页编辑器（状态/光环/冷却/队伍/技能列表/物品列表），状态字段用 `ClassStateCatalog` 驱动的 `ComboBoxColumn`。
- [UI/Editors/Configuration/ClassMacrosEditorControl.cs](UI/Editors/Configuration/ClassMacrosEditorControl.cs)：左侧职业列表 + 右侧三页编辑器（动态宏/静态宏/特殊宏），偏移提示显示槽位编号计算。
- 两个编辑器均接受 `Func<string?>` 项目路径解析器 + `Func<string, int, Task<ClassConfigPostSaveResult>>` 保存回调，由 `MainForm` 在构造时注入。保存流程：编辑器调 `Store.Save()` → 根据已保存文件路径锁定版本 → 同步保存该职业模块依赖快照 → 重新生成该版本 config/keymap → 向映射游戏单文件部署；仅当该版本正在运行时重启运行时。部署失败返回说明，但不回滚本地文件。
- 配置更新、依赖导入和部署通过 `SerialTaskQueue` 串行执行；已经在队列内的后续转换直接调用 Core，不得再次入队并等待自身。单职业保存仅转换该职业，不变内容不重写；启动和手动更新继续全量校验。运行时重启会等待该队列稳定，主窗口关闭也会等待正在写盘的转换和部署完成。新增同步入口必须继续走这条队列。

## UI 约定

- **暗色主题集中在 [UI/Theme/UiTheme.cs](UI/Theme/UiTheme.cs)**：新控件一律复用它（`CreateButton`/`StyleComboBox`/`StyleTextBox`/`StyleDataGridView`/`StyleListView` 与颜色常量 `Background/Surface/Field/Hover/Border/Text/Muted/Accent/Danger`），不要写裸色值或系统默认样式。
- 编辑器：[UI/Editors/Modules/ModuleEditorControl.cs](UI/Editors/Modules/ModuleEditorControl.cs)（模块主编辑器：侧栏列表 + 规则表 + 动态单位列表 + 两个动态数值表，自定义标签栏切换三页）、[UI/Editors/Configuration/ClassConfigEditorControl.cs](UI/Editors/Configuration/ClassConfigEditorControl.cs)（配置编辑器）、[UI/Editors/Configuration/ClassMacrosEditorControl.cs](UI/Editors/Configuration/ClassMacrosEditorControl.cs)（宏编辑器）、弹窗 [UI/Editors/Conditions/ConditionEditorForm.cs](UI/Editors/Conditions/ConditionEditorForm.cs)（可视化条件，含 `ConditionExpression` 文本⇆比较项互转）、[UI/Editors/Modules/UnitEditorForm.cs](UI/Editors/Modules/UnitEditorForm.cs)、[UI/Editors/Conditions/FormulaEditorForm.cs](UI/Editors/Conditions/FormulaEditorForm.cs)。新弹窗按现有模式同时设 `AcceptButton`/`CancelButton`。三个编辑器 UserControl 均遵循相同模式：左侧列表 + 右侧分页编辑区 + `UiTheme` 样式。
- **规则表 `_rulesGrid` 的列陷阱**：`FillEditor`/`OpenConditionEditor` 用**位置参数** `Rows.Add(enabled, spell, "", condition)`，按列集合索引前 4 列填值。所以新增列（如拖拽手柄 `Drag`）要**加到集合末尾**、再用 `DisplayIndex` 调显示位置，避免打乱前四列；单元格访问一律按列名（`Cells["Spell"]`）。
- 规则重排：`▲▼` 单步（`MoveRule`）+ 手柄列拖拽（`MoveRuleByDrag`，读全表→重排→写回，复用 `ReadRuleRow`/`WriteRuleRow`）。三个 grid 都 `AllowUserToDeleteRows=false`，删除只走 `×` 列。

## 通用约定

- 注释与界面文案为中文；选项项常用 `record` + 重写 `ToString()`；偏好 `internal`/`private`、不可变小类型。
- `.gitignore` 忽略 `bin/ obj/ cache/ artifacts/ .vs/ .vscode/ *.user 提示词帮助.md`；但 `bin/`、`obj/` 在历史里已被跟踪（仍显示为改动），**不要提交重新构建的二进制**。
- 未经用户明确要求不提交、不推送。

## 优化记录

阶段目标、测量范围与未完成的真实环境验收见 [wiki/Shigure优化计划书.md](wiki/Shigure优化计划书.md)。Lua 主像素纹理的普通颜色写入共用 `SetPixelColor`；秘密值必须旁路缓存。重载、重建、布局变化必须清空或失效颜色缓存，不能直接修改纹理后仍保留旧缓存。

两套插件的 `core/unitcache.lua` 预建固定单位节点，只按公开 token/字段名缓存原始 API 返回值。`WithUnitSample` 仅在当前批次复用，nil 使用独立标记；异常必须恢复作用域，批次外读取不得沿用旧采样。禁止用秘密值、GUID 或秘密相等性作缓存键/命中条件。姓名板清屏、单位重用和布局切换同时使底色初始化状态失效；RGB 几何按布局代次更新，秘密文本仍逐次提交原生字体。时间轴可复用工作区，但暂停/恢复可能改变顺序，必须保留逐帧排序和现有时间读取语义。
