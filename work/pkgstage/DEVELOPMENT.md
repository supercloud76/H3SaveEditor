# h3sed-cs 开发说明

改代码用的文档。功能列表和使用方法看 README.md，需求条目逐条对照和已知坑的完整记录看
[docs/需求与实现对照.md](docs/需求与实现对照.md)。本文只放实现细节、测试钩子和回归入口。

## 城镇建筑页的字段

已建标志存在城镇记录里的位掩码，按组分配：通用建筑 0-18，城镇专属建筑 19-28，兵种巢穴
30-43。位号不是猜的，是拿真实存档逐日建造校准出来的：I:\games\Heroes3\Games\test_town
的 111 到 125 每天只建一个建筑，逐份对比同一条城镇记录，变化的那一位就是对应建筑。
推导过程和每条证据写在 [docs/需求与实现对照.md](docs/需求与实现对照.md) 第 5 节。

界面上能建、能读的范围由 GameData.TownBuildings 提供（Common、Specials、巢穴表）。
存档里置了位但表里没有的位号也会以编号条目列出来，不会看不见。

三个要点：

    Town.Standing 判断「这个位置上有建筑」。被上级替代的档位自己那位已经让出去了，但建筑
    还在，所以按已建处理；这种格子单独取消会被拒绝，得先拆上级。
    勾选走 GameData.TownBuildings.MissingPrereqs，把缺的前置一层层补上；取消走 Dependents，
    把建在它上面的那些一起拆掉。两条路径都汇到 ApplyBuildingToggle，状态栏那句
    「同时已建造/同时已拆除」就是它给的。
    树只在城镇能解析建筑字段时启用（BuildingsOff 小于 0 表示这个版本没有可读的建筑数据），
    禁用时给提示而不是空树。

## 数据名翻译层

src/H3SaveEditor.Core/Data/H3SaveEditor_zh.names 是 UTF-8 文本，每行「类别 TAB 英文key TAB 中文」，
行首井号是注释，作为嵌入资源发布。当前 783 行，按类别分布：artifact 227、building 211、
creature 189、spell 70、skill 30、town 12、slotgroup 10、slot 9、faction 8、machine 6、
title 4、skilllevel 3。

模型值永远是英文：存档里的编号、Ids、装备槽、类别比较都用英文 key，翻译只覆盖显示层。
I18n.T 没命中时回退 DataNames.Display。

同一个英文 key 可能属于多个类别（Inferno 既是法术「地狱烈火」又是城镇「地狱」，
Hobgoblin 和 Master Gremlin 都译作大耳怪王）。知道类别的调用点一律走
I18n.TC(类别, key) 或 DataNames.Display(类别, key)，先查该类别的表再退全局。反查
（把中文填回模型值）也只按类别反查，取 names 里靠前的那条；全局反查有歧义，例如
「幸运术」可能是 Luck 也可能是 Fortune。可编辑下拉用索引对齐的英文列表，不靠反查。

译名来源和优先级：用户给定的对照表优先，其次 HotA 1.8.0 中文 PDF 的官方新兵种译名，
再次是英雄世界（H3Final.chm）里用户手工核对过的译名，最后才是两版现值。完整记录见
[docs/需求与实现对照.md](docs/需求与实现对照.md) 的 I-07、I-08 两条。

翻译改完跑 work\po_names_audit.py：把 C# 的 .po、Python 的 h3sed.zh.po、names 三方按
key 对齐，数据名对不上就是缺陷，界面措辞两边不同是允许的（当前 8 条，已在
[docs/需求与实现对照.md](docs/需求与实现对照.md) 第 11 节列为预期差异）。解析 .po 只能按行读，不能用
unicode_escape 反转义，那样中文会变乱码。

## 自动化测试钩子

