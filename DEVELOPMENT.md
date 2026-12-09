# H3SaveEditor 开发指南

本文面向需要修改 `h3sed-cs` 的开发者，记录**不可破坏的存档行为、关键实现、测试入口和发布流程**。它不重复图形界面的逐项操作说明；普通用户请看[README](README.md)和[用户手册](docs/用户手册.md)。

已有需求的逐项落实情况及证据索引见[需求与实现对照](docs/需求与实现对照.md)。原文中按日期记录的修复过程、逐像素对比和详细回归输出已移至[开发记录归档](docs/开发记录.md)，便于追溯而不干扰日常开发。

> **文档范围：** 本文根据截至 2026-11-12 的开发记录整理，是实现说明，不代表对当前仓库重新运行过测试。记录中涉及 `1.2.0` 的新增字段和未发布修复，应以实际代码和 `CHANGELOG.md` 为最终依据。

## 1. 架构与基本约束

| 项目 | 职责 |
| --- | --- |
| `src/H3SaveEditor.Core` | 读写存档、游戏数据、导出、翻译层 |
| `src/H3SaveEditor.Gui` | WinForms 界面、编辑器和 `BuildingGraphView` |
| `src/H3SaveEditor.Cli` | `info`、`export`、`set`、`dump`、`langs`、`i18n` 等命令 |
| `src/H3SaveEditor.Core/Data/H3SaveEditor.json` | 游戏实体、建筑和玩家归属等数据 |
| `src/H3SaveEditor.Core/Data/H3SaveEditor_zh.names` | 游戏名称的中文对照 |
| `etc/i18n` | 界面文案的 `.pot`、`.po`、`.mo` 文件 |

开发时遵守以下约束：

1. **先保留数据，再谈界面。** 解析和写回需要与 Python 版逐字段对齐。对不认识的存档字段或位，不能因为界面没有对应项就清零。
2. **区分数据身份和显示名称。** 内部用英文 key / 数值 ID，翻译只作用于显示层，不得直接把中文写成模型键。
3. **按游戏版本选择规则。** 城镇建筑规则分 Classic 与 HotA；建筑位号以真实存档差分为准，前置依赖以对应版本规则表为准，不能把两者混为一谈。
4. **写回必须读回验证。** 编辑器显示正确或内存数值正确，不代表磁盘数据正确；保存后要重新解析，与预期改动集合比较。
5. **布局必须可在小窗口和高 DPI 下使用。** 尤其要测试滚动、文字是否裁剪、建筑图连线是否随滚动同步。

## 2. 城镇建筑与依赖关系

### 2.1 已建位掩码及校准来源

城镇的已建建筑保存在城镇记录的位掩码中。现有位号经过真实存档逐日建造、逐文件差分校准；不是依据建筑名称或表中顺序推测。

原始校准样本来自开发机的 `test_town`（111～125，每天只建一个建筑）以及后续 `test_all` 等存档。详细校准步骤和证据见[需求与实现对照](docs/需求与实现对照.md)第 5 节和[开发记录归档](docs/开发记录.md)。

| 位号 | 含义 / 备注 |
| --- | --- |
| `0–18` | 公共建筑；其中 `17`、`18` 仅在 `common_overrides` 为相应城镇命名时显示；护城河不绘制 |
| `19` | 一级兵种巢穴的升级建筑 |
| `20–28` | 城镇专属或特殊建筑的保留区 |
| `29` | 当前映射中未列为常规建筑位 |
| `30–36` | 一级到七级巢穴本体 |
| `37–43` | 二级到七级巢穴的升级；部分 HotA 城镇将这些位用于特殊建筑升级 |

**特别注意 `19` 位。** 一级巢穴升级不在 `30–43` 这一组中。此前多个位号错位问题就源于把所有升级巢穴都塞进后半段。

