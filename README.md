# H3SaveEditor —《英雄无敌 3》存档编辑器

H3SaveEditor（项目名 `h3sed-cs`）是面向 **Windows** 的《魔法门之英雄无敌 III》存档编辑器，使用 **C# / .NET 9** 开发，提供 WinForms 图形界面和命令行工具。

项目参考 Python 原版 [h3sed](https://github.com/suurjaak/h3sed) 移植和修改。存档的解析、字段处理和写回以与原版保持逐字段、逐字节一致为目标；Windows 界面则针对高 DPI 显示器重新设计。

> 本项目只提供 Windows 版本。修改存档前建议保留原文件；程序保存时也会按照原版规则创建每日备份。

## 主要功能

- **英雄编辑**：调整属性、等级与经验、技能、部队、装备、背包、法术和部分状态信息。
- **城镇编辑**：查看城镇信息、修改驻军，按建筑依赖关系建造或拆除建筑，并查看可视化依赖图。
- **玩家资源**：查看、排序和修改八位玩家的七项资源，使用游戏对应的玩家颜色区分归属。
- **存档浏览**：按列排序、按阵营筛选英雄和城镇，突出显示尚未保存的修改。
- **批量与自动化**：通过命令行查看存档、导出英雄数据、修改指定字段以及输出用于比对的完整 JSON。
- **多语言**：界面文案使用 `.po` / `.mo`，游戏中的名称使用独立的 `.names` 对照文件。

## 下载与运行

发布包中的两个程序分别是：

| 程序 | 用途 |
| --- | --- |
| `H3SaveEditor.exe` | 图形界面，适合日常编辑 |
| `H3SaveEditor.cli.exe` | 命令行，适合导出、批量操作与测试 |

普通发行包需要预先安装 **.NET 9 Windows Desktop Runtime**。也可自行构建 `win-x64` 独立部署版本，在没有安装 .NET 运行时的 Windows 电脑上运行。

双击 `H3SaveEditor.exe`，再点击「打开」选择存档；也可以在命令行中直接指定文件：

```powershell
H3SaveEditor.exe "D:\Games\Heroes3\Games\test.GM1"
```

左侧切换「英雄」「城镇」「阵营」，选择对象后在右侧编辑，最后点击「保存」或「另存为」。窗口布局、分隔条和列表列宽会自动记住。更多操作请参阅[用户手册](docs/用户手册.md)。

## 命令行速览

```powershell
# 查看存档信息
H3SaveEditor.cli.exe info test.GM1

# 导出英雄信息（支持 csv、html、json、yaml）
H3SaveEditor.cli.exe export test.GM1 -f json -o heroes.json

# 按条件筛选后导出
H3SaveEditor.cli.exe export test.GM1 -s skill=Luck

# 修改英雄攻击力并写回
H3SaveEditor.cli.exe set test.GM1 -h "Crag Hack" -f attack=25

# 导出整份存档的确定性 JSON，供回归比对
H3SaveEditor.cli.exe dump test.GM1 -o save.json

# 查看已挂载的语言文件
H3SaveEditor.cli.exe langs
```

完整参数和注意事项见[用户手册](docs/用户手册.md#5-命令行使用)。

## 从源码构建

需要 **.NET SDK 9.0.103**。根目录 `global.json` 已设置 `rollForward=disable`，因此请使用指定版本构建：

```powershell
dotnet build H3SaveEditor.sln
```

构建结果：

```text
src\H3SaveEditor.Gui\bin\Debug\net9.0-windows\H3SaveEditor.exe
src\H3SaveEditor.Cli\bin\Debug\net9.0-windows\H3SaveEditor.cli.exe
```

`H3SaveEditor.slnx` 需要 .NET SDK 9.0.200 或更高版本，不适用于项目指定的 9.0.103。发布与独立部署命令见[开发文档](DEVELOPMENT.md#8-构建与发布)。

## 项目目录

```text
src/H3SaveEditor.Core/       存档处理、游戏数据、导出与翻译层
src/H3SaveEditor.Gui/        WinForms 图形界面及 BuildingGraphView
src/H3SaveEditor.Cli/        命令行工具
src/H3SaveEditor.Core/Data/  游戏数据与中文名称对照
etc/i18n/                    界面翻译模板和各语言译文
docs/                        用户手册、需求对照和技术记录
```

## 相关文档

- [用户手册](docs/用户手册.md)：界面各页签、操作规则、命令行参数和翻译方法。
- [开发文档](DEVELOPMENT.md)：存档字段、建筑依赖、翻译实现、测试入口和发布流程。
- [技术记录归档](docs/开发记录.md)：历次校准、问题排查、验证数据和环境记录。
- [需求与实现对照](docs/需求与实现对照.md)：逐项需求、实现状态与已知差异。

## 版本说明

版本号由仓库根目录 `Directory.Build.props` 统一维护，用户可通过「关于」或 `H3SaveEditor.cli.exe --version` 查看。版本更新记录见仓库中的 `CHANGELOG.md`。