只在 --selftest / --screenshot 下生效，用于无界面回归：

    H3SaveEditor.exe --selftest SAVEGAME         无窗口建全部界面并读档，退出码 0 即通过
    H3SaveEditor.exe --screenshot PNG SAVEGAME   把窗口移到屏幕外真实渲染后存图
    H3SaveEditor.exe --settings-test             打印读到的窗口与列宽配置

    H3SED_TEST_ALL=path         跑一遍覆盖所有编辑区的批量修改并另存
    H3SED_TEST_SAVE=path        改攻击力 +3、应用、另存
    H3SED_DRIVE_EDIT            驱动全部编辑器并写盘
    H3SED_ROW_MENUS             构建技能、军队、装备、背包四个行菜单并执行动作
    H3SED_BALLISTA_TEST         弩车或大炮下拉与未知值保留
    H3SED_INV_POOL              背包池数量、组合宝物标注、显示与存储映射往返
    H3SED_MENU_LABELS           打印四个行菜单的全部标签
    H3SED_EQUIP_GUARD           组合宝物装备校验四个用例（拒绝、禁用、菜单拒绝、释放）
    H3SED_TOWN_TREE=N           建第 N 个城镇的建筑树并打印（只接城镇序号）
    H3SED_TOWN_BUILD / _PREQ / _CLICK / _GRAPH
                                勾一个建筑写盘、只勾前置、点选节点、取因果图数据，值写成
                                「城镇序号:建筑位号」，要跑多条就用分号隔开
    H3SED_TOWN_DUMP=1           打印当前城镇读到的建筑掩码等原始数据
    H3SED_PLAYERS=1             打印读到的每个玩家的七项资源与它们的偏移
    H3SED_LIST_STATE=1          打印当前显示哪张列表、各列表行数、右侧面板状态
    H3SED_PLAYER_EDIT=i:key=v   通过资源页的数值框改第 i 个玩家的一项资源，key 用 gold 这类英文键名
    H3SED_PLAYER_SAVE=path      走正常保存路径写一份，再读回来打印玩家数、英雄数、城镇数
    H3SED_EXIT_PROMPT=1         退出保护：有改动时必须拦住关闭并给出提示文本，没有改动时放行
    H3SED_SHOT_TAB=N  _HERO=N  _TOWN=N  _SORT=N  _FACTION=阵营名  _SIZE=宽x高
                                指定截图的页签、选中第几个英雄或城镇、按哪列排、只留某阵营、窗口尺寸
    H3SED_SHOT_LIST=列表,行     切到左边第几张列表（0 英雄 1 城镇 2 阵营）并选中某行，右侧面板跟着切
    H3SED_SHOT_GRAPH=路径,宽,高,横滚,纵滚
                                把因果图单独画进一个文件，能看到拖过滚动条之后的效果
    H3SED_SETTINGS_PATH=path    换配置文件位置
    H3SED_DIAG_FILE=path        诊断信息按 UTF-8 写文件（控制台代码页会乱码）

退出保护在无界面下不弹框：ConfirmClose 把提示文本留在 ClosePrompt 里并拒绝关闭，H3SED_EXIT_PROMPT
正是读这一条，弹框本身只在真实桌面上生效。

无界面环境里几点要知道：--screenshot 下按钮的 PerformClick 不会触发 Click，控件从未显示，
测试里直接调方法；ToolStripItem 的 PerformClick 能触发，菜单测试可用；不弹 MessageBox，
最后一次提示存在字段里供断言；--settings-test 和 --screenshot 在没有交互桌面的环境会卡住。

2026-11-04 修正了 --screenshot：以前是 Show() 之后手动跑 20 轮 Application.DoEvents() 再
DrawToBitmap，在这台机器上 Show() 从不返回（窗口已经创建，UI 线程停在等消息），一次图都出不来。
现在是 Application.Run(form) 加一个一次性 Timer，到点取图再关窗，走的正是用户实际运行那条路径，
十几秒内出图并以退出码 0 结束。--settings-test 在没有交互桌面的环境仍会卡住，那一条靠本机启动核对。
另外 Control.Visible 在窗口隐藏期间读出来恒为 False（它还带上父链的可见性），所以「哪块面板真的在显示」
要用 H3SED_SHOT_LIST 出的图来看，断言里不要去看 Visible。

## 回归

自动化脚本在开发工作目录的 work\ 下（不在本仓库），入口是 work\reg_all.py，一次跑完
所有套件，汇总写 work\reg_all.txt：

    verify_final_run.py   驱动全部英雄编辑器加城镇各页与建筑页，写盘后读回比对
    verify_geom_run.py    建筑因果图的 9 个几何用例
    batch_verify.py       跟 Python 版逐字段比对一整个目录的存档
    verify_players.py     阵营页：读 13.GM1 八个玩家资源，改一项写盘再读回，只许那一个数变
    poempty.py            数 .po 里的空译文
    po_names_audit.py     po 与 names、Python 版三方译名对照
    chk_names.py          names 里建筑名是否齐全