读写范围由 `GameData.TownBuildings`（公共建筑、专属建筑和巢穴表）决定。原始位掩码中存在但游戏数据未命名的位，不得丢弃：原文记录指出界面可按位号展示未知项，保存路径则必须保留其原始值，不得因缺少名称而重写或清零。

### 2.2 位号、规则书和译名各有来源

这三部分不能相互替代：

- **位号：** 只依据真实存档的增量差分校准。
- **建造依赖：** 来自 Classic / HotA 两套建筑规则 JSON；Classic 使用 `*_Classic.json`，HotA 使用 `*_HotA.json`。
- **中文名称：** 以 `H3SaveEditor_zh.names` 为显示层标准，不依赖校准 CSV 中的历史措辞。

程序通过 `TownBuildingTable.UseVersion` 根据存档版本选择对应规则（原记录说明：版本键以 `hota` 开头时选择 HotA，否则使用 Classic）。修改依赖时应先修改规则来源，再执行：

```powershell
python work\gen_prereqs.py --apply
```

该脚本重建两套依赖表。**不要直接手改生成数据中的 `prereqs`，也不要为了修复前置依赖去改已校准的位号。**

这里的 `work/` 是开发工作目录，**不属于仓库内容**；下文提到的工作脚本也是如此。不能假定仓库克隆下来就能直接运行这些脚本。

### 2.3 建筑状态和切换逻辑

- `Town.Standing`：判断某个建筑档位在逻辑上是否已经存在。被高级建筑替代的低级档位，即使自己的位已让出，也视为已建。
- `Town.ReplacedBy` / `TownBuildingTable.BuildingChain`：确定升级关系。升级链以建筑名 `X` 与 `Upg. X` 配对，**不依赖相邻位号**。
- `GameData.TownBuildings.MissingPrereqs`：勾选建筑时递归补齐缺少的前置。
- `Dependents`：取消建筑时找出依赖它的后续建筑，并连带拆除。
- 勾选“仅更改所选建筑及其升级槽位”时，建造只补同槽位较低阶段，拆除保留其他依赖建筑；界面选择保存在 `gui.settings`。
- `ApplyBuildingToggle`：汇总两类操作，并生成状态栏中的“同时已建造 / 同时已拆除”提示。

低级档位若被上级替代，不允许单独取消；需要先拆除上级。`BuildingsOff < 0` 表示当前存档版本没有可解析的建筑字段，此时禁用整棵建筑树并明确提示，不能显示一个看似可编辑的空树。

**存档现状不等于合法建造路径。** 已建建筑即使不满足当前规则书前置条件，也应按位掩码忠实显示，不要自动“修复”既有存档。早期校准中部分这种差异来自地图初始建筑或游戏允许跳过某些文档前置。

### 2.4 已知例外与未完成项

- **Classic 的部分经济建筑**：`Town Hall`、`City Hall`、`Capitol` 在游戏中存在“满足任一条件即可”的情况，而当前规则表中有以多个前置表示的条目。勾选时按规则表自动补齐，可能多建一两项；要改善时应改规则建模，不是改位号。
- **`Lighthouse` 位号**：截至原记录仍未定位，需要带水域条件的真实城镇存档差分验证。
- **`Moat`**：按当前要求不在建筑树中显示。
- **`Shipyard`**：是否可建受地形/水域条件约束；原记录列出绘制范围为 Castle、Necropolis、Fortress、Conflux、Cove，其他版本或规则差异应以实际数据表为准。
- **未命名的特殊建筑位**：一些城镇开局就会置 `23`、`27` 等位；即使界面没有名称，写回也必须保留原值。
- **Grail**：`bit26` 是已校准的神迹位。测试要求与规则书和逐日存档两边一致。未建神迹时，升级链逻辑不能提前把 Grail 标为已建。

## 3. 建筑依赖图 `BuildingGraphView`

### 3.1 图数据与布局不能互相污染

依赖图由位级依赖生成，显示时可以为节省空间合并同一升级链中的低级 / 高级节点，但**不能让显示合并反过来改变真实依赖**。

HotA 元素城是典型案例：规则中存在 `Magic Lantern → Garden of Life → Upg. Magic Lantern` 这条链。位级图无环，但若把低级与升级魔法灯笼强行合并为同一显示行，就会产生人为的布局环，导致行数持续增加、连线异常拉长。

`BuildTownGraph` 应先运行 `PairLoop` 检查成对合并是否会造成行级环；若存在风险，则将两个节点拆行显示。规则数据中的真实依赖边必须保留，不能通过删边掩盖布局问题。

### 3.2 排列、连线和交叉标记

`BuildingGraphView.cs` 中的绘制约束：

1. 按建筑类别归组（如 hall、fort、guild、market、dwelling、special），同一层尽量排在一起。
2. 超出面板宽度时向下换带，增加画布高度而不是无限增加宽度；尺寸基于 DPI 计算。
3. 箭头优先采用“向下—层间横移—再向下”的少折线路由。实际相接的 T 型分叉与单纯穿越必须区分。
4. 交叉但**不相接**的线使用半圆跳线弧；真正相接的分支不加额外标记（曾用黑点标记接点，2026-12-08 按用户要求移除）。
5. 横线遇到跳线弧需要在弧两脚之间留缺口。留口应按几何区间处理，不能假定线总是从左向右绘制；线段端点刚好位于交叉处时，也必须让开弧的占用区间。
6. 规范化折线路径时，应消除多余的共线中间点，否则交叉检测可能把一个交点错误地排除在两段线外。
7. 滚动偏移必须同时作用于建筑框、箭头、跳线弧和接点；绘制箭头时不能把 `NormalizeArrowPaths` 的偏移写死为 `(0,0)`。

关键方法和术语：`BuildTownGraph`、`GroupOf`、`PairLoop`、`NormalizeArrowPaths`、`PlanArcPositions`、`DrawPicture(g, dx, dy)`。

### 3.3 图形回归应检查什么

- 所有城镇、Classic 和 HotA 两套依赖图均能收敛，没有布局环或明显超长连线。
- 无建筑框重叠、箭头穿框、图片偏离画布中心等几何错误。
- 横向滚动或纵向滚动后，线和框严格同步，尤其是跳线弧与接点。
- 交叉处只有弧而不压着实线；实际连接处的线自然相接，不再有接点标记。
- 不同 DPI、默认尺寸、小窗口、较窄因果图面板均可正常显示。

历史上使用过逐像素对比、滚动前后刚体平移校验、交点邻域黑色像素校验等方法。详细样例与结果见[开发记录归档](docs/开发记录.md)。

## 4. 玩家资源与列表颜色

### 4.1 资源字段

玩家资源不保存在城镇或英雄记录中。原记录定位的玩家记录为 **149 字节**，开头连续七个 **小端 32 位整数**，顺序与游戏顶栏一致：

`wood → mercury → ore → sulfur → crystal → gems → gold`

以 `13.GM1` 为已校准样本，第一条记录位于解压后偏移 `0x1F8BDA`，后续玩家记录按 149 字节递进。**该地址只是特定样本的验证锚点，不是所有存档通用的硬编码偏移。** 具体定位逻辑和差分证据见需求文档 `L-06`。

资源修改应通过数值控件进入正常保存路径。测试需要验证：重新打开后目标玩家的目标资源确实变化，而其余资源、英雄数、城镇数等保持一致。gzip 压缩后的文件大小可能不同；需要比较内容长度时应先解压。

### 4.2 玩家颜色统一从游戏数据读取

存档不保存玩家自定义名称；玩家颜色由序号从 `player_factions` 表确定：