通过标准：写盘类测试必须重新打开读回比对，只看内存状态不算通过。

最近一次全量结果（2026-11-03，HEAD d9326f4）：编译 0 警告 0 错误；8 组界面回归全部
rc=0 且 bad=0，其中改建筑的用例确认勾选建筑真的写进了 built 掩码；batch_verify 对
I:\games\Heroes3\Games 根目录 12 个存档和 test_town 12 个存档逐字段比对全部 OK；
CLI 的 info、export（csv、html、json、yaml、带 -s）、langs、dump、set 全部 rc=0 且
没有告警行；set attack=25 之后重新读回，整份存档只有那个英雄的两个攻击力字段变化；
i18n extract 出来的 pot 与仓库里的一致；zh-cn.po 空译文 0；names 缺的建筑名 0 条。

最近一次全量结果（2026-11-04，加了阵营页之后）：编译 0 警告 0 错误；五组界面回归
verify_final 9 例、geom 27 例、chain 4 例、grey 2 例、player-resources 9 例全部 rc=0 且 bad=0；
batch_verify 对 I:\games\Heroes3\Games 下的存档逐字段比对全部 OK；CLI 的 info、export
（csv、html、json、yaml、带 -s）、langs、dump、set 全部 rc=0 无告警；set attack=25 后重新读回
只有那个英雄的两个攻击力字段变化；pot 与仓库一致，空译文 0，names 缺名 0。阵营页九个用例是：
读 13.GM1 得到八个玩家、玩家 1 的七项与游戏顶栏完全一致、数值都在合理范围、选中一行后列表状态
正确、通过数值框改黄金再写盘读回只有那一个数变化、写出的文件解压后长度与原文件一致（存档本身是
gzip，压缩后的字节数本来就会变，只能比解压后的长度）。界面用 H3SED_SHOT_LIST=2,0 出的图核对过。

## 玩家资源与玩家颜色

玩家资源不在城镇或英雄记录里：每个玩家一条 149 字节的记录，开头是七个连续小端 dword，顺序同游戏
顶栏（木材、水银、矿石、硫磺、水晶、宝石、黄金）。13.GM1 里第一条在解压后的 0x1F8BDA，往后每条
间隔 149 字节，字段定位方法见 docs/需求与实现对照.md 的 L-06。玩家记录里没有颜色，也没有玩家名。