| 索引 | 颜色键 | 中文 |
| --- | --- | --- |
| `0` | `Red` | 红色 |
| `1` | `Blue` | 蓝色 |
| `2` | `Tan` | 棕色 |
| `3` | `Green` | 绿色 |
| `4` | `Orange` | 橙色 |
| `5` | `Purple` | 紫色 |
| `6` | `Teal` | 青色 |
| `7` | `Pink` | 粉色 |

名称通过 `I18n.TC("faction", key)` 获取；显示颜色通过 `player_colors` 及 `MainForm.OwnerColorKey` / `MainForm.OwnerTextColor` 统一取得。不得在英雄列表、城镇列表、资源页各自再写一套编号映射或 RGB 常量。

WinForms `ListView` 的文字着色使用 `ListViewItem.ForeColor`，而不是试图设置不存在的 `DrawMode` 或 `DrawColumnItem`。选中行要确保字色仍可读；目前相关逻辑由 `MainForm.KeepSelectionReadable` 处理，焦点变化和取消选择时都需要恢复原来的玩家色。

## 5. 翻译层与数据名称

### 5.1 文件格式和职责

`H3SaveEditor_zh.names` 是 UTF-8 纯文本，一行一个条目：

```text
类别<TAB>英文键<TAB>中文显示名
```

以 `#` 开头的行是注释。文件作为内置资源发布，也允许输出目录的 `i18n/H3SaveEditor_zh.names` 或 `H3SED_I18N` 指定目录中的同名文件覆盖。原开发记录统计为 783 行，涉及 artifact、building、creature、spell、skill、town、slotgroup、slot、faction、machine、title、skilllevel 等类别；数量会随版本更新，不应写死为校验常量。

内部模型依旧使用英文 key、ID 和原始编号。翻译只解决显示，不应影响存档枚举比较、装备槽识别或序列化。界面文案由 `.po` / `.mo` 管理；游戏名称只由 `.names` 管理。

### 5.2 同名与重名是正常数据情况

同一个英文键可能在不同类别里含义不同（例如 `Inferno`），不同英文键也可能有同一个中文名（例如 `Hobgoblin` 与 `Master Gremlin`）。因此：

- 已知类别时必须使用 `I18n.TC(kind, key)` 或 `DataNames.Display(kind, key)`，优先在类别作用域中查找。
- 可编辑下拉列表应使用与英文 key 对齐的索引，不要依赖显示文本反查。
- 不能维护一个全局的“中文 → 英文”字典；同名会互相覆盖。需要名称搜索时，应遍历当前类别/阵营实际存在的英文键，再比较译文是否包含查询词。
- `I18n.T` 未命中时按现有逻辑回退至 `DataNames.Display`。

历史核对中有 17 组“同一中文对应多个英文 key”，大多数是合理重名。清理的是**数据表中不存在的死键**，例如 `Academy of Battle Scholars` 与 `Upg. Stilled Voices`；当前真实键分别为 `Battle Scholar Academy` 与 `Upg. Chapel of Stilled Voices`。

### 5.3 翻译更新与审计

修改界面文案后按顺序运行：

```powershell
H3SaveEditor.cli.exe i18n extract
H3SaveEditor.cli.exe i18n update
```

`update` 还会清理模板中已不存在的条目；不要在 `.po` 中长期保留源码不用的旧键。原项目曾因两个已废弃条目而出现“空译文数不为零”的误报。

用 `work/po_names_audit.py` 对齐 C# `.po`、Python 版 `h3sed.zh.po` 和 `.names` 的 key。**数据名称不同是缺陷；普通界面措辞不必逐句与 Python 一样。** 解析 `.po` 要按行处理，不要直接用 Python `unicode_escape` 反转义中文字符串，否则可能造成乱码。

译名校对的历史优先级为：用户给出的对照表、HotA 1.8.0 中文 PDF、经人工核对的英雄世界（`H3Final.chm`）、旧版现值。来源索引见需求文档 `I-07` / `I-08`。

## 6. 解析格式与容易踩的坑

### 6.1 不同实体的编号不能混查

神器、生物、法术可能使用相同的数值编号，例如 `98` 可在不同表里分别代表不同对象。反查名称必须按对应实体类型查询，不能合并成一张全局 ID 表。

法术卷轴编号是 **64 位**：法术号左移 32 位，再加卷轴类型标识 `0x01`。若按 32 位读取，可能把 `Spell Scroll: Misfortune` 误认成 `Spyglass`。对应读取路径使用 `ByteUtil.Bytoi64`。

### 6.2 地图信息与游戏内日期（开发记录中的 1.2.0）

HotA 存档解压后可搜索 10 字节锚点：

```text
00 08 FF FF FF FF FF 7F 00 02
```

锚点后六个字节依次是三个**大端无符号 16 位整数**：`day`、`week`、`month`（`week` 是该月第 1～4 周）。仅当锚点恰好匹配一次时才读取；没有命中或多次命中则留空。已知旧格式存档如 `11.GM1`、`13.GM1`、`AUTOSAVE.CGM` 等没有这条记录，日期留空是预期行为。

同一 `LoadMapData` 还处理：

| 字段 | 定位方式 / 说明 |
| --- | --- |
| 地图难度 | 地图名及描述后的一个字节，值 `0–4` |
| 地图边长 | 以**地图名长度字段**为锚点，向前偏移 `-5` 的大端 `u16` |
| 地图层数 | 同一锚点前 `-1` 字节，非零表示双层 |
| 可玩阵营 | 同一锚点前 `-6` 字节 |
| 游戏版本 | 版本字节对，可形成类似 `44.11` 的显示值 |
| 圣杯计数 | 从已解析对象统计：携带 `The Grail` 的英雄数 + 神迹建筑已建城镇数（`GrailCounts`） |

注意存档里的文本长度是 16 位，不能套用 `.h3m` 文件的 32 位格式。`ByteUtil.Bytoi(byte[], offset)` 会读取从 `offset` 到数组末尾的内容，而**不是固定四字节**；处理整数时应先 `ByteUtil.Slice(..., n)`，单字节字段直接读取 `Raw[i]`。

地图大小、层数等偏移相对于地图名的**长度字段位置**（正则组 `name` 的 `Index`），不是解析完描述后已经前进的游标。

### 6.3 WinForms 布局的两套策略

**可滚动编辑页**（属性、军队、装备）：外层使用 `AutoScroll` 的 `Panel`，内部表格按内容计算尺寸，不要 `Dock=Top`。否则子表格被拉伸，列被压窄，内容被裁剪，水平滚动条也不会出现。

**需要跟随窗口拉伸的页**（概况、城镇概况、玩家资源、建筑图）：保留 `Dock=Fill` 和相应百分比布局。不能全部改成固定内容宽度，否则百分比列可能被挤成一条缝。

顶部地图信息采用 `TableLayoutPanel` 的自适应标签/值列，避免 `Dock=Left AutoSize` 与 `Dock=Fill` 组合把标签列压成零宽。地图条最小高度须算齐表格内容、内部 Padding 和外层 `MapPanel` Padding；推荐至少测试默认窗口与 `640 × 480`。

## 7. 自动化测试入口与回归

### 7.1 GUI 测试启动方式

这些入口主要供开发/自动化使用，不属于普通用户的公开操作界面：

```powershell
H3SaveEditor.exe --selftest SAVEGAME
H3SaveEditor.exe --screenshot PNG SAVEGAME
H3SaveEditor.exe --settings-test
```

- `--selftest`：创建界面对象并读取存档，不显示主窗口；退出码 `0` 表示通过。
- `--screenshot`：通过真实 WinForms 消息循环渲染界面，输出 PNG，适合视觉回归。
- `--settings-test`：打印读取到的窗口及列宽设置。