玩家颜色只由序号决定，查的是数据里的 player_factions 表：0=Red、1=Blue、2=Tan、3=Green、
4=Orange、5=Purple、6=Teal、7=Pink。英雄记录里的归属字节查的就是这张表，所以英雄列表显示
「红色 玩家」，阵营页第一列也显示「红色」，两处不会各说一套；颜色名走 I18n.TC(\"faction\", 键)，
已经有了翻译，不要再自己拼一套序号到颜色的映射。2026-11-04 第一版按「1 红 2 蓝 3 褐 4 紫 5 绿
6 橙 7 白 8 黑」写死，4 到 8 号全错，改成读表才对。

i18n update 会把 pot 里已经不存在的条目从 po 里删掉。这次删掉的是两条改过措辞的建筑图文案
（Building dependencies、箭头说明），它们早就不在源码的 I18n.T 字面量里，但 po 里还留着空 msgstr，
所以之前 work/poempty.py 一直报 2 条。删掉之后空译文才是真的 0。改文案后要重新 extract + update，
不要手工往 po 里加减条目。

换成按 player_factions 取玩家颜色之后又跑了一遍（2026-11-04，最终二进制）：五组共 51 例全部 rc=0
且 bad=0，batch_verify、CLI、i18n 各项全部一致，pot 与仓库一致；poempty 报 0 条——update 顺手删掉了
两条源码里已经不用的建筑图文案，那两条一直在 po 里挂着空 msgstr，所以之前那句「空译文 0」其实并不
成立，现在才是真的 0。发布包 512 KB、解压 16 个文件，解压后 cli langs 与 GUI --selftest 13.GM1 均
rc=0，八个玩家资源仍与游戏顶栏一致。

英雄、城镇列表按玩家颜色上色用的是 item.ForeColor，不是自绘。这里有个 API 约束要记住：.NET 9 的 WinForms
ListView 没有 DrawMode 属性，也没有 DrawColumnItem 事件（在现有工程里反射实测过，只有 DrawItem /
DrawSubItem / DrawColumnHeader），自绘整项的方案编译不过（CS1061）。所以做法是设 ForeColor，并在该项被选中
且列表有焦点时临时改回 SystemColors.WindowText（MainForm.KeepSelectionReadable），取消选中或焦点离开再恢复，
否则蓝字压在蓝色选中条上看不清。颜色的唯一来源是数据里的 player_factions 和 player_colors，取色入口只有
MainForm.OwnerColorKey / MainForm.OwnerTextColor，阵营页第一列与英雄、城镇列表共用同一套，不要在界面里写死 RGB。

列表上色这一轮的全量回归（2026-11-04，最终二进制）：五组共 51 例全部 rc=0 且 bad=0——英雄编辑与城镇两套
9 例、城镇因果图布局 27 例、依赖链 4 例、不可建置灰 2 例、玩家资源 9 例；poempty、chk_names、batch_verify、
CLI（info、csv/html/json/yaml 四种导出、按技能过滤导出、langs、dump、set 改一个属性只动 attack 那两处）、
i18n extract 与仓库里的 pot 一致，全部通过。界面用 H3SED_SHOT_LIST=0,3、1,0、2,0 三张截图核对过颜色与选中行。
发布包重做（解压 16 个文件），解压后跑 cli langs 与 GUI --selftest，均 rc=0。

右侧编辑页（军队、装备、属性）外面套一层 AutoScroll 的 Panel，里面的表格按内容定尺寸、不设 Dock。
这里不要写 Dock=Top：被 Dock 的表格会被拉成面板那么宽，列被压窄、超出部分直接裁掉，外层还永远不会出
横向滚动条，表现出来就是「显示不完整、不能拖动」。需要靠拉伸排布的页面（概况、城镇概况、阵营资源、建筑页）
仍然用 Dock=Fill 加百分比列，那些不能被改成按内容定尺寸，否则百分比列会被压成一条缝。验证这类改动用
H3SED_SHOT_SIZE 配 H3SED_SHOT_TAB 出窄窗口的截图，看滚动条有没有出来。

## 两个编号坑

    神器、生物、法术共用一套编号（98 既是神器 Boots of Speed，也是生物 Gnoll），按编号
    反查名字必须各查各的表，不能合进一张表。
    法术卷轴的编号是 8 字节（法术号左移 32 位再加卷轴类型 0x01）。用 32 位整数读会高位
    绕回低位，Spell Scroll: Misfortune 会被错认成 Spyglass，现在走 64 位读取
    （ByteUtil.Bytoi64）。

## 发布

两条发布命令输出到同一个目录，两个程序共用一份 H3SaveEditor.Core.dll，i18n 两边拷的文件同名同内容：

    dotnet publish src\H3SaveEditor.Gui\H3SaveEditor.Gui.csproj -c Release -o <目录>
    dotnet publish src\H3SaveEditor.Cli\H3SaveEditor.Cli.csproj -c Release -o <同一个目录>
    Copy-Item README.md DEVELOPMENT.md <目录>\
    Compress-Archive -Path <目录> -DestinationPath H3SaveEditor-1.0-win-x64.zip

压缩包内保留一层 H3SaveEditor\，解压不会散一地。这是框架依赖版，包约 0.5 MB，运行需要装
.NET 9 的 Windows 桌面运行时；要免安装版，两条 publish 都加 -r win-x64 --self-contained，
代价是一百多 MB。打完包把 zip 解压到临时目录，在解压结果里跑 H3SaveEditor.cli.exe langs 和
H3SaveEditor.exe --selftest 11.GM1，都应为 rc=0。输出是「selftest: ok, N heroes in the save, M listed」：
N 是存档里的英雄总数，M 是按当前筛选列出来的数量（默认不显示没有主人的英雄，所以 M 会小很多，
test_town\111.GM1 那种全是无主人英雄的存档 M=0）。判断加载成不成功只看 N 和 rc，别看 M。