**交互桌面要求：** `--screenshot` 与 `--settings-test` 在没有交互桌面的环境中可能卡住，不适合直接作为通用 headless CI 用例。原实现在截图时用 `Show()` 后轮询 `DoEvents()`，曾出现阻塞；现行记录改为 `Application.Run(form)` 加一次性 `Timer`，这解决了当时的截图问题，但不等于可以在所有无桌面环境运行。

### 7.2 环境变量测试钩子

下表沿用原代码和开发记录中的名称。部分钩子只在 `--selftest` 或 `--screenshot` 路径有效；组合运行时应先看测试入口的具体实现。

| 变量 / 参数 | 作用 |
| --- | --- |
| `H3SED_TEST_ALL=path` | 批量操作所有编辑区并另存 |
| `H3SED_TEST_SAVE=path` | 攻击力 `+3` 后保存到指定路径 |
| `H3SED_DRIVE_EDIT` | 驱动所有编辑器并保存 |
| `H3SED_ROW_MENUS` | 构建技能、军队、装备、背包四类行菜单并执行动作 |
| `H3SED_BALLISTA_TEST` | 弩车/大炮下拉及未知值保留 |
| `H3SED_INV_POOL` | 背包池数量、组合宝物标注及索引/存储映射往返 |
| `H3SED_MENU_LABELS` | 打印四种行菜单的全部标签 |
| `H3SED_EQUIP_GUARD` | 组合宝物的拒绝、禁用、菜单拒绝、槽位释放等测试 |
| `H3SED_TOWN_TREE=N` | 打印第 `N` 个城镇的建筑树（按城镇序号） |
| `H3SED_TOWN_BUILD` / `H3SED_TOWN_PREQ` | 测试建筑勾选写回或仅补齐前置 |
| `H3SED_TOWN_CLICK` / `H3SED_TOWN_GRAPH` | 模拟选中建筑、读取依赖图数据 |
| `H3SED_TOWN_DUMP=1` | 打印城镇建筑掩码等原始值 |
| `H3SED_PLAYERS=1` | 打印玩家资源及字段偏移 |
| `H3SED_LIST_STATE=1` | 打印当前左侧列表、行数和右侧页状态 |
| `H3SED_PLAYER_EDIT=i:key=v` | 通过资源编辑控件修改玩家 `i` 的一项资源 |
| `H3SED_PLAYER_SAVE=path` | 正常写回，再读出玩家/英雄/城镇数 |
| `H3SED_EXIT_PROMPT=1` | 检查有未保存改动时的退出保护 |
| `H3SED_SHOT_TAB=N` | 指定截图的右侧页签 |
| `H3SED_SHOT_HERO=N` / `H3SED_SHOT_TOWN=N` | 指定截图选中的英雄或城镇 |
| `H3SED_SHOT_SORT=N` / `H3SED_SHOT_FACTION=名称` | 指定排序列或阵营筛选 |
| `H3SED_SHOT_SIZE=宽x高` | 指定窗口尺寸 |
| `H3SED_SHOT_LIST=列表,行` | 切换左侧列表（`0` 英雄，`1` 城镇，`2` 阵营）并选中行 |
| `H3SED_SHOT_GRAPH=路径,宽,高,横滚,纵滚` | 单独输出建筑图及指定滚动位置 |
| `H3SED_SETTINGS_PATH=path` | 指定 GUI 设置文件 |
| `H3SED_DIAG_FILE=path` | 将诊断信息写入 UTF-8 文件，避免控制台代码页乱码 |
| `H3SED_ARC_POS` | 输出建筑图跳线弧坐标，用于像素校验 |

建筑位号相关钩子使用 `城镇序号:建筑位号` 形式，多个值以分号分隔。`H3SED_ARC_POS` 的后期格式为 `宽,高;town:bit;…`；具体以 `Program.cs` 和 `MainForm` 对参数的解析为准。

在无界面测试中，不弹出 `MessageBox`，而是保存最后的提示文本供断言。例如退出保护的 `ConfirmClose` 将提示写到 `ClosePrompt` 并拒绝关闭，真实桌面环境才弹对话框。另需注意：隐藏窗口时 `Control.Visible` 受父控件可见性影响，不能用它判断页面是否真正呈现；请检查截图。普通按钮的 `PerformClick` 在未显示窗口时不保证触发 `Click`，而 `ToolStripItem.PerformClick` 可以，测试应依照不同控件选取调用方式。

### 7.3 回归脚本与要求

开发目录（非仓库）中的 `work/reg_all.py` 是历史批量回归入口，汇总输出到 `work/reg_all.txt`。主要脚本：

| 脚本 | 目的 |
| --- | --- |
| `verify_final_run.py` | 驱动英雄与城镇编辑器，保存后重新读回 |
| `verify_geom_run.py` | 建筑图几何布局回归 |
| `batch_verify.py` | 对整个存档目录与 Python 原版逐字段比对 |
| `verify_players.py` | 检查八位玩家资源以及指定资源的写回隔离性 |
| `poempty.py` | 统计 `.po` 中空译文 |
| `po_names_audit.py` | Python/C# `.po` 与 `.names` 三方对照 |
| `chk_names.py` | 检查建筑中文名称是否齐全 |
| `_dup.py` | 检查位号或名称映射冲突 |
| `_prchk.py` | 检查依赖环和不存在的位引用 |
| `_struct.py` | 与两套外部规则书逐城镇对照 |
| `_chainchk.py` | 验证 `X` / `Upg. X` 升级链 |
| `_e2e.py` | 按逐日建造 CSV 核对每一步新置位 |
| `_gc4.py` / `_gc5.py` | Grail 位号和存档建造时点核验 |
| `_refcmp2.py` | 程序与规则书归一化后的节点和边差异 |

**通过标准：**

1. GUI/CLI 编译通过，无新增警告。
2. 所有写盘用例必须重新打开存档，并核对预期字段变化；不得只检查内存。
3. 与 Python 原版的完整存档导出比对无新增不一致。
4. 建筑位号、依赖链、规则书一致性及图形几何测试无新增失败。
5. `.pot` 与源码一致，`.po` 没有无效遗留条目，游戏名称缺失数不增加。
6. 对布局修改，至少比较默认窗口和小窗口；对图形修改，需复验滚动、交叉弧及接点。
7. 在最终发布包的**解压目录**中再执行一次 CLI 和 GUI 的冒烟测试，避免仅在开发输出目录通过。

### 7.4 历史基准（不要当成当前测试报告）

2026-11-04 的完整记录包含：五组界面测试共 **51 例**，均 `rc=0`、`bad=0`；Python/C# 批量存档逐字段比对通过；CLI 的 `info`、`export`、`langs`、`dump`、`set` 通过；翻译模板与仓库一致、空译文为零。针对资源的测试确认：改动一位玩家的黄金，读回后仅目标数值变化。

2026-11-10 至 11 日另有建筑位号与依赖测试：逐日 CSV 校准 `OK=385, FAIL=0`；规则书与位表核验全绿。规则书归一化比较存在 `miss=8, extra=6` 的**已解释差异**，不可简单以“必须全为零”作为断言。图形渲染曾做 13 城、数百交叉弧/连接点的逐像素校验。有关基准的具体脚本、样本和数字请查归档。

## 8. 构建与发布

### 8.1 SDK 与本地构建

仓库根目录 `global.json` 固定 SDK **9.0.103**，并禁用 `rollForward`。常规构建命令：

```powershell
dotnet build H3SaveEditor.sln
```

`H3SaveEditor.slnx` 需要 9.0.200 以上 SDK，不能在固定版本下直接使用。如遇特定 CI/沙箱环境下解决方案级 restore 无法正常完成，可分别构建 GUI 和 CLI 的 `.csproj`；原记录说明该问题曾在其测试沙箱复现，但不应视为所有 Windows 环境的普遍限制。

### 8.2 两个程序发布到同一目录

```powershell
$dist = "dist\H3SaveEditor"

dotnet publish src\H3SaveEditor.Gui\H3SaveEditor.Gui.csproj -c Release -o $dist
dotnet publish src\H3SaveEditor.Cli\H3SaveEditor.Cli.csproj -c Release -o $dist
Copy-Item README.md, DEVELOPMENT.md, CHANGELOG.md $dist
Compress-Archive -Path $dist -DestinationPath "H3SaveEditor-win-x64.zip" -Force
```

GUI 与 CLI 共用一份 `H3SaveEditor.Core.dll`。两次构建产生的 `i18n` 文件应保持同名同内容，发布后检查实际目录结构。压缩包应保留 `H3SaveEditor/` 这一层，以免用户解压后文件散落在目标目录。

上面是**依赖运行时的发布**，目标 Windows 需要 .NET 9 Windows Desktop Runtime。若需不另外安装运行时的 `win-x64` 版本，两条 `dotnet publish` 都添加：

```powershell
-r win-x64 --self-contained
```

独立部署包会明显增大；历史记录中框架依赖版约 0.5 MB，独立版约百余 MB，仅供量级参考，不是固定发行体积。

**打包后冒烟测试：**

```powershell
.\H3SaveEditor.cli.exe langs
.\H3SaveEditor.exe --selftest "D:\path\to\sample.GM1"
```

`--selftest` 的输出中，`N heroes in the save` 是实际解析到的英雄总数，`M listed` 是当前筛选后的显示数量。中立英雄默认被隐藏，所以 `M` 可以远小于 `N`，甚至为 `0`；判断加载成功应以退出码和 `N` 为主。

### 8.3 版本管理

三个工程的版本号在根目录 `Directory.Build.props` 中维护。GUI「关于」和 CLI `--version` 读取程序集 `AssemblyInformationalVersionAttribute`，可带简短提交标识，方便识别报错所用构建。

发版时：

1. 更新 `Directory.Build.props` 中的版本号。
2. 在 `CHANGELOG.md` 顶部添加本次变化。
3. 构建并跑对应回归。
4. 打包、解压、执行冒烟测试。

XML 注释中不能包含连续的两个连字符，例如在注释里直接写 `--version` 会导致 XML 解析错误；相关说明应改用不含双连字符的文字。

## 9. 修改前后的检查清单

修改 **存档解析或写回** 前，确认字段宽度、大小端、偏移锚点和未知字节保留规则；修改后以完整存档差分验证，只允许目标字段变化。

修改 **城镇建筑** 前，先分清位号、依赖规则、升级链和中文名称分别归哪份数据管理；之后运行位号/规则校验并测试读回。

修改 **翻译** 时，界面文案走 `.po`，游戏名走 `.names`；检查类别重名和死键，必要时更新模板。

修改 **WinForms 布局** 时，分别检查内容型滚动页和拉伸型页面，不要将 `Dock` 策略混用；核对小窗口、高 DPI、滚动后的绘制。

修改 **发布配置** 时，核实两个 EXE、共享 DLL、i18n、版本号和运行时依赖，并在解压目录执行冒烟测试。

## 10. 参考与记录

- [用户手册](docs/用户手册.md)：具体 GUI 操作、筛选、保存和 CLI 参数。
- [需求与实现对照](docs/需求与实现对照.md)：逐项需求、校准证据及有意保留的差异。
- [开发记录归档](docs/开发记录.md)：按日期的排错经过、试错方案、详细脚本输出和样本路径。
- `CHANGELOG.md`：面向用户的版本变化，不应与按天排错日记混用。

开发记录中提到的本机盘符路径、外部规则书、私有测试存档和 `work/` 脚本只用于解释验证来源。将项目迁移到另一台机器时，需要自行准备相同性质的样本和测试材料，不能直接依赖原开发者的绝对路径。
